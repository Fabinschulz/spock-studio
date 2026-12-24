"""Os pedidos sobre um par de projetos: o do espaço de comparação (``ai.parity.start.v1``), o do casamento (``ai.parity.match.start.v1``) e o dos
estados de paridade (``ai.parity.state.start.v1``).

Só forma e limite: o pedido diz qual par (o projeto legado e o moderno, pelos ids que o motor autorizou), o que fazer e a raiz onde o motor guarda
os índices. Nada aqui lê índice nem sabe onde o espaço fica. Quem decide que os dois projetos podem ser lidos é o motor. O pedido dos estados traz
ainda as declarações da pessoa em vigor, que o motor guarda, e os fatos que ainda não têm leitor (comportamento observado, dependência ausente no
destino e regra sem correspondente): um fato que o pedido não traz é um fato que não foi lido, e a resposta diz isso.
"""

from __future__ import annotations

import re
from dataclasses import dataclass

from contracts.messages import PROJECT_ID, ContractError, _match, _object
from knowledge.analysis import strength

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

STATE_START_SCHEMA = "ai.parity.state.start.v1"
STATE_ACK_SCHEMA = "ai.parity.state.ack.v1"
STATE_ACTIONS = (READ,)

# ``confirm`` e ``refuse`` são sobre um par de capacidades; ``replaced`` e ``not_applicable``, sobre uma capacidade do legado.
CONFIRM = "confirm"
REFUSE = "refuse"
REPLACED = "replaced"
NOT_APPLICABLE = "not_applicable"
PAIR_VERDICTS = (CONFIRM, REFUSE)
CAPABILITY_VERDICTS = (REPLACED, NOT_APPLICABLE)
VERDICTS = (*PAIR_VERDICTS, *CAPABILITY_VERDICTS)
DECLARATION_ID = re.compile(r"^pdc-[0-9a-f]{12}$")
DEPENDENCY_KINDS = ("package", "service", "table", "queue")
CLASSES = (strength.RESOLVED, strength.APPROVED, strength.EXTRACTED, strength.DECLARED, strength.INFERRED, strength.AMBIGUOUS, strength.BROKEN)
MAX_DECLARATIONS = 2000
MAX_FACTS = 2000
MAX_CAPABILITY_ID = 700

_FIELDS = {"schema", "parityId", "pairId", "action", "knowledgeRoot", "sides"}
_MATCH_FIELDS = _FIELDS | {"limit"}
_FACTS = ("observations", "dependencies", "rules")
_STATE_FIELDS = _MATCH_FIELDS | {"declarations", *_FACTS}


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


@dataclass(frozen=True)
class Declaration:
    """Uma declaração da pessoa em vigor. ``modern`` é nulo quando ela é sobre a capacidade do legado, e não sobre um par."""

    id: str
    verdict: str
    legacy: str
    modern: str | None


@dataclass(frozen=True)
class Observation:
    """Os cenários de caixa-preta observados num par: ``passed`` conta os verdes no legado e no moderno, ``failed`` os verdes num lado e vermelhos no outro."""

    legacy: str
    modern: str
    passed: int
    failed: int


@dataclass(frozen=True)
class Dependency:
    """Uma dependência que a capacidade do legado usa e que o destino não tem."""

    capability: str
    kind: str
    name: str
    confidence: str


@dataclass(frozen=True)
class Rule:
    """Uma regra de negócio aprovada da capacidade do legado que não tem correspondente no destino."""

    capability: str
    rule: str


@dataclass(frozen=True)
class Facts:
    """Os três insumos sem leitor. ``None`` quer dizer que o fato não foi lido; uma lista vazia, que foi lido e não há nenhum."""

    observations: tuple[Observation, ...] | None = None
    dependencies: tuple[Dependency, ...] | None = None
    rules: tuple[Rule, ...] | None = None


@dataclass(frozen=True)
class StateRequest:
    pair: ParityRequest
    limit: int
    declarations: tuple[Declaration, ...]
    facts: Facts


def parse_parity(payload: object) -> ParityRequest:
    return _parse(payload, START_SCHEMA, _FIELDS, ACTIONS)


def parse_match(payload: object) -> MatchRequest:
    pair = _parse(payload, MATCH_START_SCHEMA, _MATCH_FIELDS, MATCH_ACTIONS)
    return MatchRequest(pair, _limit(payload))


def parse_state(payload: object) -> StateRequest:
    pair = _parse(payload, STATE_START_SCHEMA, _STATE_FIELDS, STATE_ACTIONS)
    declarations = tuple(_declaration(item) for item in _items(payload, "declarations", MAX_DECLARATIONS))
    if len({item.id for item in declarations}) != len(declarations) or len({(item.legacy, item.modern) for item in declarations}) != len(declarations):
        raise ContractError("declarations")
    observations, dependencies, rules = (
        tuple(read(item, name) for item in _items(payload, name, MAX_FACTS)) if name in payload else None
        for name, read in zip(_FACTS, (_observation, _dependency, _rule), strict=True)
    )
    if observations is not None and len({(item.legacy, item.modern) for item in observations}) != len(observations):
        raise ContractError("observations")
    return StateRequest(pair, _limit(payload), declarations, Facts(observations, dependencies, rules))


def _limit(payload: dict) -> int:
    limit = payload.get("limit", MATCH_DEFAULT_LIMIT)
    if isinstance(limit, bool) or not isinstance(limit, int) or not 1 <= limit <= MATCH_MAX_LIMIT:
        raise ContractError("limit")
    return limit


def _items(payload: dict, name: str, ceiling: int) -> list[dict]:
    found = payload.get(name)
    if not isinstance(found, list) or len(found) > ceiling or not all(isinstance(item, dict) for item in found):
        raise ContractError(name)
    return found


def _exact(item: dict, fields: set[str], name: str) -> None:
    if set(item) != fields:
        raise ContractError(name)


def _capability(value: object, name: str) -> str:
    if not isinstance(value, str) or not 0 < len(value) <= MAX_CAPABILITY_ID or "\0" in value:
        raise ContractError(name)
    return value


def _count(value: object, name: str) -> int:
    if isinstance(value, bool) or not isinstance(value, int) or value < 0:
        raise ContractError(name)
    return value


def _declaration(item: dict) -> Declaration:
    _exact(item, {"id", "verdict", "legacy", "modern"}, "declarations")
    verdict = item["verdict"]
    if verdict not in VERDICTS or not isinstance(item["id"], str) or not DECLARATION_ID.match(item["id"]):
        raise ContractError("declarations")
    # O veredicto diz o assunto: um par pede as duas capacidades, e uma capacidade do legado não aceita a do moderno.
    if (item["modern"] is None) != (verdict in CAPABILITY_VERDICTS):
        raise ContractError("declarations")
    modern = None if item["modern"] is None else _capability(item["modern"], "declarations")
    return Declaration(item["id"], verdict, _capability(item["legacy"], "declarations"), modern)


def _observation(item: dict, name: str) -> Observation:
    _exact(item, {"legacy", "modern", "passed", "failed"}, name)
    passed, failed = _count(item["passed"], name), _count(item["failed"], name)
    if passed + failed == 0:
        raise ContractError(name)
    return Observation(_capability(item["legacy"], name), _capability(item["modern"], name), passed, failed)


def _dependency(item: dict, name: str) -> Dependency:
    _exact(item, {"capability", "kind", "name", "confidence"}, name)
    if item["kind"] not in DEPENDENCY_KINDS or item["confidence"] not in CLASSES or not isinstance(item["name"], str) or not 0 < len(item["name"]) <= 200:
        raise ContractError(name)
    return Dependency(_capability(item["capability"], name), item["kind"], item["name"], item["confidence"])


def _rule(item: dict, name: str) -> Rule:
    _exact(item, {"capability", "rule"}, name)
    if not isinstance(item["rule"], str) or not 0 < len(item["rule"]) <= 80:
        raise ContractError(name)
    return Rule(_capability(item["capability"], name), item["rule"])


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
