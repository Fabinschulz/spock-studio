from __future__ import annotations

import re

from knowledge import index
from knowledge.chunking import is_test_path
from knowledge.query_expand import expand

RRF_K = 60
_CANDIDATES = 50
# Num projeto grande, nomes de teste em português casam com as palavras da pergunta e empurravam a produção para fora do
# topo (validação real M1). Peso menor, não exclusão: sem nada melhor, o teste ainda aparece.
TEST_WEIGHT = 0.5
# Mais de dois trechos do mesmo arquivo gastam o contexto com repetição.
PER_FILE = 2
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
) -> list[dict]:
    """
    ``technologies`` são as stacks do projeto: um documento marcado com outras stacks (uma seção Angular da pasta Organização,
    num projeto React) fica de fora. Documento sem marca vale para todos; sem stacks, nada é filtrado.

    Com ``expand_query`` (padrão), a consulta em português ganha sinônimos em inglês do glossário antes do FTS e dos
    símbolos: o mesmo caminho usado pelo workflow, pela investigação e pelo MCP.

    ``path_prefixes`` restringe a busca a documentos cujo caminho começa por um dos prefixos: a investigação de gestão lê o
    índice do projeto, mas só as decisões e os itens externos, nunca arquivo.
    """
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
    for chunk_id, entry in fused.items():
        body = bodies.get(chunk_id, "")
        entry["score"] += _coverage(f"{entry['hit'].get('heading', '')} {body}", terms)
        if not about_tests and is_test_path(entry["hit"].get("filePath", "")):
            entry["score"] *= TEST_WEIGHT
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


def _coverage(text: str, terms: list[str]) -> float:
    """Desempate pequeno (menor que um degrau do RRF): quanto dos termos do pedido aparece no trecho e no título."""
    if not terms:
        return 0.0
    lowered = text.lower()
    return 0.0002 * sum(1 for term in terms if term in lowered) / len(terms)
