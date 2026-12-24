"""O que a resposta do casamento diz: o estado dos lados e do espaço, o estado do casamento, as correspondências, quem ficou sem par e o que não foi visto.

Função pura sobre o que ``sides`` leu, o que ``store`` registra e o que ``match_store`` guarda: não lê banco nem disco. As correspondências só
saem quando o casamento guardado vale para as revisões lidas agora; desatualizado, ausente ou sem conferência, a lista sai vazia e a limitação
diz por quê. Os pontos cegos nunca saem vazios: dados tocados não têm leitor, uma correspondência não é equivalência, e onde o conjunto de
chamadas não distingue as telas de um lado a resposta diz isso em vez de compensar com nome. Todo número é uma contagem inteira.
"""

from __future__ import annotations

from collections.abc import Sequence

from contracts.parity import ROLES
from knowledge.parity import matcher, report
from knowledge.parity.match_store import Stored
from knowledge.parity.sides import Side
from knowledge.parity.store import Recorded

ABSENT = "absent"
READY = "ready"
STALE = "stale"
UNVERIFIED = "unverified"

NONE = "none"
COMPUTED = "computed"
RECOMPUTED = "recomputed"

DATA_NOT_READ = "data_not_read"
NOT_EQUIVALENCE = "not_equivalence"
CALLS_OUTSIDE_CORE = "calls_outside_core"
SHAPE_NOT_FINGERPRINT = "shape_not_fingerprint"
CALLS_NOT_DISTINGUISHING = "calls_not_distinguishing"
CALLS_UNRESOLVED = "calls_unresolved"
CALLS_WITHOUT_VERB = "calls_without_verb"
ROUTE_ONLY = "route_only"
GROUPS_NOT_SEPARATED = "groups_not_separated"
LAYOUTS_WITHOUT_ROUTE = "layouts_without_route"
SURVEY_BLIND_SPOTS = "survey_blind_spots"

MATCH_ABSENT = "MATCH_ABSENT"
MATCH_STALE = "MATCH_STALE"
MATCH_UNVERIFIED = "MATCH_UNVERIFIED"
MATCH_NOT_RUN = "MATCH_NOT_RUN"
MATCH_INDEX_CHANGED = "MATCH_INDEX_CHANGED"
MATCH_TRUNCATED = "MATCH_TRUNCATED"
MATCH_CEILING = "MATCH_CEILING"
MATCH_POPULATION_CUT = "MATCH_POPULATION_CUT"

_ALWAYS = (
    (DATA_NOT_READ, "Dados tocados (tabela, coleção, armazenamento local) não têm leitor: nenhuma correspondência usa essa evidência."),
    (NOT_EQUIVALENCE, "Uma correspondência diz que o contrato coincide (a rota, as chamadas externas), não que as duas telas fazem a mesma coisa: nenhuma sai como equivalente, e o comportamento não foi comparado."),
    (CALLS_OUTSIDE_CORE, "O conjunto de chamadas de uma capacidade conta só as chamadas com caminho resolvido escritas fora do núcleo comum do lado: a chamada que quase toda tela alcança não distingue nenhuma e fica fora da conta."),
    (SHAPE_NOT_FINGERPRINT, "A forma do conjunto de chamadas (verbo, número de segmentos e de parâmetros) é o que este índice dá de estrutura: não é a impressão digital do fecho, que pede tipos de operação e desvios, e só abre candidato."),
)


def state_of(space: str, stored: Stored | None) -> str:
    if space == report.ABSENT or stored is None:
        return ABSENT
    if space == report.STALE or stored.summary["rules"] != matcher.RULES:
        return STALE
    return READY if space == report.READY else UNVERIFIED


def build(
    read: Sequence[Side], recorded: Recorded | None, stored: Stored | None, limit: int,
    space_change: str = report.NONE, change: str = NONE, refused: bool = False, index_changed: bool = False,
) -> dict:
    """``refused`` diz que pediram o casamento e um dos lados não deixou abrir o espaço; ``index_changed``, que um índice mudou no meio do cálculo e nada foi guardado."""
    base = report.build(read, recorded, space_change, refused)
    state = state_of(base["space"]["state"], stored)
    shown = stored if state == READY else None
    listed = list(shown.correspondences[:limit]) if shown else []
    unmatched = {role: list(shown.unmatched[role][:limit]) if shown else [] for role in ROLES}
    cut = {
        "limit": limit,
        "correspondences": len(shown.correspondences) - len(listed) if shown else 0,
        "unmatched": {role: len(shown.unmatched[role]) - len(unmatched[role]) if shown else 0 for role in ROLES},
        "ceiling": shown.summary["cut"]["ceiling"] if shown else matcher.MAX_CORRESPONDENCES,
        "beyondCeiling": shown.summary["cut"]["omitted"] if shown else 0,
    }
    # A frase "nenhuma correspondência é calculada" é da resposta do espaço: aqui o casamento é o assunto e tem os pontos cegos dele.
    kept = [spot for spot in base["blindSpots"] if spot["kind"] != report.NO_MATCHING]
    return {
        "sides": base["sides"],
        "space": base["space"],
        "matching": {"state": state, "change": change, "computedAt": stored.computed_at if stored else None, "rules": matcher.RULES},
        "capabilities": shown.summary["sides"] if shown else None,
        "counts": shown.summary["counts"] if shown else None,
        "correspondences": listed,
        "unmatched": unmatched,
        "cut": cut,
        "blindSpots": [*(_spot(kind, detail) for kind, detail in _ALWAYS), *(_observed(shown.summary) if shown else []), *kept],
        "limitations": [*base["limitations"], *_limits(state, refused, index_changed, cut, shown)],
    }


def _spot(kind: str, detail: str, where: str | None = None) -> dict:
    return {"kind": kind, "detail": detail, "where": where}


def _observed(summary: dict) -> list[dict]:
    found: list[dict] = []
    for role in ROLES:
        side = summary["sides"][role]
        name = report.name_of(role)
        calls = side["calls"]
        if side["capabilities"] and not calls["cut"]:
            found.append(_spot(CALLS_NOT_DISTINGUISHING, (
                f"No projeto {name} nenhuma capacidade tem chamada externa fora do núcleo comum ({calls['core']} chamada(s) no núcleo, {calls['unresolved']} sem caminho): "
                "o conjunto de chamadas não distingue uma tela da outra neste lado, não entrou em nenhuma correspondência, e o casamento saiu só pela rota. Nome parecido só abriu candidato."
            ), role))
        if calls["unresolved"]:
            found.append(_spot(CALLS_UNRESOLVED, f"No projeto {name}, {calls['unresolved']} chamada(s) externa(s) não têm caminho resolvido e ficaram fora da conta: a tela que só chama assim não tem chamada que compare.", role))
        if calls["withoutVerb"]:
            found.append(_spot(CALLS_WITHOUT_VERB, f"No projeto {name}, {calls['withoutVerb']} chamada(s) do recorte são de método sem nome de verbo: foram comparadas só pelo caminho, e o verbo não foi conferido.", role))
        if side["layouts"]:
            found.append(_spot(LAYOUTS_WITHOUT_ROUTE, f"No projeto {name}, {side['layouts']} layout(s) não têm rota própria: só entram em correspondência pelas chamadas.", role))
        if side["surveySpots"]:
            found.append(_spot(SURVEY_BLIND_SPOTS, f"As capacidades do projeto {name} vêm do levantamento do índice, que declara {side['surveySpots']} ponto(s) cego(s) próprios (fecho por arquivo, leitores de rota e de chamada): valem para tudo o que foi comparado.", role))
    counts = summary["counts"]
    if counts["routeOnly"]:
        found.append(_spot(ROUTE_ONLY, f"{counts['routeOnly']} correspondência(s) saíram só pela rota, sem chamada que compare: rota igual não prova a mesma função."))
    if counts["byKind"][matcher.GROUPED]:
        found.append(_spot(GROUPS_NOT_SEPARATED, f"{counts['byKind'][matcher.GROUPED]} correspondência(s) apontam um grupo e não um par: as chamadas concordam, mas outra capacidade cobre as mesmas, e o contrato não diz qual delas é."))
    return found


def _limit(code: str, message: str, side: str | None = None) -> dict:
    return {"code": code, "message": message, "side": side}


def _limits(state: str, refused: bool, index_changed: bool, cut: dict, shown: Stored | None) -> list[dict]:
    found: list[dict] = []
    if refused:
        found.append(_limit(MATCH_NOT_RUN, "O casamento não foi calculado: os dois lados precisam de um índice lido e com revisão do grafo."))
    if index_changed:
        found.append(_limit(MATCH_INDEX_CHANGED, "O índice de um dos lados mudou ou deixou de abrir enquanto o casamento era calculado: nada foi guardado. Peça de novo."))
    if state == ABSENT:
        found.append(_limit(MATCH_ABSENT, "O casamento deste par ainda não foi calculado: nenhuma correspondência foi lida, e isso não quer dizer que nada foi migrado."))
    if state == STALE:
        found.append(_limit(MATCH_STALE, "O casamento guardado é de outra revisão do grafo ou de outra versão das regras: não vale mais e não foi listado. Calcular de novo o refaz."))
    if state == UNVERIFIED:
        found.append(_limit(MATCH_UNVERIFIED, "Um dos lados não pôde ser lido agora: não dá para dizer se o casamento guardado ainda vale, e ele não foi listado."))
    if shown is None:
        return found
    for role in ROLES:
        if shown.summary["sides"][role]["populationCut"]:
            found.append(_limit(MATCH_POPULATION_CUT, f"O projeto {report.name_of(role)} declara mais pontos de entrada do que o teto do levantamento: os que ficaram além dele não entraram no casamento.", role))
    if cut["beyondCeiling"]:
        found.append(_limit(MATCH_CEILING, f"O casamento achou mais candidatos do que o espaço guarda (teto de {cut['ceiling']}): {cut['beyondCeiling']} ficaram de fora, todos candidatos."))
    if cut["correspondences"] or any(cut["unmatched"].values()):
        found.append(_limit(MATCH_TRUNCATED, f"A resposta lista até {cut['limit']} itens por lista: {cut['correspondences']} correspondência(s) e {sum(cut['unmatched'].values())} capacidade(s) sem par ficaram de fora desta resposta."))
    return found
