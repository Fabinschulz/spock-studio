"""Os pedidos sobre um par de projetos: o do espaço de comparação (``ai.parity.start.v1``) e o do casamento (``ai.parity.match.start.v1``).

Só forma e limite: o pedido diz qual par (o projeto legado e o moderno, pelos ids que o motor autorizou), o que fazer e a raiz onde o motor guarda
os índices. Nada aqui lê índice nem sabe onde o espaço fica. Quem decide que os dois projetos podem ser lidos é o motor.
"""

from __future__ import annotations

import re
from dataclasses import dataclass

from contracts.messages import PROJECT_ID, ContractError, _match, _object

PARITY_ID = re.compile(r"^pty-[0-9a-f]{12}$")
PAIR_ID = re.compile(r"^pair-[0-9a-f]{12}$")
START_SCHEMA = "ai.parity.start.v1"
ACK_SCHEMA = "ai.parity.ack.v1"

# ``status`` só lê; ``open`` cria o espaço ou refaz o que ficou desatualizado; ``drop`` apaga o espaço e não abre índice nenhum.
STATUS = "status"
OPEN = "open"
DROP = "drop"
ACTIONS = (STATUS, OPEN, DROP)

LEGACY = "legacy"
MODERN = "modern"
ROLES = (LEGACY, MODERN)

MATCH_START_SCHEMA = "ai.parity.match.start.v1"
MATCH_ACK_SCHEMA = "ai.parity.match.ack.v1"

# ``read`` só lê o casamento guardado; ``run`` abre (ou refaz) o espaço, calcula o casamento e o guarda.
READ = "read"
RUN = "run"
MATCH_ACTIONS = (READ, RUN)
MATCH_DEFAULT_LIMIT = 200
MATCH_MAX_LIMIT = 500

_FIELDS = {"schema", "parityId", "pairId", "action", "knowledgeRoot", "sides"}
_MATCH_FIELDS = _FIELDS | {"limit"}


@dataclass(frozen=True)
class ParityRequest:
    parity_id: str
    pair_id: str
    action: str
    knowledge_root: str
    legacy_project_id: str
    modern_project_id: str

    def project_of(self, role: str) -> str:
        return self.legacy_project_id if role == LEGACY else self.modern_project_id


@dataclass(frozen=True)
class MatchRequest:
    pair: ParityRequest
    limit: int


def parse_parity(payload: object) -> ParityRequest:
    return _parse(payload, START_SCHEMA, _FIELDS, ACTIONS)


def parse_match(payload: object) -> MatchRequest:
    pair = _parse(payload, MATCH_START_SCHEMA, _MATCH_FIELDS, MATCH_ACTIONS)
    limit = payload.get("limit", MATCH_DEFAULT_LIMIT)
    if isinstance(limit, bool) or not isinstance(limit, int) or not 1 <= limit <= MATCH_MAX_LIMIT:
        raise ContractError("limit")
    return MatchRequest(pair, limit)


def _parse(payload: object, schema: str, fields: set[str], actions: tuple[str, ...]) -> ParityRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != schema:
        raise ContractError("schema")
    if set(body) - fields:
        raise ContractError("mensagem")
    action = body.get("action")
    if action not in actions:
        raise ContractError("action")
    sides = _object(body.get("sides"), "sides")
    if set(sides) != set(ROLES):
        raise ContractError("sides")
    legacy, modern = (_side(sides[role], role) for role in ROLES)
    # Um projeto comparado com ele mesmo não é um par: as duas revisões seriam a mesma e toda correspondência seria trivial.
    if legacy == modern:
        raise ContractError("sides")
    return ParityRequest(
        parity_id=_match(body, "parityId", PARITY_ID),
        pair_id=_match(body, "pairId", PAIR_ID),
        action=action,
        knowledge_root=_root(body.get("knowledgeRoot")),
        legacy_project_id=legacy,
        modern_project_id=modern,
    )


def _side(value: object, role: str) -> str:
    side = _object(value, f"sides.{role}")
    if set(side) != {"projectId"}:
        raise ContractError(f"sides.{role}")
    return _match(side, "projectId", PROJECT_ID)


def _root(value: object) -> str:
    if not isinstance(value, str) or not 0 < len(value) <= 500 or "\0" in value:
        raise ContractError("knowledgeRoot")
    return value
