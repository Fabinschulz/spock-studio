"""O pedido do fluxo de impacto de mudança grande (``ai.impact.start.v1``) e os limites que o fluxo e o ack dividem.

Só forma e limite: o pedido diz **o que mudou** (arquivos e módulos do projeto, mais um texto curto) e o motor decide se o modelo é permitido. Nada
aqui lê o índice nem sabe de travessia. Um caminho absoluto, com unidade, com ``..`` ou documento virtual do motor (``@...``) nunca é arquivo do projeto.
"""

from __future__ import annotations

import re
from dataclasses import dataclass, field

from contracts.messages import ContractError, _broker, _match, _object

IMPACT_ID = re.compile(r"^imp-[0-9a-f]{12}$")
_EXECUTION_ID = re.compile(r"^ex-[0-9a-f]{12}$")
_PROJECT_ID = re.compile(r"^p-[0-9a-f]{12}$")
_DRIVE = re.compile(r"^[A-Za-z]:")
START_SCHEMA = "ai.impact.start.v1"
ACK_SCHEMA = "ai.impact.ack.v1"

# O maior teto de tokens que o motor deixa escolher (o mesmo da investigação); o schema e o teste conferem.
MAX_TOKENS = 120000
MAX_FILES = 200
MAX_MODULES = 20
MAX_PATH = 500
MAX_MODULE = 200
MAX_TEXT = 500
# As sementes da travessia: os arquivos pedidos mais os dos módulos pedidos. Acima disto o resto sai contado e dito, nunca em silêncio.
MAX_SEEDS = 400


@dataclass(frozen=True)
class Change:
    """``files`` são arquivos do projeto e ``modules`` são ids de módulo do índice; ``text`` é o que a pessoa disse da mudança, só para o modelo ler."""

    files: tuple[str, ...]
    modules: tuple[str, ...]
    text: str = ""


@dataclass(frozen=True)
class ImpactRequest:
    impact_id: str
    execution_id: str
    project_id: str
    knowledge_root: str
    change: Change
    max_milliseconds: int
    max_tokens: int
    model_allowed: bool = False
    broker_url: str = field(default="", repr=False)
    broker_token: str = field(default="", repr=False)


def parse_impact(payload: object) -> ImpactRequest:
    body = _object(payload, "mensagem")
    if body.get("schema") != START_SCHEMA:
        raise ContractError("schema")
    policy = _object(body.get("policy"), "policy")
    limits = _object(body.get("limits"), "limits")
    if any(not _count(limits.get(name)) for name in ("maxMilliseconds", "maxTokens")) or limits["maxTokens"] > MAX_TOKENS:
        raise ContractError("limits")
    if not isinstance(policy.get("modelAllowed"), bool):
        raise ContractError("policy")
    broker_url, broker_token = _broker(body.get("broker"), policy["modelAllowed"])
    return ImpactRequest(
        impact_id=_match(body, "impactId", IMPACT_ID),
        execution_id=_match(body, "executionId", _EXECUTION_ID),
        project_id=_match(body, "projectId", _PROJECT_ID),
        knowledge_root=_root(body.get("knowledgeRoot")),
        change=_change(body.get("change")),
        max_milliseconds=limits["maxMilliseconds"],
        max_tokens=limits["maxTokens"],
        model_allowed=policy["modelAllowed"],
        broker_url=broker_url,
        broker_token=broker_token,
    )


def project_path(value: object) -> bool:
    """Um arquivo relativo à raiz do projeto, com barras normais: a mesma regra de ``relativePath`` nos schemas."""
    return (
        isinstance(value, str) and 0 < len(value) <= MAX_PATH and value[0] not in "/@" and "\\" not in value and not _DRIVE.match(value)
        and not {".", ".."} & set(value.split("/")) and not any(ord(char) < 32 for char in value)
    )


def _count(value: object) -> bool:
    return isinstance(value, int) and not isinstance(value, bool) and value >= 0


def _root(value: object) -> str:
    if not isinstance(value, str) or not 0 < len(value) <= 500 or "\0" in value:
        raise ContractError("knowledgeRoot")
    return value


def _change(value: object) -> Change:
    body = _object(value, "change")
    if set(body) - {"files", "modules", "text"}:
        raise ContractError("change")
    files, modules, text = body.get("files", []), body.get("modules", []), body.get("text", "")
    if not isinstance(files, list) or len(files) > MAX_FILES or not all(project_path(item) for item in files):
        raise ContractError("change.files")
    if not isinstance(modules, list) or len(modules) > MAX_MODULES or not all(isinstance(item, str) and 0 < len(item) <= MAX_MODULE and "\0" not in item for item in modules):
        raise ContractError("change.modules")
    if not isinstance(text, str) or len(text) > MAX_TEXT:
        raise ContractError("change.text")
    if not files and not modules:
        raise ContractError("change")
    return Change(tuple(dict.fromkeys(files)), tuple(dict.fromkeys(modules)), text.strip())
