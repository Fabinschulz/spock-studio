from __future__ import annotations

import re
import time
from typing import NamedTuple

from knowledge import graph, index
from knowledge.chunking import is_test_path, language_of
from knowledge.query_expand import MAX_BRIDGED, bridge_entries, expand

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
# Menor que um degrau do RRF: só desempata.
COVERAGE_WEIGHT = 0.0002
_ASKS_FOR_TESTS = ("teste", "test", "fixture", "spec")
# A ponte do idioma (``_bridged_terms``): termos por radical e quantos o vocabulário do índice oferece para escolher entre eles.
BRIDGE_PER_STEM = 3
BRIDGE_CANDIDATES = 12
_ENDINGS = frozenset({"", "s", "es", "ed", "er", "ers", "or", "ing", "ion", "ions", "e", "y", "ly"})
_WORD = re.compile(r"[A-Za-z_$][\w$.\-]*[\w$]|[A-Za-z]")
_REQUIREMENT = re.compile(r"^[A-Z]{2,5}-\d{1,4}$")


class Pool(NamedTuple):
    """
    De onde a busca tira os candidatos, decidido no SQL, antes do corte dos melhores. ``include``: só os documentos que começam por um
    desses prefixos. ``exclude``: tudo menos os que começam por um deles (os arquivos do projeto, quando outras áreas ficam de fora).
    """

    include: tuple[str, ...] | None
    exclude: tuple[str, ...] | None


# Até onde a contagem por área vai: o mesmo número de candidatos que a busca lê de cada canal (``_CANDIDATES``).
COUNT_WINDOW = _CANDIDATES
FILE_AREA = "file"


def pool_for(areas: dict[str, tuple[str, ...]], only: tuple[str, ...]) -> Pool | None:
    """
    O conjunto de candidatos das áreas pedidas. ``areas`` dá os prefixos de cada área que não é arquivo; ``file`` é o que nenhum prefixo
    reclama. Sem áreas pedidas, nada é restrito (``None``): a busca de sempre.
    """
    wanted = set(only)
    if not wanted:
        return None
    if FILE_AREA in wanted:
        return Pool(None, tuple(prefix for name, prefixes in areas.items() if name not in wanted for prefix in prefixes))
    return Pool(tuple(prefix for name, prefixes in areas.items() if name in wanted for prefix in prefixes), None)


def area_counts(
    index_root: str,
    project_id: str,
    query: str,
    areas: dict[str, tuple[str, ...]],
    technologies: list[str] | tuple[str, ...] | None = None,
    *,
    expand_query: bool = True,
) -> dict[str, dict]:
    """
    Quantos trechos a busca de texto do índice casa em cada área, contados até ``COUNT_WINDOW``. É o que o índice calculou de fato:
    abaixo da janela o número é exato; no teto o valor é ``COUNT_WINDOW`` com ``atLeast`` verdadeiro, porque o índice parou de contar.
    São os mesmos candidatos do canal de texto da busca (a pergunta inteira, já com os sinônimos do glossário); o que só a segunda
    rodada (nomes de código, ponte de idioma) ou o canal de símbolos acharia não entra.
    """
    expanded = expand(query) if expand_query else None
    lookup = expanded.text if expanded is not None else query
    wanted = set(technologies or ())
    if wanted:
        # O filtro de stack olha as marcas do trecho, que só o trecho lido tem: uma leitura por área.
        totals = {
            area: len([
                hit for hit, _ in index.lexical_scored(index_root, project_id, lookup, COUNT_WINDOW, *_bounds(pool_for(areas, (area,))))
                if not hit.get("technologies") or wanted & set(hit["technologies"])
            ])
            for area in (FILE_AREA, *areas)
        }
    else:
        totals = index.lexical_counts(index_root, project_id, lookup, areas, FILE_AREA)
    return {area: {"count": min(total, COUNT_WINDOW), "atLeast": total >= COUNT_WINDOW} for area, total in totals.items()}


def _bounds(pool: Pool | None) -> tuple[tuple[str, ...] | None, tuple[str, ...] | None]:
    return (None, None) if pool is None else (pool.include, pool.exclude)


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
    pool: Pool | None = None,
) -> list[dict]:
    """
    ``technologies`` são as stacks do projeto: um documento marcado com outras stacks (uma seção Angular da pasta Organização,
    num projeto React) fica de fora. Documento sem marca vale para todos; sem stacks, nada é filtrado.

    Com ``expand_query`` (padrão), a consulta em português ganha sinônimos em inglês do glossário antes do FTS e dos
    símbolos: o mesmo caminho usado pelo workflow, pela investigação e pelo MCP.

    ``path_prefixes`` restringe a busca a documentos cujo caminho começa por um dos prefixos: a investigação de gestão lê o
    índice do projeto, mas só as decisões e os itens externos, nunca arquivo.

    ``pool`` restringe os candidatos a uma ou mais áreas, também antes do corte dos melhores, mas sem trocar o resto da busca (a ponte
    do idioma e a segunda rodada de nomes seguem valendo, ao contrário de ``path_prefixes``). Só o vizinho pelo mapa fica de fora
    quando o conjunto não inclui arquivos.

    Com ``relations`` (padrão), o mapa estrutural entra na fusão: ver ``_relate``. Com ``path_prefixes`` ele fica de fora,
    porque um vizinho traria para a resposta um arquivo que o prefixo excluiu. ``neighbor_boost`` existe para a medição.

    Com ``mention`` (padrão), a pergunta que nomeia código ganha um segundo canal: ver ``_mention_names``. Só sem
    ``path_prefixes``, o caso medido (a busca de arquivos da IDE).
    """
    return search_traced(
        index_root, project_id, query, limit, technologies,
        expand_query=expand_query, path_prefixes=path_prefixes, relations=relations, neighbor_boost=neighbor_boost, mention=mention,
        pool=pool,
    )[0]


def search_traced(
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
    pool: Pool | None = None,
) -> tuple[list[dict], dict]:
    """
    A busca de ``search`` com o rastro de como ela foi resolvida: canais, candidatos, o que saiu em cada etapa e, por resultado,
    de onde veio a nota. É um caminho só: o rastro é montado sempre e ``search`` apenas não o devolve, então explicar uma busca
    nunca muda o que ela acha. O rastro não leva o texto da consulta nem o corpo dos trechos; leva os termos que saíram dela.
    """
    started = time.perf_counter()
    # Um vizinho pelo mapa é arquivo: num conjunto sem arquivos ele traria para a resposta o que a área pedida excluiu.
    relations = relations and (pool is None or pool.include is None)
    options = (technologies, expand_query, path_prefixes, relations, neighbor_boost, pool)
    scoped_off = path_prefixes is None
    names = _mention_names(query) if mention and scoped_off else []
    bridged = _bridged_terms(index_root, project_id, query) if expand_query and scoped_off else []
    second = [*names, *(term for term in bridged if term not in names)]
    merge = None
    if not second:
        hits, run = _rank(index_root, project_id, query, limit, *options)
        rounds, ranked = [("whole", run, limit, hits)], run["ranked"]
    else:
        depth = max(limit, _CANDIDATES)
        whole, run = _rank(index_root, project_id, query, depth, *options)
        mentioned_query = " ".join(second)
        if mentioned_query == query.strip():
            hits = whole[:limit]
            rounds, ranked = [("whole", run, limit, hits)], run["ranked"]
        else:
            mentioned, second = _rank(index_root, project_id, mentioned_query, depth, *options)
            hits, ranked, kept = _fuse_mention(whole, mentioned, limit)
            rounds = [("whole", run, depth, whole), ("names", second, depth, mentioned)]
            per_file, beyond, _ = _flow(len(ranked), kept, limit)
            merge = {"candidates": len(ranked), "dropped": {"perFile": per_file, "beyondLimit": beyond}}
    trace = {
        "strategy": {
            "expansion": expand_query,
            "mentionRound": merge is not None,
            "relations": relations and path_prefixes is None,
            "scoped": path_prefixes is not None,
        },
        "parameters": {
            "limit": limit,
            "rrfK": RRF_K,
            "candidatesPerChannel": _CANDIDATES,
            "perFile": PER_FILE,
            "bm25Weights": dict(index.BM25_WEIGHTS),
            "coverageWeight": COVERAGE_WEIGHT,
            "testWeight": TEST_WEIGHT,
            "commentWeight": COMMENT_WEIGHT,
            "neighborBoost": NEIGHBOR_BOOST if neighbor_boost is None else neighbor_boost,
            "relationSeeds": RELATION_SEEDS,
            "relationFactor": _BELOW,
        },
        "rounds": [_round(kind, run, depth) for kind, run, depth, _ in rounds],
        "merge": merge,
        "results": [_explain(position, hit, rounds, merge is not None) for position, hit in enumerate(hits, start=1)],
        # A nota de cada candidato que podia entrar, na ordem final: é a curva em que se vê onde o limite cortou.
        "candidateScores": [round(entry["score"], 6) for entry in ranked],
    }
    trace["timingsMs"] = {"total": _elapsed(started)}
    return hits, trace


def _bridged_terms(index_root: str, project_id: str, query: str) -> list[str]:
    """
    A ponte do idioma: os termos em inglês que o código do projeto tem para as palavras em português da pergunta. A busca é lexical
    e não traduz; "o pedido é cancelado" casava com o comentário e o log em português e perdia para a mesma pergunta em inglês,
    que casa com ``OrderCancellation``. Os termos só entram se o índice os tem nos nomes (``index.vocabulary``), então num projeto
    em português a lista sai vazia. Entram na segunda rodada, a dos nomes: nenhuma pergunta ganha termo solto na rodada da
    pergunta inteira.

    Só a forma simples do radical (``schedule``, ``scheduler``, ``scheduled``; não ``scheduleintervalinvalid``, que o nome composto
    já cobre pelas partes), no máximo ``BRIDGE_PER_STEM`` por radical e um de cada radical por vez: a consulta tem teto de termos, e o
    primeiro radical não pode ocupá-lo sozinho (medido: 6 termos por radical em sequência deixava "routine" tomar a consulta e o
    "scheduler" ficar de fora). Termo composto também deixava a ponte inventar a pergunta num projeto em português: "cancel" achava
    "cancelarcliente", "cancelarpedido", e o que ficava no topo era o primeiro em ordem alfabética.
    """
    entries = bridge_entries(query)
    if not entries:
        return []
    candidates = list(dict.fromkeys(stem for _, stems in entries for stem in stems))
    roots = [_portuguese_root(word) for word, _ in entries]
    try:
        # Uma sessão só para os dois pedidos: o português que o projeto já tem e o inglês que a ponte pode usar.
        vocabulary = index.vocabulary(index_root, project_id, [*roots, *candidates], BRIDGE_CANDIDATES)
    except index.KnowledgeError:
        return []
    entries = [(word, stems) for (word, stems), root in zip(entries, roots, strict=True) if not _named_in_portuguese(word, stems, vocabulary[root])]
    stems = list(dict.fromkeys(stem for _, found in entries for stem in found))[:MAX_BRIDGED]
    found = {stem: vocabulary[stem] for stem in stems}
    columns = [[term for term in found.get(stem, []) if _simple_form(term, stem)][:BRIDGE_PER_STEM] for stem in stems]
    chosen: list[str] = []
    for position in range(BRIDGE_PER_STEM):
        for column in columns:
            if position < len(column) and column[position] not in chosen:
                chosen.append(column[position])
    return chosen


def _portuguese_root(word: str) -> str:
    """A palavra sem a flexão final (``agendadas`` vira ``agenda``): o que o nome do projeto compartilha com ela."""
    return word[:-3] if len(word) >= 8 else word[:-2] if len(word) >= 6 else word


def _named_in_portuguese(word: str, stems: tuple[str, ...], terms: list[str]) -> bool:
    """
    O projeto já tem a palavra da pergunta nos nomes (``pedido`` em ``PedidoService`` ou num título): ali o português casa e a ponte
    tiraria do topo o arquivo que a pergunta pede (medido no conjunto de perguntas da IDE: sem este corte, 13 perguntas pioraram, e as
    de decisão, convenção e biblioteca, cuja resposta é um documento em português, perdiam o topo para o código). O próprio radical em
    inglês (``cancel`` ao lado de ``cancelado``) não é prova de português, mas ``cliente`` e ``testes`` são: só o radical puro e o
    plural dele ficam de fora.
    """
    english = {form for stem in stems for form in (stem, stem + "s")}
    return any(len(term) <= len(word) + 2 and term not in english for term in terms)


def _simple_form(term: str, stem: str) -> bool:
    """O próprio radical ou o radical com uma terminação comum de palavra (``scheduler`` sim, ``scheduleintervalinvalid`` não)."""
    return term.removeprefix(stem) in _ENDINGS


def _mention_names(query: str) -> list[str]:
    """
    Os nomes de código da pergunta (OrderService, order_service). Quem nomeia uma classe ("se eu mudar o TenantRateLimiter, o
    que quebra?") pede quem a menciona, e as palavras genéricas do resto da frase (mudar, quebra) entram na consulta com o peso
    do nome, o único termo raro: no projeto real medido em 2026-12-06, quem usa a classe ficava nas posições 25 a 73 do canal
    lexical. Não há descarte: a pergunta inteira continua sendo um dos dois canais.
    """
    return [name for name in identifiers(query) if len(name) >= 6 and _CODE_NAME.match(name)]


def _fuse_mention(whole: list[dict], mentioned: list[dict], limit: int) -> tuple[list[dict], list[dict], list[bool]]:
    """
    RRF dos dois canais (pergunta inteira e só os nomes), com o limite por arquivo da busca de uma consulta só. Além dos
    resultados, devolve os candidatos na ordem da nota e o que ``_select`` diz de cada um examinado.
    """
    fused: dict[str, dict] = {}
    for hits in (whole, mentioned):
        for rank, hit in enumerate(hits, start=1):
            entry = fused.setdefault(hit["chunkId"], {"hit": hit, "score": 0.0, "channels": 0})
            entry["score"] += 1 / (RRF_K + rank)
            entry["channels"] += 1
    ranked = sorted(fused.values(), key=lambda entry: (-entry["score"], entry["hit"]["chunkId"]))
    chosen, kept = _select(ranked, limit)
    results = []
    for entry in chosen:
        hit = dict(entry["hit"])
        hit["score"] = round(entry["score"], 6)
        if entry["channels"] > 1:
            hit["retriever"] = "fused"
        results.append(hit)
    return results, ranked, kept


def _select(ranked: list[dict], limit: int) -> tuple[list[dict], list[bool]]:
    """
    Os ``limit`` primeiros, com no máximo ``PER_FILE`` trechos por arquivo. O segundo valor diz, de cada candidato examinado
    até o limite fechar, se ficou ou se perdeu a vez para o teto do arquivo.
    """
    chosen: list[dict] = []
    kept: list[bool] = []
    per_file: dict[str, int] = {}
    for entry in ranked:
        if len(chosen) == limit:
            break
        path = entry["hit"].get("filePath", "")
        if per_file.get(path, 0) == PER_FILE:
            kept.append(False)
            continue
        per_file[path] = per_file.get(path, 0) + 1
        kept.append(True)
        chosen.append(entry)
    return chosen, kept


def _flow(eligible: int, kept: list[bool], limit: int) -> tuple[int, int, int]:
    """
    Quantos candidatos o teto por arquivo tirou, quantos ficaram depois do último lugar e quantos entraram, para um ``limit``
    que pode ser menor que o da seleção (a pergunta que é só o nome corta a lista já pronta).
    """
    examined = returned = 0
    for flag in kept:
        if returned == limit:
            break
        examined += 1
        returned += flag
    return examined - returned, eligible - examined, returned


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
    pool: Pool | None = None,
) -> tuple[list[dict], dict]:
    """Uma rodada da busca. O segundo valor é o que ela viu no caminho, de onde ``search_traced`` monta o rastro."""
    laps: dict[str, float] = {}
    mark = time.perf_counter()
    expanded = expand(query) if expand_query else None
    lookup = expanded.text if expanded is not None else query
    mark = _lap(laps, "expand", mark)
    include = path_prefixes if path_prefixes is not None or pool is None else pool.include
    exclude = pool.exclude if pool is not None else None
    lexical = index.lexical_scored(index_root, project_id, lookup, _CANDIDATES, include, exclude)
    mark = _lap(laps, "lexical", mark)
    # Radicais curtos demais ('model', 'token') casam centenas de símbolos e afogam o RRF; só os específicos.
    stems = [stem for stem in (expanded.added if expanded is not None else ()) if len(stem) >= 6] or None
    wanted_names = identifiers(lookup)
    symbols = index.symbols(index_root, project_id, wanted_names, _CANDIDATES, stems=stems, prefixes=include, excluded=exclude)
    mark = _lap(laps, "symbols", mark)
    channels = (
        ("lexical", [(hit, {"bm25": bm25}) for hit, bm25 in lexical]),
        ("symbol", [(hit, {"tier": index.symbol_tier(hit["score"])}) for hit in symbols]),
    )
    fused: dict[str, dict] = {}
    for source, hits in channels:
        for rank, (hit, evidence) in enumerate(hits, start=1):
            entry = fused.setdefault(hit["chunkId"], {"hit": hit, "score": 0.0, "sources": set(), "channels": {}})
            entry["score"] += 1 / (RRF_K + rank)
            entry["sources"].add(source)
            entry["channels"][source] = {"rank": rank, **evidence, "rrf": 1 / (RRF_K + rank)}
            if source == "lexical":
                entry["hit"] = hit
    terms = index.query_terms(lookup)
    bodies = index.chunk_bodies(index_root, project_id, list(fused))
    about_tests = any(term.startswith(_ASKS_FOR_TESTS) for term in terms)
    names = [name for name in identifiers(lookup) if len(name) >= 6 and _CODE_NAME.match(name)]
    for chunk_id, entry in fused.items():
        body = bodies.get(chunk_id, "")
        matched = _matched(f"{entry['hit'].get('heading', '')} {body}", terms)
        bonus = _coverage(len(matched), len(terms))
        entry["score"] += bonus
        entry["coverage"] = {"matched": len(matched), "total": len(terms), "bonus": bonus}
        entry["matchedTerms"] = matched
        entry["weights"] = {"test": 1.0, "comment": 1.0}
        if not about_tests and is_test_path(entry["hit"].get("filePath", "")):
            entry["score"] *= TEST_WEIGHT
            entry["weights"]["test"] = TEST_WEIGHT
        if names and "symbol" not in entry["sources"] and _only_in_comments(entry["hit"].get("filePath", ""), body, names):
            entry["score"] *= COMMENT_WEIGHT
            entry["weights"]["comment"] = COMMENT_WEIGHT
    mark = _lap(laps, "fuse", mark)
    matched_channels = len(fused)
    if relations and path_prefixes is None and fused:
        _relate(index_root, project_id, fused, about_tests, NEIGHBOR_BOOST if neighbor_boost is None else neighbor_boost)
    _lap(laps, "relations", mark)
    wanted = set(technologies or ())
    ranked = sorted(
        (entry for entry in fused.values() if not wanted or not entry["hit"].get("technologies") or wanted & set(entry["hit"]["technologies"])),
        key=lambda entry: (-entry["score"], entry["hit"]["chunkId"]),
    )
    chosen, kept = _select(ranked, limit)
    results = []
    for entry in chosen:
        hit = dict(entry["hit"])
        hit["score"] = round(entry["score"], 6)
        hit["retriever"] = "fused" if len(entry["sources"]) > 1 else next(iter(entry["sources"]))
        results.append(hit)
    run = {
        "terms": terms,
        "added": list(expanded.added) if expanded is not None else [],
        "symbolNames": wanted_names,
        "symbolStems": stems or [],
        "candidates": {"lexical": len(lexical), "symbol": len(symbols), "fused": matched_channels, "injected": len(fused) - matched_channels},
        "technology": len(fused) - len(ranked),
        "entries": fused,
        "ranked": ranked,
        "kept": kept,
        "timingsMs": laps,
    }
    return results, run


def _round(kind: str, run: dict, limit: int) -> dict:
    per_file, beyond, returned = _flow(len(run["ranked"]), run["kept"], limit)
    return {
        "kind": kind,
        "terms": run["terms"],
        "added": run["added"],
        "symbolNames": run["symbolNames"],
        "symbolStems": run["symbolStems"],
        "candidates": run["candidates"],
        "dropped": {"technology": run["technology"], "perFile": per_file, "beyondLimit": beyond},
        "returned": returned,
        "timingsMs": run["timingsMs"],
    }


def _explain(position: int, hit: dict, rounds: list[tuple[str, dict, int, list[dict]]], between_rounds: bool) -> dict:
    """
    De onde veio a nota de um resultado. Numa rodada só, a nota é a da rodada; em duas, é a soma do RRF da posição dele em
    cada uma, e as notas de dentro de cada rodada ficam como explicação da posição, não como parcela.
    """
    passes = []
    for kind, run, _, hits in rounds:
        rank = next((at for at, other in enumerate(hits, start=1) if other["chunkId"] == hit["chunkId"]), None)
        if rank is None:
            continue
        entry = run["entries"][hit["chunkId"]]
        passes.append({
            "round": kind,
            "rank": rank,
            "rrf": 1 / (RRF_K + rank) if between_rounds else None,
            "score": round(entry["score"], 6),
            "lexical": entry.get("channels", {}).get("lexical"),
            "symbol": entry.get("channels", {}).get("symbol"),
            "coverage": entry.get("coverage"),
            "matchedTerms": entry.get("matchedTerms", []),
            "weights": entry.get("weights"),
            "relation": entry.get("relation"),
        })
    return {
        "position": position,
        "chunkId": hit["chunkId"],
        "filePath": hit["filePath"],
        "heading": hit["heading"],
        "startLine": hit["startLine"],
        "score": hit["score"],
        "fusion": "rounds" if between_rounds else "channels",
        "passes": passes,
    }


def _lap(laps: dict[str, float], name: str, since: float) -> float:
    now = time.perf_counter()
    laps[name] = round((now - since) * 1000, 3)
    return now


def _elapsed(since: float) -> float:
    return round((time.perf_counter() - since) * 1000, 3)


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
    pulled_by: dict[str, str] = {}
    for rank, (seed, score) in enumerate(seeds, start=1):
        partners = [target for target, kind in depends.get(seed, {}).items() if kind == graph.TESTS] + pairs.get(seed, [])
        for partner in partners:
            if partner not in best:
                if partner not in injected or score * _BELOW > injected[partner]:
                    pulled_by[partner] = seed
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
            entry["relation"] = {"gain": gain}
    for path, score in injected.items():
        hit = index.leading(index_root, project_id, path)
        if hit is not None:
            fused[hit["chunkId"]] = {"hit": hit, "score": score, "sources": {"relation"}, "relation": {"injectedBy": pulled_by[path]}}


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


def _matched(text: str, terms: list[str]) -> list[str]:
    lowered = text.lower()
    return [term for term in terms if term in lowered]


def _coverage(matched: int, total: int) -> float:
    """Desempate pequeno (menor que um degrau do RRF): quanto dos termos do pedido aparece no trecho e no título."""
    if not total:
        return 0.0
    return COVERAGE_WEIGHT * matched / total
