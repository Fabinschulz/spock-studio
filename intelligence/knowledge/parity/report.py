"""O que a resposta do espaço de comparação diz: o estado de cada lado, o do espaço, os pontos cegos e as limitações.

Função pura sobre o que ``sides`` leu e o que ``store`` registra: não lê banco nem disco. Um lado que não pôde ser lido, um espaço que não existe
e um espaço desatualizado saem sempre como limitação dita, e a lista de pontos cegos nunca sai vazia: esta resposta não traz correspondência
nenhuma (o casamento é de ``match_report``), e sem essa frase ela pareceria dizer que nada falta migrar. Nenhum campo é percentual ou nota de migração.
"""

from __future__ import annotations

from collections.abc import Sequence

from contracts.parity import LEGACY
from knowledge.analysis import blind_spots
from knowledge.parity import sides as side_states
from knowledge.parity.sides import Side
from knowledge.parity.store import Recorded

ABSENT = "absent"
READY = "ready"
STALE = "stale"
# O espaço existe, mas um dos lados não pôde ser lido agora: não dá para dizer se as revisões gravadas ainda valem.
UNVERIFIED = "unverified"

NONE = "none"
CREATED = "created"
REBUILT = "rebuilt"
DROPPED = "dropped"

NO_MATCHING = "no_matching"
REVISION_GRANULARITY = "revision_granularity"

SIDE_NOT_INDEXED = "SIDE_NOT_INDEXED"
SIDE_INDEX_SCHEMA = "SIDE_INDEX_SCHEMA"
SIDE_INDEX_UNAVAILABLE = "SIDE_INDEX_UNAVAILABLE"
SIDE_NO_REVISION = "SIDE_NO_REVISION"
SPACE_ABSENT = "SPACE_ABSENT"
SPACE_STALE = "SPACE_STALE"
SPACE_UNVERIFIED = "SPACE_UNVERIFIED"
SPACE_NOT_OPENED = "SPACE_NOT_OPENED"

_GENERAL = (
    (NO_MATCHING, "Esta resposta diz só o estado do espaço (o par e a revisão do grafo de cada lado): as correspondências entre legado e moderno saem pelo casamento, que é outra operação, então nada aqui diz o que já foi migrado nem o que falta."),
    (REVISION_GRANULARITY, "O espaço é invalidado pela revisão do grafo de cada índice, e ela só muda quando o grafo muda: uma edição que não altera nó nem relação do grafo não desatualiza o espaço."),
)
_NAMES = {LEGACY: "legado"}


def name_of(role: str) -> str:
    return _NAMES.get(role, "moderno")


def stale_sides(read: Sequence[Side], recorded: Recorded | None) -> tuple[str, ...]:
    """Os lados lidos cujo projeto ou cuja revisão do grafo já não é a que o espaço guardou."""
    if recorded is None:
        return ()
    return tuple(
        side.role for side in read
        if side.index == side_states.READ and (recorded.side(side.role).project_id != side.project_id or recorded.side(side.role).graph_revision != side.graph_revision)
    )


def state_of(read: Sequence[Side], recorded: Recorded | None) -> str:
    if recorded is None:
        return ABSENT
    if stale_sides(read, recorded):
        return STALE
    return READY if all(side.index == side_states.READ for side in read) else UNVERIFIED


def build(read: Sequence[Side], recorded: Recorded | None, change: str = NONE, refused: bool = False) -> dict:
    """``refused`` diz que pediram para abrir o espaço e um dos lados não deixou: a limitação nomeia o pedido que não foi atendido."""
    state = state_of(read, recorded)
    stale = stale_sides(read, recorded)
    checked = recorded is not None and all(side.index == side_states.READ for side in read)
    return {
        "sides": {side.role: _side(side) for side in read},
        "space": {
            "state": state,
            "change": change,
            "createdAt": recorded.created_at if recorded else None,
            "recorded": {side.role: recorded.side(side.role).graph_revision for side in read} if recorded else None,
            "stale": {"checked": checked, "sides": list(stale)},
        },
        "blindSpots": [_spot(kind, detail) for kind, detail in _GENERAL] + [spot for side in read for spot in _side_spots(side)],
        "limitations": [item for side in read for item in _side_limits(side)] + _space_limits(stale, state, change, refused),
    }


def _side(side: Side) -> dict:
    return {"projectId": side.project_id, "index": side.index, "graphRevision": side.graph_revision, "schemaVersion": side.schema_version, "files": side.files}


def _spot(kind: str, detail: str, where: str | None = None) -> dict:
    return {"kind": kind, "detail": detail, "where": where}


def _side_spots(side: Side) -> list[dict]:
    """O que o índice do lado já diz que o mapa dele não enxerga: vale para toda comparação feita sobre ele."""
    found = []
    if side.unmapped:
        names = ", ".join(f"{name}: {count}" for name, count in side.unmapped)
        found.append(_spot(blind_spots.UNMAPPED_LANGUAGES, f"O projeto {name_of(side.role)} tem arquivos em linguagem que nenhum extrator lê ({names}): o que eles fazem não entra na comparação.", side.role))
    if side.dropped_files:
        found.append(_spot(blind_spots.EDGES_CUT, f"No projeto {name_of(side.role)}, {side.dropped_files} arquivo(s) tiveram {side.dropped_edges} relação(ões) cortadas pelo teto do extrator: o mapa deles está incompleto.", side.role))
    return found


def _limit(code: str, message: str, side: str | None = None) -> dict:
    return {"code": code, "message": message, "side": side}


def _side_limits(side: Side) -> list[dict]:
    name = name_of(side.role)
    if side.index == side_states.MISSING:
        return [_limit(SIDE_NOT_INDEXED, f"O projeto {name} ainda não tem índice: nada dele foi lido. Atualize o conhecimento do projeto.", side.role)]
    if side.index == side_states.SCHEMA_MISMATCH:
        return [_limit(SIDE_INDEX_SCHEMA, f"O índice do projeto {name} é da versão {side.schema_version} do esquema, diferente da que este motor lê: ele não foi lido nem alterado. Atualizar o conhecimento do projeto o refaz.", side.role)]
    if side.index == side_states.UNAVAILABLE:
        return [_limit(SIDE_INDEX_UNAVAILABLE, f"O índice do projeto {name} não pôde ser aberto para leitura.", side.role)]
    if side.index == side_states.READ and side.graph_revision is None:
        return [_limit(SIDE_NO_REVISION, f"O índice do projeto {name} ainda não registrou nenhuma revisão do grafo: não há o que ancorar a comparação.", side.role)]
    return []


def _space_limits(stale: Sequence[str], state: str, change: str, refused: bool) -> list[dict]:
    found = []
    if refused:
        found.append(_limit(SPACE_NOT_OPENED, "O espaço de comparação não foi aberto: os dois lados precisam de um índice lido e com revisão do grafo."))
    if state == ABSENT and change != DROPPED:
        found.append(_limit(SPACE_ABSENT, "O espaço de comparação deste par ainda não existe: nada foi comparado."))
    if state == STALE:
        names = " e no ".join(name_of(role) for role in stale)
        found.append(_limit(SPACE_STALE, f"O espaço de comparação está desatualizado: a revisão do grafo mudou no projeto {names} desde que ele foi aberto. O que ele guarda não vale mais até ser refeito."))
    if state == UNVERIFIED:
        found.append(_limit(SPACE_UNVERIFIED, "O espaço de comparação existe, mas um dos lados não pôde ser lido agora: não dá para dizer se ele ainda vale."))
    return found
