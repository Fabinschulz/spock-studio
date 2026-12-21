"""Quais arquivos do impacto mudaram depois da indexação: o hash do trecho que a aresta guardou contra o arquivo de hoje.

Lê o disco (nunca o banco) e só quando quem pergunta passa a pasta do projeto; sem ela nada é lido e a análise diz que não conferiu. A regra é a de
``stale`` em ``graph.neighbors`` (``graph.changed_since_index``): trecho igual, a aresta continua em pé; trecho diferente ou arquivo ausente, ela
pode estar velha; arquivo que não dá para ler fica de fora, porque não se sabe.
"""

from __future__ import annotations

from collections.abc import Iterable

from knowledge import graph
from knowledge.analysis.records import Edge


def stale_files(root: str, edges: Iterable[Edge]) -> tuple[str, ...]:
    """Dos arquivos de quem depende (``Edge.source``) nas arestas dadas, os que mudaram no trecho onde a relação foi vista."""
    spans: dict[str, set[tuple[int, int, str]]] = {}
    for edge in edges:
        found = edge.evidence
        if found is not None and found.snippet_hash is not None:
            spans.setdefault(found.file, set()).add((found.start_line, found.end_line, found.snippet_hash))
    return tuple(graph.changed_since_index(root, {file: sorted(held) for file, held in spans.items()}))
