"""Quais arquivos do impacto mudaram depois da indexação: o hash do trecho que a aresta guardou contra o arquivo de hoje.

Lê o disco (nunca o banco) e só quando quem pergunta passa a pasta do projeto; sem ela nada é lido e a análise diz que não conferiu. A regra é a de
``stale`` em ``graph.neighbors`` (``graph.changed_since_index``): trecho igual, a aresta continua em pé; trecho diferente ou arquivo ausente, ela
pode estar velha; arquivo que não dá para ler fica de fora, porque não se sabe.
"""

from __future__ import annotations

from collections.abc import Iterable

from knowledge import graph
from knowledge.analysis.records import Edge


def spans_of(edges: Iterable[Edge]) -> list[list]:
    """O que conferir no disco para estas arestas, em forma de JSON (``[[arquivo, [[linha inicial, linha final, hash], ...]], ...]``) e em ordem estável: é o que a travessia guarda no lugar das arestas."""
    spans: dict[str, set[tuple[int, int, str]]] = {}
    for edge in edges:
        found = edge.evidence
        if found is not None and found.snippet_hash is not None:
            spans.setdefault(found.file, set()).add((found.start_line, found.end_line, found.snippet_hash))
    return [[file, [list(span) for span in sorted(held)]] for file, held in sorted(spans.items())]


def stale_files(root: str, spans: Iterable[list]) -> tuple[str, ...]:
    """Dos arquivos de quem depende (``spans_of``), os que mudaram no trecho onde a relação foi vista."""
    return tuple(graph.changed_since_index(root, {file: [tuple(span) for span in held] for file, held in spans}))
