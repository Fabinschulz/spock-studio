"""O pedido do espaço de comparação de um par de projetos (``ai.parity.start.v1``) e os nomes que o pedido e o ack dividem.

Só forma e limite: o pedido diz qual par (o projeto legado e o moderno, pelos ids que o motor autorizou), o que fazer com o espaço dele e a raiz
onde o motor guarda os índices. Nada aqui lê índice nem sabe onde o espaço fica. Quem decide que os dois projetos podem ser lidos é o motor.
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

_FIELDS = {"schema", "parityId", "pairId", "action", "knowledgeRoot", "sides"}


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


def parse_parity(payload: object) -> ParityRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != START_SCHEMA:
        raise ContractError("schema")
    if set(body) - _FIELDS:
        raise ContractError("mensagem")
    action = body.get("action")
    if action not in ACTIONS:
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
