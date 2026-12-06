from __future__ import annotations

import re

from knowledge import graph, index
from knowledge.chunking import is_test_path, language_of
from knowledge.query_expand import expand

RRF_K = 60
_CANDIDATES = 50
# Num projeto grande, nomes de teste em português casam com as palavras da pergunta e empurravam a produção para fora do
# topo (validação real M1). Peso menor, não exclusão: sem nada melhor, o teste ainda aparece.
TEST_WEIGHT = 0.5
# Um arquivo de código que só cita o identificador da pergunta num comentário não o usa nem o declara (no corpus "Shop", o
# CouponService citava o ShippingCalculator num comentário e ocupava o quinto lugar de quem de fato o usa). Peso menor, não
# exclusão: quando a pergunta é sobre o que o comentário diz, ele ainda aparece.
COMMENT_WEIGHT = 0.5
_CODE_LANGUAGES = {"csharp", "typescript", "javascript", "java", "kotlin", "python"}
_BLOCK_COMMENT = re.compile(r"/\*.*?\*/", re.DOTALL)
_LINE_COMMENT = re.compile(r"//[^\n]*")
_HASH_COMMENT = re.compile(r"#[^\n]*")
# Só nome de código (OrderService, orderService, order_service): uma sigla ("MCP") ou uma palavra com inicial maiúscula ("Jira") é
# assunto, e o arquivo certo costuma falar dela em comentário.
_CODE_NAME = re.compile(r"^(?=.*[a-z])(?:[A-Za-z]*[a-z][A-Z]\w*|\w+_\w+)$")
# Mais de dois trechos do mesmo arquivo gastam o contexto com repetição.
PER_FILE = 2
# O reforço de vizinhos: quanto de um primeiro lugar de outro canal vale ser vizinho, pelo mapa, de um dos melhores arquivos.
# Fica desligado: medido no próprio repositório (evaluations/project_recall.py --compare-relations), não melhorou o Recall@5
# com nenhum peso, e de 0,25 para cima o vizinho de um primeiro lugar errado tirou a resposta certa do topo. O que entra por
# padrão é só o par da convenção de nome (teste e arquivo testado), que é de um para um. Só os primeiros arquivos puxam
# vizinhos: um resultado fraco não tem o que emprestar.
NEIGHBOR_BOOST = 0.0
RELATION_SEEDS = 3
_BELOW = 0.999
_ASKS_FOR_TESTS = ("teste", "test", "fixture", "spec")
_WORD = re.compile(r"[A-Za-z_$][\w$.\-]*[\w$]|[A-Za-z]")
_REQUIREMENT = re.compile(r"^[A-Z]{2,5}-\d{1,4}$")


def search(
    index_root: str,
    project_id: str,
    query: str,
    limit: int = 5,
    technologies: list[str] | tuple[str, ...] | None = None,
    *,
    expand_query: bool = True,
    path_prefixes: tuple[str, ...] | None = None,
    relations: bool = True,
    neighbor_boost: float | None = None,
    mention: bool = True,
) -> list[dict]:
    """
    ``technologies`` são as stacks do projeto: um documento marcado com outras stacks (uma seção Angular da pasta Organização,
    num projeto React) fica de fora. Documento sem marca vale para todos; sem stacks, nada é filtrado.

    Com ``expand_query`` (padrão), a consulta em português ganha sinônimos em inglês do glossário antes do FTS e dos
    símbolos: o mesmo caminho usado pelo workflow, pela investigação e pelo MCP.

    ``path_prefixes`` restringe a busca a documentos cujo caminho começa por um dos prefixos: a investigação de gestão lê o
    índice do projeto, mas só as decisões e os itens externos, nunca arquivo.

    Com ``relations`` (padrão), o mapa estrutural entra na fusão: ver ``_relate``. Com ``path_prefixes`` ele fica de fora,
    porque um vizinho traria para a resposta um arquivo que o prefixo excluiu. ``neighbor_boost`` existe para a medição.

    Com ``mention`` (padrão), a pergunta que nomeia código ganha um segundo canal: ver ``_mention_names``. Só sem
    ``path_prefixes``, o caso medido (a busca de arquivos da IDE).
    """
    names = _mention_names(query) if mention and path_prefixes is None else []
    if not names:
        return _rank(index_root, project_id, query, limit, technologies, expand_query, path_prefixes, relations, neighbor_boost)
    depth = max(limit, _CANDIDATES)
    whole = _rank(index_root, project_id, query, depth, technologies, expand_query, path_prefixes, relations, neighbor_boost)
    mentioned_query = " ".join(names)
    if mentioned_query == query.strip():
        return whole[:limit]
    mentioned = _rank(index_root, project_id, mentioned_query, depth, technologies, expand_query, path_prefixes, relations, neighbor_boost)
    return _fuse_mention(whole, mentioned, limit)


def _mention_names(query: str) -> list[str]:
    """
    Os nomes de código da pergunta (OrderService, order_service). Quem nomeia uma classe ("se eu mudar o TenantRateLimiter, o
    que quebra?") pede quem a menciona, e as palavras genéricas do resto da frase (mudar, quebra) entram na consulta com o peso
    do nome, o único termo raro: no projeto real medido em 2026-12-06, quem usa a classe ficava nas posições 25 a 73 do canal
    lexical. Não há descarte: a pergunta inteira continua sendo um dos dois canais.
    """
    return [name for name in identifiers(query) if len(name) >= 6 and _CODE_NAME.match(name)]


def _fuse_mention(whole: list[dict], mentioned: list[dict], limit: int) -> list[dict]:
    """RRF dos dois canais (pergunta inteira e só os nomes), com o limite por arquivo da busca de uma consulta só."""
    fused: dict[str, dict] = {}
    for hits in (whole, mentioned):
        for rank, hit in enumerate(hits, start=1):
            entry = fused.setdefault(hit["chunkId"], {"hit": hit, "score": 0.0, "channels": 0})
            entry["score"] += 1 / (RRF_K + rank)
            entry["channels"] += 1
    results = []
    per_file: dict[str, int] = {}
    for entry in sorted(fused.values(), key=lambda entry: (-entry["score"], entry["hit"]["chunkId"])):
        if len(results) == limit:
            break
        path = entry["hit"].get("filePath", "")
        if per_file.get(path, 0) == PER_FILE:
            continue
        per_file[path] = per_file.get(path, 0) + 1
        hit = dict(entry["hit"])
        hit["score"] = round(entry["score"], 6)
        if entry["channels"] > 1:
            hit["retriever"] = "fused"
        results.append(hit)
    return results


def _rank(
    index_root: str,
    project_id: str,
    query: str,
    limit: int,
    technologies: list[str] | tuple[str, ...] | None,
    expand_query: bool,
    path_prefixes: tuple[str, ...] | None,
    relations: bool,
    neighbor_boost: float | None,
) -> list[dict]:
    expanded = expand(query) if expand_query else None
    lookup = expanded.text if expanded is not None else query
    lexical = index.lexical(index_root, project_id, lookup, _CANDIDATES, path_prefixes)
    # Radicais curtos demais ('model', 'token') casam centenas de símbolos e afogam o RRF; só os específicos.
    stems = [stem for stem in (expanded.added if expanded is not None else ()) if len(stem) >= 6] or None
    symbols = index.symbols(index_root, project_id, identifiers(lookup), _CANDIDATES, stems=stems, prefixes=path_prefixes)
    fused: dict[str, dict] = {}
    for source, hits in (("lexical", lexical), ("symbol", symbols)):
        for rank, hit in enumerate(hits, start=1):
            entry = fused.setdefault(hit["chunkId"], {"hit": hit, "score": 0.0, "sources": set()})
            entry["score"] += 1 / (RRF_K + rank)
            entry["sources"].add(source)
            if source == "lexical":
                entry["hit"] = hit
    terms = index.query_terms(lookup)
    bodies = index.chunk_bodies(index_root, project_id, list(fused))
    about_tests = any(term.startswith(_ASKS_FOR_TESTS) for term in terms)
    names = [name for name in identifiers(lookup) if len(name) >= 6 and _CODE_NAME.match(name)]
    for chunk_id, entry in fused.items():
        body = bodies.get(chunk_id, "")
        entry["score"] += _coverage(f"{entry['hit'].get('heading', '')} {body}", terms)
        if not about_tests and is_test_path(entry["hit"].get("filePath", "")):
            entry["score"] *= TEST_WEIGHT
        if names and "symbol" not in entry["sources"] and _only_in_comments(entry["hit"].get("filePath", ""), body, names):
            entry["score"] *= COMMENT_WEIGHT
    if relations and path_prefixes is None and fused:
        _relate(index_root, project_id, fused, about_tests, NEIGHBOR_BOOST if neighbor_boost is None else neighbor_boost)
    wanted = set(technologies or ())
    ranked = sorted(
        (entry for entry in fused.values() if not wanted or not entry["hit"].get("technologies") or wanted & set(entry["hit"]["technologies"])),
        key=lambda entry: (-entry["score"], entry["hit"]["chunkId"]),
    )
    results = []
    per_file: dict[str, int] = {}
    for entry in ranked:
        if len(results) == limit:
            break
        path = entry["hit"].get("filePath", "")
        if per_file.get(path, 0) == PER_FILE:
            continue
        per_file[path] = per_file.get(path, 0) + 1
        hit = dict(entry["hit"])
        hit["score"] = round(entry["score"], 6)
        hit["retriever"] = "fused" if len(entry["sources"]) > 1 else next(iter(entry["sources"]))
        results.append(hit)
    return results


def _relate(index_root: str, project_id: str, fused: dict[str, dict], about_tests: bool, boost: float) -> None:
    """
    Os vizinhos de um salto dos melhores arquivos, pelo mapa estrutural. O par do teste com o arquivo testado (o teste que
    leva o nome do arquivo e o importa ou usa) entra mesmo sem ter sido achado: a pergunta que casa com o teste traz o
    arquivo testado, e a pergunta sobre testes traz o teste do arquivo achado.
    Com ``boost``, um candidato que a consulta já achou e que importa, usa ou testa um dos melhores (ou é importado, usado ou
    testado por ele) sobe, sem passar de quem o puxou.
    """
    best: dict[str, float] = {}
    for entry in fused.values():
        path = entry["hit"].get("filePath", "")
        best[path] = max(best.get(path, 0.0), entry["score"])
    seeds = sorted(best.items(), key=lambda item: (-item[1], item[0]))[:RELATION_SEEDS]
    try:
        depends = graph.related(index_root, project_id, list(best) if boost else [path for path, _ in seeds])
        pairs = {path: graph.pairs(index_root, project_id, path) for path, _ in seeds} if about_tests else {}
    except index.KnowledgeError:
        return

    gains: dict[str, float] = {}
    injected: dict[str, float] = {}
    for rank, (seed, score) in enumerate(seeds, start=1):
        partners = [target for target, kind in depends.get(seed, {}).items() if kind == graph.TESTS] + pairs.get(seed, [])
        for partner in partners:
            if partner not in best:
                injected[partner] = max(injected.get(partner, 0.0), score * _BELOW)
        if not boost:
            continue
        # O teste teve a nota cortada pela metade; o arquivo que ele testa pode passar dele, não da nota que ele teria.
        ceiling = (score / TEST_WEIGHT if not about_tests and is_test_path(seed) else score) * _BELOW
        for path in best:
            if path == seed or not (seed in depends.get(path, {}) or path in depends.get(seed, {})):
                continue
            weight = TEST_WEIGHT if not about_tests and is_test_path(path) else 1.0
            gain = min(best[path] + weight * boost / (RRF_K + rank), ceiling) - best[path]
            if gain > gains.get(path, 0.0):
                gains[path] = gain

    for entry in fused.values():
        gain = gains.get(entry["hit"].get("filePath", ""), 0.0)
        if gain:
            entry["score"] += gain
            entry["sources"].add("relation")
    for path, score in injected.items():
        hit = index.leading(index_root, project_id, path)
        if hit is not None:
            fused[hit["chunkId"]] = {"hit": hit, "score": score, "sources": {"relation"}}


def identifiers(query: str) -> list[str]:
    """Palavras do pedido com cara de identificador: camelCase, PascalCase no meio da frase, snake_case, nomes com ponto ou hífen, ids."""
    found: list[str] = []
    for position, raw in enumerate(_WORD.findall(query or "")):
        word = raw.strip(".-")
        if len(word) < 2:
            continue
        looks_like = (
            any(char.isupper() for char in word[1:])
            or "_" in word
            or ("." in word and not word.endswith("."))
            or ("-" in word)
            or _REQUIREMENT.match(word) is not None
            or (position > 0 and word[0].isupper() and len(word) >= 3)
        )
        if looks_like and word not in found:
            found.append(word)
    return found


def _only_in_comments(path: str, body: str, names: list[str]) -> bool:
    """O trecho é código e os identificadores da pergunta que ele traz aparecem só em comentário (e ao menos um aparece)."""
    if language_of(path) not in _CODE_LANGUAGES:
        return False
    present = [name for name in names if name in body]
    if not present:
        return False
    code = _BLOCK_COMMENT.sub(" ", body)
    code = _HASH_COMMENT.sub("", code) if language_of(path) == "python" else _LINE_COMMENT.sub("", code)
    return not any(name in code for name in present)


def _coverage(text: str, terms: list[str]) -> float:
    """Desempate pequeno (menor que um degrau do RRF): quanto dos termos do pedido aparece no trecho e no título."""
    if not terms:
        return 0.0
    lowered = text.lower()
    return 0.0002 * sum(1 for term in terms if term in lowered) / len(terms)
