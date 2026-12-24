"""O que duas capacidades, uma de cada lado, têm a favor e contra serem a mesma: a comparação de um par, sem decidir nada.

Função pura sobre ``signals``. Na ordem do documento 5: a rota (e o verbo, no endpoint), o conjunto de chamadas externas, a forma do conjunto e o
nome. Cada achado sai como um item com a classe de confiança dele; quem dá o tipo da correspondência é ``matcher``. O que não pôde ser comparado
(layout não tem rota própria, um lado sem chamada fora do núcleo comum) sai dito em ``not_compared``, nunca como concordância nem como diferença.
"""

from __future__ import annotations

from dataclasses import dataclass

from knowledge.analysis import strength
from knowledge.parity.identity import Call
from knowledge.parity.signals import Capability
from knowledge.surface import LAYOUT

ROUTE = "route"
CALLS = "calls"
SHAPE = "shape"
NAME = "name"
EVIDENCES = (ROUTE, CALLS, SHAPE, NAME)

ROUTE_EQUAL = "route_equal"
ROUTE_DIFFERS = "route_differs"
CALLS_SAME = "calls_same"
CALLS_CONTAINED = "calls_contained"
CALLS_OVERLAP = "calls_overlap"
CALLS_PARTIAL = "calls_partial"
CALLS_DISJOINT = "calls_disjoint"
CALLS_ONLY_LEGACY = "calls_only_legacy"
CALLS_ONLY_MODERN = "calls_only_modern"
SHAPE_EQUAL = "shape_equal"
NAME_SIMILAR = "name_similar"
# As relações em que os conjuntos de chamadas concordam: sustentam uma correspondência. ``calls_partial`` só abre candidato.
AGREEING = (CALLS_SAME, CALLS_CONTAINED, CALLS_OVERLAP)

ROUTE_LAYOUT = "route_layout"
ROUTE_UNRESOLVED = "route_unresolved"
CALLS_LEGACY_SIDE = "calls_legacy_side"
CALLS_MODERN_SIDE = "calls_modern_side"
CALLS_LEGACY_EMPTY = "calls_legacy_empty"
CALLS_MODERN_EMPTY = "calls_modern_empty"

# Uma forma com uma chamada só (um ``GET`` de dois segmentos) é de meio projeto: não diz nada.
MIN_SHAPE = 2


@dataclass(frozen=True)
class Item:
    kind: str
    finding: str
    confidence: str
    count: int = 1
    verb_unknown: int = 0
    legacy: str | None = None
    modern: str | None = None
    tokens: tuple[str, ...] = ()
    calls: tuple[Call, ...] = ()


@dataclass(frozen=True)
class Shared:
    """As chamadas dos dois conjuntos, postas lado a lado: as iguais por verbo e caminho, as iguais só pelo caminho (um dos lados não escreve o verbo) e as que sobram."""

    exact: tuple[tuple[Call, Call], ...]
    by_path: tuple[tuple[Call, Call], ...]
    only_legacy: tuple[Call, ...]
    only_modern: tuple[Call, ...]

    @property
    def count(self) -> int:
        return len(self.exact) + len(self.by_path)

    @property
    def covered_legacy(self) -> frozenset[Call]:
        return frozenset(left for left, _ in (*self.exact, *self.by_path))

    @property
    def covered_modern(self) -> frozenset[Call]:
        return frozenset(right for _, right in (*self.exact, *self.by_path))

    @property
    def relation(self) -> str:
        if not self.count:
            return CALLS_DISJOINT
        if not self.only_legacy and not self.only_modern:
            return CALLS_SAME
        if not self.only_legacy or not self.only_modern:
            return CALLS_CONTAINED
        smaller = self.count + min(len(self.only_legacy), len(self.only_modern))
        return CALLS_OVERLAP if 2 * self.count >= smaller else CALLS_PARTIAL


@dataclass(frozen=True)
class Compared:
    route: Item | None
    shared: Shared | None
    calls_confidence: str | None
    not_compared: tuple[str, ...]

    @property
    def relation(self) -> str | None:
        return self.shared.relation if self.shared is not None else None


def shared(legacy: frozenset[Call], modern: frozenset[Call]) -> Shared:
    exact = sorted(found for found in legacy & modern if found.verb)
    left = sorted(legacy.difference(exact))
    right = sorted(modern.difference(exact))
    by_path: list[tuple[Call, Call]] = []
    for found in list(left):
        other = next((item for item in right if item.path == found.path and item.host == found.host and (not found.verb or not item.verb)), None)
        if other is not None:
            by_path.append((found, other))
            left.remove(found)
            right.remove(other)
    return Shared(tuple((found, found) for found in exact), tuple(by_path), tuple(left), tuple(right))


def compare(legacy: Capability, modern: Capability, legacy_has_calls: bool, modern_has_calls: bool) -> Compared:
    """``legacy`` e ``modern`` são da mesma família (tela e layout entre si, endpoint com endpoint): quem chama garante."""
    not_compared: list[str] = []
    route = _route(legacy, modern, not_compared)
    found = _calls(legacy, modern, legacy_has_calls, modern_has_calls, not_compared)
    confidence = None
    if found is not None:
        confidence = strength.weakest(legacy.calls_confidence, modern.calls_confidence or strength.INFERRED)
    return Compared(route, found, confidence, tuple(not_compared))


def _route(legacy: Capability, modern: Capability, not_compared: list[str]) -> Item | None:
    if legacy.kind != modern.kind or legacy.kind == LAYOUT:
        not_compared.append(ROUTE_LAYOUT)
        return None
    if not (legacy.routed and modern.routed):
        not_compared.append(ROUTE_UNRESOLVED)
        return None
    same = legacy.route == modern.route and (legacy.method or "").upper() == (modern.method or "").upper()
    return Item(ROUTE, ROUTE_EQUAL if same else ROUTE_DIFFERS, strength.weakest(legacy.confidence, modern.confidence), legacy=_written(legacy), modern=_written(modern))


def _written(item: Capability) -> str:
    return f"{item.method.upper()} {item.path}" if item.method else str(item.path)


def _calls(legacy: Capability, modern: Capability, legacy_has_calls: bool, modern_has_calls: bool, not_compared: list[str]) -> Shared | None:
    reasons = [
        reason for missing, reason in (
            (not legacy_has_calls, CALLS_LEGACY_SIDE), (not modern_has_calls, CALLS_MODERN_SIDE),
            (legacy_has_calls and not legacy.calls, CALLS_LEGACY_EMPTY), (modern_has_calls and not modern.calls, CALLS_MODERN_EMPTY),
        ) if missing
    ]
    not_compared.extend(reasons)
    return None if reasons else shared(legacy.calls, modern.calls)


def calls_for(found: Compared) -> Item | None:
    """As chamadas em comum, como evidência a favor; nenhuma em comum não é evidência a favor de nada."""
    if found.shared is None or not found.shared.count:
        return None
    relation = found.shared.relation
    confidence = strength.AMBIGUOUS if relation == CALLS_PARTIAL else found.calls_confidence
    kept = tuple(right if not left.verb else left for left, right in (*found.shared.exact, *found.shared.by_path))
    return Item(CALLS, relation, confidence, count=found.shared.count, verb_unknown=len(found.shared.by_path), calls=kept)


def calls_against(found: Compared) -> list[Item]:
    if found.shared is None:
        return []
    if not found.shared.count:
        return [Item(CALLS, CALLS_DISJOINT, found.calls_confidence, count=0)]
    return [
        Item(CALLS, finding, found.calls_confidence, count=len(left), calls=left)
        for finding, left in ((CALLS_ONLY_LEGACY, found.shared.only_legacy), (CALLS_ONLY_MODERN, found.shared.only_modern)) if left
    ]


def name(legacy: Capability, modern: Capability) -> Item | None:
    common = sorted(legacy.tokens & modern.tokens)
    return Item(NAME, NAME_SIMILAR, strength.AMBIGUOUS, count=len(common), tokens=tuple(common)) if common else None


def shape(legacy: Capability, modern: Capability, unique_legacy: bool, unique_modern: bool) -> Item | None:
    """A forma só vale quando é de uma capacidade só em cada lado: uma forma repetida aponta várias e não abre candidato."""
    if len(legacy.calls) < MIN_SHAPE or legacy.shape != modern.shape or not (unique_legacy and unique_modern):
        return None
    return Item(SHAPE, SHAPE_EQUAL, strength.AMBIGUOUS, count=len(legacy.calls))
