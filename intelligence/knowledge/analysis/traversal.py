"""A travessia reversa do impacto: de uma ou mais sementes, quem depende delas, até a profundidade pedida, com o caminho e a força de cada achado.

Função pura sobre uma pergunta injetada (``incoming``: quem depende de um arquivo), então roda igual sobre a fatia do índice e sobre um
dicionário de teste. Não lê banco, não lê disco e não sabe de contrato; a classe do caminho é de ``strength``.

**Por que largura sobre a fatia e não CTE recursiva.** A fase 2 mediu a CTE do SQLite em ``graph_edges`` com o destino já ligado (documento 11,
seção 6). O esquema que valeu, porém, guarda a chave bruta (``cs:Pedido``) e liga na consulta (documento 4, seção 5): a CTE precisaria
repetir a ligação por linguagem dentro do SQL, e a de hoje só existe em ``knowledge.graph``. A largura chama essa ligação uma vez por arquivo
visitado e para onde o teto manda; a medida no próprio Spock está no PR e no documento 4.

Regras: menor distância por arquivo (a primeira vez que a largura o alcança); no mesmo salto, a classe mais firme; ``broken`` e o que está abaixo do
piso pedido não são atravessados; ``ambiguous`` **entra no resultado como ``possible``, mas não é atravessada** (quem depende dele por essa via não
é procurado), e os candidatos da chave vão junto como pontos de atenção. Tetos por salto e total cortam os de menor força primeiro e contam o que
cortaram: os arquivos que só se alcançariam por um arquivo cortado não são visitados, então ``omitted`` é o que a travessia viu e não mostrou,
não uma estimativa do que existiria além.
"""

from __future__ import annotations

from collections.abc import Callable, Collection, Sequence
from dataclasses import dataclass

from knowledge.analysis import strength
from knowledge.analysis.records import Edge
from knowledge.structure import IMPORTS, TESTS, USES

# As relações entre arquivos que o grafo de hoje liga e que levam impacto: quem importa, quem usa o tipo e o teste. ``touches``, ``violates``, ``changes``,
# ``anchors`` e ``includes`` são evidência de documentos do motor e nunca ligam um arquivo a outro por dependência.
RELATIONS = (IMPORTS, USES, TESTS)


@dataclass(frozen=True)
class Reached:
    """Um arquivo alcançado. ``path`` vai da semente até ele; ``hops`` são as arestas desse caminho, na mesma ordem (uma a menos que ``path``)."""

    file: str
    distance: int
    strength: str
    path_confidence: str
    path: tuple[str, ...]
    hops: tuple[Edge, ...]

    @property
    def kind(self) -> str:
        """O tipo da última aresta: como ``users`` mostra a relação quando o arquivo é dependente direto."""
        return self.hops[-1].kind

    @property
    def candidates(self) -> tuple[str, ...]:
        return self.hops[-1].candidates if self.strength == strength.POSSIBLE else ()

    @property
    def candidates_total(self) -> int:
        return self.hops[-1].candidates_total if self.strength == strength.POSSIBLE else 0


@dataclass(frozen=True)
class Cut:
    """O que a travessia viu e não mostrou: por salto (``(salto, quantos)``) e pelo teto total."""

    by_depth: tuple[tuple[int, int], ...] = ()
    by_total: int = 0

    @property
    def omitted(self) -> int:
        return sum(count for _, count in self.by_depth) + self.by_total


@dataclass(frozen=True)
class Walk:
    reached: tuple[Reached, ...]
    cut: Cut


@dataclass(frozen=True)
class _Step:
    file: str
    path: tuple[str, ...]
    hops: tuple[Edge, ...]
    confidence: str | None

    def extend(self, edge: Edge) -> _Step:
        return _Step(edge.source, (*self.path, edge.source), (*self.hops, edge), strength.weakest(self.confidence, edge.confidence))


def walk(
    seeds: Sequence[str],
    incoming: Callable[[str], Sequence[Edge]],
    *,
    depth: int,
    kinds: Collection[str] = RELATIONS,
    floor: str | None = None,
    max_per_depth: int,
    max_total: int,
) -> Walk:
    """
    Quem depende de ``seeds`` até ``depth`` saltos, em ordem de salto, depois da mais firme para a mais fraca, depois por caminho. ``kinds`` filtra pelo tipo
    com que a relação aparece (um teste que depende de produção é ``tests``); ``floor`` é a classe mínima de uma aresta atravessada (``None``: todas menos
    ``broken``). As sementes nunca saem como alcançadas.
    """
    roots = tuple(dict.fromkeys(seeds))
    seen = set(roots)
    frontier = [_Step(seed, (seed,), (), None) for seed in roots]
    reached: list[Reached] = []
    by_depth: list[tuple[int, int]] = []
    by_total = 0
    for distance in range(1, depth + 1):
        found = _discover(frontier, incoming, seen, kinds, floor)
        ordered = sorted(found.values(), key=lambda step: (strength.order(_strength(step)), step.file))
        seen.update(found)
        kept = ordered[:max_per_depth]
        if len(ordered) > len(kept):
            by_depth.append((distance, len(ordered) - len(kept)))
        room = max_total - len(reached)
        trimmed = kept[: max(room, 0)]
        by_total += len(kept) - len(trimmed)
        reached.extend(Reached(step.file, distance, _strength(step), step.confidence or "", step.path, step.hops) for step in trimmed)
        if len(trimmed) < len(kept):
            break
        # Quem só chegou pela dúvida fica no resultado e não abre caminho: o que dependeria dele só seria afirmado por uma aresta que o índice não afirma.
        frontier = [step for step in trimmed if step.confidence != strength.AMBIGUOUS]
        if not frontier:
            break
    return Walk(tuple(reached), Cut(tuple(by_depth), by_total))


def _discover(frontier: list[_Step], incoming: Callable[[str], Sequence[Edge]], seen: set[str], kinds: Collection[str], floor: str | None) -> dict[str, _Step]:
    """Os arquivos novos que a fronteira alcança neste salto, cada um pelo melhor caminho (classe mais firme; empate, o primeiro que a largura achou)."""
    found: dict[str, _Step] = {}
    for node in frontier:
        for edge in incoming(node.file):
            if edge.source in seen or edge.kind not in kinds or not strength.traversable(edge.confidence, floor):
                continue
            step = node.extend(edge)
            current = found.get(edge.source)
            if current is None or strength.rank(step.confidence or "") > strength.rank(current.confidence or ""):
                found[edge.source] = step
    return found


def _strength(step: _Step) -> str:
    return strength.classify(step.confidence or strength.INFERRED)
