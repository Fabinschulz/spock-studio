"""A travessia do impacto: de uma ou mais sementes, quem depende delas (ou de quem elas dependem), até a profundidade pedida, com o caminho e a força de cada achado.

Função pura sobre uma pergunta injetada (as arestas de um arquivo) e sobre qual ponta da aresta vem depois (``far``: quem depende, por padrão; o dependido, no
sentido de saída), então roda igual sobre a fatia do índice e sobre um dicionário de teste. Não lê banco, não lê disco e não sabe de contrato; a classe do caminho é
de ``strength``.

**Por que largura sobre a fatia e não CTE recursiva.** A fase 2 mediu a CTE do SQLite em ``graph_edges`` com o destino já ligado (documento 11,
seção 6). O esquema que valeu, porém, guarda a chave bruta (``cs:Pedido``) e liga na consulta (documento 4, seção 5): a CTE precisaria
repetir a ligação por linguagem dentro do SQL, e a de hoje só existe em ``knowledge.graph``. A largura chama essa ligação uma vez por arquivo
visitado e para onde o teto manda; a medida no próprio Spock está no PR e no documento 4.

Regras: menor distância por arquivo (a primeira vez que a largura o alcança); no mesmo salto, a classe mais firme; ``broken`` e o que está abaixo do
piso pedido não são atravessados; ``ambiguous`` **entra no resultado como ``possible``, mas não é atravessada** (quem depende dele por essa via não
é procurado), e os candidatos da chave vão junto como pontos de atenção. Tetos por salto e total cortam os de menor força primeiro, com um décimo
das vagas guardado para os testes, e contam o que cortaram: os arquivos que só se alcançariam por um arquivo cortado não são visitados, então
``omitted`` é o que a travessia viu e não mostrou, não uma estimativa do que existiria além.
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

# Um décimo das vagas de um teto é dos testes. Entre arquivos da mesma força quem decide o corte é o caminho, e num alvo com centenas de
# dependentes uma pasta de testes que ordena depois da de produção sumiria inteira da resposta.
TEST_SHARE = 10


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

    def extend(self, edge: Edge, found: str) -> _Step:
        return _Step(found, (*self.path, found), (*self.hops, edge), strength.weakest(self.confidence, edge.confidence))


def source_of(edge: Edge) -> str:
    """O sentido de entrada: a travessia vai da aresta para quem depende."""
    return edge.source


def target_of(edge: Edge) -> str:
    """O sentido de saída: a travessia vai da aresta para aquele de quem se depende."""
    return edge.target


def usable(edge: Edge, kinds: Collection[str], floor: str | None) -> bool:
    """Se a travessia segue a aresta: do tipo pedido e da classe que o piso deixa."""
    return edge.kind in kinds and strength.traversable(edge.confidence, floor)


def walk(
    seeds: Sequence[str],
    incoming: Callable[[str], Sequence[Edge]],
    *,
    depth: int,
    kinds: Collection[str] = RELATIONS,
    floor: str | None = None,
    max_per_depth: int,
    max_total: int,
    far: Callable[[Edge], str] = source_of,
    until: str | None = None,
    slack: int = 0,
    past_doubt: bool = False,
) -> Walk:
    """
    Quem depende de ``seeds`` (ou, com ``far=target_of``, de quem elas dependem) até ``depth`` saltos, em ordem de salto, depois da mais firme para a mais fraca,
    depois por caminho. ``kinds`` filtra pelo tipo com que a relação aparece (um teste que depende de produção é ``tests``); ``floor`` é a classe mínima de uma aresta
    atravessada (``None``: todas menos ``broken``). As sementes nunca saem como alcançadas. ``until`` faz a travessia parar ``slack`` saltos depois de achar aquele
    arquivo, sem abrir o resto do projeto; ``past_doubt`` atravessa também o que só chegou por chave ambígua, para quem mede distância sobre arestas já escolhidas.
    """
    roots = tuple(dict.fromkeys(seeds))
    seen = set(roots)
    frontier = [_Step(seed, (seed,), (), None) for seed in roots]
    reached: list[Reached] = []
    by_depth: list[tuple[int, int]] = []
    by_total = 0
    last = depth
    for distance in range(1, depth + 1):
        if distance > last:
            break
        found = _discover(frontier, incoming, seen, kinds, floor, far)
        ordered = sorted(found.values(), key=lambda step: (strength.order(_strength(step)), step.file))
        seen.update(found)
        if until is not None and until in found:
            last = min(depth, distance + slack)
        kept = min(len(ordered), max_per_depth)
        if len(ordered) > kept:
            by_depth.append((distance, len(ordered) - kept))
        trimmed = _fit(ordered, min(kept, max(max_total - len(reached), 0)))
        by_total += kept - len(trimmed)
        reached.extend(Reached(step.file, distance, _strength(step), step.confidence or "", step.path, step.hops) for step in trimmed)
        if len(trimmed) < kept:
            break
        # Quem só chegou pela dúvida fica no resultado e não abre caminho: o que dependeria dele só seria afirmado por uma aresta que o índice não afirma.
        frontier = [step for step in trimmed if past_doubt or step.confidence != strength.AMBIGUOUS]
        if not frontier:
            break
    return Walk(tuple(reached), Cut(tuple(by_depth), by_total))


def _fit(ordered: list[_Step], limit: int) -> list[_Step]:
    """
    Os ``limit`` que ficam de ``ordered`` (do mais firme ao mais fraco), na mesma ordem. São os primeiros; só quando entre eles há menos testes que
    a reserva, os últimos que não são teste cedem lugar aos primeiros testes que ficaram de fora. A reserva é um mínimo, nunca um teto.
    """
    kept = ordered[:limit]
    missing = limit // TEST_SHARE - sum(map(_is_test, kept))
    spare = [step for step in ordered[limit:] if _is_test(step)][: max(missing, 0)]
    give_way = len(spare)
    for at in reversed(range(len(kept))):
        if give_way and not _is_test(kept[at]):
            del kept[at]
            give_way -= 1
    return kept + spare


def _is_test(step: _Step) -> bool:
    return step.hops[-1].kind == TESTS


def _discover(
    frontier: list[_Step], incoming: Callable[[str], Sequence[Edge]], seen: set[str], kinds: Collection[str], floor: str | None, far: Callable[[Edge], str],
) -> dict[str, _Step]:
    """Os arquivos novos que a fronteira alcança neste salto, cada um pelo melhor caminho (classe mais firme; empate, o primeiro que a largura achou)."""
    found: dict[str, _Step] = {}
    for node in frontier:
        for edge in incoming(node.file):
            reached = far(edge)
            if reached in seen or not usable(edge, kinds, floor):
                continue
            step = node.extend(edge, reached)
            current = found.get(reached)
            if current is None or strength.rank(step.confidence or "") > strength.rank(current.confidence or ""):
                found[reached] = step
    return found


def _strength(step: _Step) -> str:
    return strength.classify(step.confidence or strength.INFERRED)
