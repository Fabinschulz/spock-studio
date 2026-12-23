"""O fecho de um arquivo: ele mesmo e tudo de que ele depende, direta ou indiretamente, pela travessia de saída de ``traversal``.

É o que um ponto de entrada puxa do projeto quando parte do arquivo da tela (ou, sem ele, do arquivo que declara a rota). **É por arquivo, e isso é uma
aproximação declarada**: importar um arquivo traz tudo o que ele importa, inclusive o que a tela não usa (um arquivo que só reexporta outros leva todos
juntos), e dois pontos de entrada com a mesma origem têm o mesmo fecho. Não existe aresta de chamada no grafo; quem lê o fecho decide o que fazer com isso.

Função pura sobre a pergunta injetada (de quem um arquivo depende), como ``traversal``: não lê banco, não lê disco e não sabe de contrato. Segue ``imports``
e ``uses``; ``tests`` não entra, porque um teste depende da produção e não o contrário. A regra das classes é a da travessia: ``broken`` não é atravessada
e ``ambiguous`` entra como ``possible`` sem ser atravessada.
"""

from __future__ import annotations

from collections.abc import Callable, Sequence
from dataclasses import dataclass

from knowledge.analysis import strength, traversal
from knowledge.analysis.records import Edge, Evidence
from knowledge.structure import IMPORTS, USES

RELATIONS = (IMPORTS, USES)
# A travessia é em largura e para sozinha quando não há arquivo novo; o teto de saltos só existe para um grafo degenerado não rodar sem fim.
MAX_DEPTH = 32
# O teto de arquivos de um fecho, a origem incluída. Quem passa dele é um arquivo que puxa o projeto inteiro: o fecho sai cortado e dito.
MAX_FILES = 2000


@dataclass(frozen=True)
class Member:
    """Um arquivo do fecho. ``via`` é o arquivo anterior no menor caminho desde a origem e ``evidence`` é onde ele nomeia este; a origem não tem nenhum dos dois."""

    file: str
    distance: int
    strength: str
    via: str | None = None
    evidence: Evidence | None = None


@dataclass(frozen=True)
class Closure:
    """``members`` começa pela origem e segue em ordem de salto, depois da relação mais firme para a mais fraca, depois por caminho."""

    origin: str
    members: tuple[Member, ...]
    # Quantos arquivos a travessia viu e o teto não deixou entrar: o que só se alcançaria por eles não foi visitado.
    omitted: int = 0

    @property
    def depth(self) -> int:
        return self.members[-1].distance

    @property
    def files(self) -> frozenset[str]:
        return frozenset(member.file for member in self.members)

    @property
    def depth_exhausted(self) -> bool:
        """O último salto permitido ainda achou arquivo: pode haver mais além dele."""
        return self.depth >= MAX_DEPTH


def of(origin: str, outgoing: Callable[[str], Sequence[Edge]], max_files: int = MAX_FILES) -> Closure:
    """O fecho de ``origin`` sobre ``outgoing`` (as arestas de saída de um arquivo), até ``max_files`` arquivos com a origem."""
    walked = traversal.walk(
        [origin], outgoing, far=traversal.target_of, depth=MAX_DEPTH, kinds=RELATIONS, max_per_depth=max_files, max_total=max(max_files - 1, 0),
    )
    reached = (Member(item.file, item.distance, item.strength, item.path[-2], item.hops[-1].evidence) for item in walked.reached)
    return Closure(origin, (Member(origin, 0, strength.STRONG), *reached), walked.cut.omitted)
