"""O casamento determinístico de um par: de dois lados lidos, as correspondências com o tipo, as evidências e a menor classe, e quem ficou sem par.

Função pura sobre ``signals`` e ``evidence``: não lê índice nem grava nada, e o mesmo par de lados dá sempre o mesmo resultado. As regras foram
fixadas antes da medida (documento 9, entrega 5.7):

- ``matched``: o contrato aponta este par e nenhum outro. Rota igual; ou chamadas que concordam (iguais, contidas ou sobrepostas) sem rival.
- ``grouped``: as chamadas concordam, mas outra capacidade de um dos lados cobre as mesmas chamadas: o contrato aponta um grupo, não um par.
- ``conflicting``: rota igual e chamadas sem nada em comum.
- ``candidate``: só nome, só a forma do conjunto, ou chamadas em comum abaixo da metade do menor conjunto. Abre candidato e não confirma.

Nome e forma entram na lista de evidências de qualquer correspondência em que valham, mas só sustentam (``basis``) um candidato: nunca mudam o
tipo de uma correspondência que o contrato já deu. Não há probabilidade, pontuação nem percentual: toda saída numérica é uma contagem inteira.
"""

from __future__ import annotations

import hashlib
from collections import Counter, defaultdict
from dataclasses import dataclass

from contracts.parity import LEGACY, MODERN
from knowledge.analysis import strength
from knowledge.parity import evidence
from knowledge.parity.evidence import Compared, Item
from knowledge.parity.signals import Capability, SideSignals
from knowledge.surface import ENDPOINT, LAYOUT, PAGE

RULES = 1

MATCHED = "matched"
CONFLICTING = "conflicting"
GROUPED = "grouped"
CANDIDATE = "candidate"
# A ordem em que as correspondências saem: o que o contrato sustenta antes do que só abre candidato.
KINDS = (MATCHED, CONFLICTING, GROUPED, CANDIDATE)
PAIRED = (MATCHED, GROUPED)

# Teto do que o espaço guarda: nome parecido cruza muitas capacidades, e o que passa do teto sai dos candidatos, que vêm por último.
MAX_CORRESPONDENCES = 5000
MAX_LISTED = 10


@dataclass(frozen=True)
class _Pair:
    legacy: Capability
    modern: Capability
    compared: Compared


def match(legacy: SideSignals, modern: SideSignals) -> dict:
    """O resultado do casamento, já na forma que o espaço guarda: ``correspondences``, ``unmatched`` por lado e ``summary`` (só contagens)."""
    pairs = _pairs(legacy, modern)
    rivals_legacy, rivals_modern = _rivals(pairs)
    shapes = (_shapes(legacy), _shapes(modern))
    found = [item for key, pair in pairs.items() if (item := _correspondence(pair, rivals_legacy[key], rivals_modern[key], shapes)) is not None]
    found.sort(key=lambda item: (KINDS.index(item["kind"]), _order(item["legacy"]), _order(item["modern"])))
    kept = found[:MAX_CORRESPONDENCES]
    return {
        "correspondences": kept,
        "unmatched": {LEGACY: _unmatched(legacy, kept, LEGACY), MODERN: _unmatched(modern, kept, MODERN)},
        "summary": {
            "rules": RULES,
            "sides": {LEGACY: _side(legacy, kept, LEGACY), MODERN: _side(modern, kept, MODERN)},
            "counts": _counts(kept),
            "cut": {"omitted": len(found) - len(kept), "ceiling": MAX_CORRESPONDENCES},
        },
    }


def _pairs(legacy: SideSignals, modern: SideSignals) -> dict[tuple[int, int], _Pair]:
    """Só os pares que têm o que comparar (uma rota, um caminho de chamada, uma forma ou uma palavra em comum): comparar tudo com tudo não acha mais nada."""
    wanted: set[tuple[int, int]] = set()
    for key in (_routes, _paths, _forms, _words):
        left, right = _index(legacy, key), _index(modern, key)
        wanted.update((at, other) for value in left.keys() & right.keys() for at in left[value] for other in right[value])
    return {
        (at, other): _Pair(legacy.capabilities[at], modern.capabilities[other], evidence.compare(legacy.capabilities[at], modern.capabilities[other], legacy.has_calls, modern.has_calls))
        for at, other in sorted(wanted) if legacy.capabilities[at].family == modern.capabilities[other].family
    }


def _index(side: SideSignals, key) -> dict[object, list[int]]:
    found: dict[object, list[int]] = defaultdict(list)
    for at, item in enumerate(side.capabilities):
        for value in key(item):
            found[value].append(at)
    return found


def _routes(item: Capability) -> list[object]:
    return [item.route] if item.routed else []


def _paths(item: Capability) -> list[object]:
    return sorted({(call.host, call.path) for call in item.calls})


def _forms(item: Capability) -> list[object]:
    return [item.shape] if len(item.calls) >= evidence.MIN_SHAPE else []


def _words(item: Capability) -> list[object]:
    return sorted(item.tokens)


def _shapes(side: SideSignals) -> Counter:
    return Counter(item.shape for item in side.capabilities if len(item.calls) >= evidence.MIN_SHAPE)


def _rivals(pairs: dict[tuple[int, int], _Pair]) -> tuple[dict[tuple[int, int], int], dict[tuple[int, int], int]]:
    """
    De cada par com chamadas em comum, quantas outras capacidades do mesmo lado cobrem as mesmas chamadas da contraparte. No legado, o rival de
    (L, M) é outro L' cujas chamadas em comum com M contêm as que L tem em comum com M; no moderno, o simétrico.
    """
    by_modern: dict[int, list[tuple[int, frozenset]]] = defaultdict(list)
    by_legacy: dict[int, list[tuple[int, frozenset]]] = defaultdict(list)
    for (at, other), pair in pairs.items():
        found = pair.compared.shared
        if found is not None and found.count:
            by_modern[other].append((at, found.covered_modern))
            by_legacy[at].append((other, found.covered_legacy))
    rivals_legacy: dict[tuple[int, int], int] = dict.fromkeys(pairs, 0)
    rivals_modern: dict[tuple[int, int], int] = dict.fromkeys(pairs, 0)
    for other, listed in by_modern.items():
        for at, covered in listed:
            rivals_legacy[(at, other)] = sum(1 for rival, theirs in listed if rival != at and theirs >= covered)
    for at, listed in by_legacy.items():
        for other, covered in listed:
            rivals_modern[(at, other)] = sum(1 for rival, theirs in listed if rival != other and theirs >= covered)
    return rivals_legacy, rivals_modern


def _correspondence(pair: _Pair, rivals_legacy: int, rivals_modern: int, shapes: tuple[Counter, Counter]) -> dict | None:
    found = pair.compared
    route_equal = found.route is not None and found.route.finding == evidence.ROUTE_EQUAL
    calls = evidence.calls_for(found)
    agreeing = calls is not None and calls.finding in evidence.AGREEING
    weak = [
        item for item in (
            evidence.shape(pair.legacy, pair.modern, shapes[0][pair.legacy.shape] == 1, shapes[1][pair.modern.shape] == 1),
            evidence.name(pair.legacy, pair.modern),
        ) if item is not None
    ]
    against = [*([found.route] if found.route is not None and not route_equal else []), *evidence.calls_against(found)]
    if route_equal:
        kind = CONFLICTING if found.relation == evidence.CALLS_DISJOINT else MATCHED
        basis = [found.route, *([calls] if agreeing else [])]
    elif agreeing:
        kind = GROUPED if rivals_legacy or rivals_modern else MATCHED
        basis = [calls]
    else:
        kind = CANDIDATE
        basis = [*([calls] if calls is not None else []), *weak]
        if not basis:
            return None
    favor = [*([found.route] if route_equal else []), *([calls] if calls is not None else []), *weak]
    confidence = None
    for item in (*basis, *against):
        confidence = strength.weakest(confidence, item.confidence)
    if kind in (GROUPED, CANDIDATE):
        confidence = strength.weakest(confidence, strength.AMBIGUOUS)
    return {
        "id": "cor-" + hashlib.sha256(f"{pair.legacy.id}\n{pair.modern.id}".encode()).hexdigest()[:12],
        "kind": kind,
        "confidence": confidence,
        "basis": [item.kind for item in basis],
        "legacy": reference(pair.legacy),
        "modern": reference(pair.modern),
        "evidence": {"for": [_item(item) for item in favor], "against": [_item(item) for item in against]},
        "rivals": {LEGACY: rivals_legacy, MODERN: rivals_modern},
        "notCompared": list(found.not_compared),
    }


def reference(item: Capability) -> dict:
    return {"id": item.id, "kind": item.kind, "method": item.method, "path": item.path, "route": item.route}


def _item(item: Item) -> dict:
    return {
        "kind": item.kind,
        "finding": item.finding,
        "confidence": item.confidence,
        "count": item.count,
        "verbUnknown": item.verb_unknown,
        "legacy": item.legacy,
        "modern": item.modern,
        "tokens": list(item.tokens[:MAX_LISTED]),
        "calls": [{"method": call.verb or None, "host": call.host or None, "path": call.path} for call in item.calls[:MAX_LISTED]],
        "omitted": max(0, len(item.calls) - MAX_LISTED) + max(0, len(item.tokens) - MAX_LISTED),
    }


def _order(ref: dict) -> tuple:
    return (ref["path"] or "", ref["kind"], ref["method"] or "", ref["id"])


def _unmatched(side: SideSignals, found: list[dict], role: str) -> list[dict]:
    """As capacidades sem correspondência ``matched`` nem ``grouped``, com quantos candidatos e quantos conflitos cada uma tem."""
    seen: dict[str, Counter] = defaultdict(Counter)
    for item in found:
        seen[item[role]["id"]][item["kind"]] += 1
    return [
        {"capability": reference(item), "candidates": seen[item.id][CANDIDATE], "conflicting": seen[item.id][CONFLICTING], "calls": len(item.calls)}
        for item in side.capabilities if not any(seen[item.id][kind] for kind in PAIRED)
    ]


def _side(side: SideSignals, found: list[dict], role: str) -> dict:
    kinds = Counter(item.kind for item in side.capabilities)
    paired = {item[role]["id"] for item in found if item["kind"] in PAIRED}
    return {
        "capabilities": len(side.capabilities),
        "pages": kinds[PAGE],
        "layouts": kinds[LAYOUT],
        "endpoints": kinds[ENDPOINT],
        "others": len(side.capabilities) - kinds[PAGE] - kinds[LAYOUT] - kinds[ENDPOINT],
        "routed": sum(1 for item in side.capabilities if item.routed),
        "withCalls": sum(1 for item in side.capabilities if item.calls),
        "paired": len(paired),
        "unmatched": len(side.capabilities) - len(paired),
        "calls": {"cut": side.calls_cut, "core": side.calls_core, "unresolved": side.calls_unresolved, "withoutVerb": side.calls_without_verb},
        "surveySpots": side.survey_spots,
        "populationCut": side.population_cut,
    }


def _counts(found: list[dict]) -> dict:
    kinds = Counter(item["kind"] for item in found)
    basis = Counter(kind for item in found for kind in item["basis"])
    return {
        "correspondences": len(found),
        "byKind": {kind: kinds[kind] for kind in KINDS},
        "byEvidence": {kind: basis[kind] for kind in evidence.EVIDENCES},
        # Rota igual sem chamada que compare: a correspondência saiu só pela rota.
        "routeOnly": sum(1 for item in found if item["kind"] == MATCHED and item["basis"] == [evidence.ROUTE]),
    }
