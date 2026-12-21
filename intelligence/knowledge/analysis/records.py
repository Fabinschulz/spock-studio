"""Os registros imutáveis que as análises trocam entre si: a aresta como a fatia a entrega e o estado de leitura de um arquivo.

Ficam fora de ``slice`` para que a travessia e os pontos cegos, que só leem estruturas em memória, não dependam do módulo que abre o banco.
Sem comportamento: só campos.
"""

from __future__ import annotations

from dataclasses import dataclass


@dataclass(frozen=True)
class Evidence:
    """Onde, no arquivo de quem depende, o extrator viu a relação: linhas e hash do trecho (nunca o trecho)."""

    file: str
    start_line: int
    end_line: int
    snippet_hash: str | None


@dataclass(frozen=True)
class Edge:
    """``source`` depende de ``target``. ``candidates`` só vem em aresta ``ambiguous`` (os primeiros, e ``candidates_total`` com a contagem)."""

    source: str
    target: str
    kind: str
    confidence: str
    evidence: Evidence | None = None
    candidates: tuple[str, ...] = ()
    candidates_total: int = 0


@dataclass(frozen=True)
class FileFacts:
    """O que o índice sabe de um arquivo e que a análise precisa para dizer o que não enxerga: o estado de leitura e o corte de arestas."""

    path: str
    state: str
    language: str | None = None
    edges_dropped: int = 0
    unmapped_name: str | None = None
