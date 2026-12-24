"""O que um lado do par oferece ao casamento: de cada capacidade candidata, a rota, o conjunto de chamadas externas e as palavras do nome.

Função pura sobre o levantamento de ``knowledge.analysis.capabilities`` (o mesmo que ``spock_capabilities`` usa): não abre índice. O conjunto de
chamadas de uma capacidade é o **recorte** medido na entrega 5.7: as chamadas com caminho resolvido escritas nos arquivos do fecho que estão fora
do núcleo comum do lado. Chamada do núcleo comum chega a quase toda tela e não distingue nenhuma; chamada sem caminho não tem o que comparar. As
duas ficam fora da conta e contadas, para a resposta dizer.
"""

from __future__ import annotations

from collections import Counter
from collections.abc import Iterable
from dataclasses import dataclass, replace
from pathlib import PurePosixPath

from knowledge.analysis import capabilities, strength
from knowledge.parity import identity
from knowledge.parity.identity import Call
from knowledge.surface import ENDPOINT, LAYOUT, PAGE

# Telas e layouts comparam as chamadas entre si; os outros tipos só com o mesmo tipo.
UI = (PAGE, LAYOUT)


@dataclass(frozen=True)
class Capability:
    id: str
    kind: str
    method: str | None
    path: str | None
    route: str | None
    confidence: str
    calls: frozenset[Call]
    calls_confidence: str | None
    tokens: frozenset[str]

    @property
    def shape(self) -> tuple[tuple[str, int, int], ...]:
        return tuple(sorted(call.shape for call in self.calls))

    @property
    def family(self) -> str:
        return "ui" if self.kind in UI else self.kind

    @property
    def routed(self) -> bool:
        """Só tela e endpoint têm rota própria: o caminho de um layout é o do grupo de telas que ele envolve."""
        return self.route is not None and self.kind in (PAGE, ENDPOINT)


@dataclass(frozen=True)
class SideSignals:
    role: str
    capabilities: tuple[Capability, ...]
    # Chamadas diferentes dentro do recorte, no núcleo comum e sem caminho resolvido, em todo o lado.
    calls_cut: int
    calls_core: int
    calls_unresolved: int
    calls_without_verb: int
    survey_spots: int
    population_cut: bool

    @property
    def has_calls(self) -> bool:
        return self.calls_cut > 0


def read(role: str, survey: dict) -> SideSignals:
    population = len(survey["items"])
    by_file: dict[int, list[dict]] = {}
    for at, found in survey["boundaries"]:
        by_file.setdefault(at, []).append(found)
    outside = {at for at in by_file if capabilities.band_of(survey["owners"][at], population) != capabilities.CORE}
    listed = [_capability(survey, item, by_file, outside) for item in survey["items"]]
    common = _common(listed)
    cut = {found for item in listed for found in item.calls}
    core = {_call(found) for at, calls in by_file.items() if at not in outside for found in calls if found["resolved"]}
    return SideSignals(
        role,
        tuple(_named(item, common) for item in sorted(listed, key=lambda item: (item.kind, item.path or "", item.method or "", item.id))),
        calls_cut=len(cut),
        calls_core=len(core - cut),
        calls_unresolved=sum(1 for calls in by_file.values() for found in calls if not found["resolved"]),
        calls_without_verb=sum(1 for found in cut if not found.verb),
        survey_spots=len(survey["blindSpots"]),
        population_cut=any(spot["kind"] == capabilities.POPULATION_CUT for spot in survey["blindSpots"]),
    )


def _capability(survey: dict, item: dict, by_file: dict[int, list[dict]], outside: set[int]) -> Capability:
    entry = item["entryPoint"]
    members = survey["closures"][item["closure"]]["members"]
    found = [call for at in members if at in outside for call in by_file[at] if call["resolved"]]
    confidence = None
    for call in found:
        confidence = strength.weakest(confidence, call["confidence"])
    origin = survey["files"][members[0]]
    return Capability(
        id="capability:" + entry["id"],
        kind=entry["kind"],
        method=entry["method"],
        path=entry["path"],
        route=identity.route(entry["path"]) if entry["resolved"] and entry["path"] else None,
        confidence=entry["confidence"],
        calls=frozenset(_call(call) for call in found),
        calls_confidence=confidence,
        tokens=identity.tokens(entry["path"], entry["component"], PurePosixPath(origin).stem),
    )


def _call(found: dict) -> Call:
    return identity.call(found["method"], found["host"], found["path"])


def _common(listed: Iterable[Capability]) -> frozenset[str]:
    """As palavras que metade ou mais das capacidades do lado carregam (o prefixo de rota de todas, o nome do produto): não distinguem nenhuma."""
    listed = list(listed)
    seen = Counter(token for item in listed for token in item.tokens)
    return frozenset(token for token, count in seen.items() if count >= 2 and 2 * count >= len(listed))


def _named(item: Capability, common: frozenset[str]) -> Capability:
    return item if item.tokens.isdisjoint(common) else replace(item, tokens=item.tokens - common)
