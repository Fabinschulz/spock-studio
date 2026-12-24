"""O estado de paridade de cada capacidade do legado: das correspondências do casamento, das declarações da pessoa e dos fatos lidos, um estado com a evidência que o sustenta.

Função pura: não lê índice, espaço nem relógio, e a mesma entrada dá sempre a mesma saída. A tabela de decisão foi fixada antes de existir este
código e antes de qualquer rodada num par de verdade (documento 9, entrega 5.8); cada linha dela é um ramo de ``_decide``, na mesma ordem. Os
estados são os nove do documento 5, seção 6. A validação é um eixo à parte (``validated`` ou ``not_validated``), só nos três estados que afirmam
que a responsabilidade está no destino: sem cenário observado verde nenhum estado sai validado.

"Sustenta" um estado que afirma presença só a correspondência ``matched`` que a pessoa não recusou e o par que a pessoa confirmou. A classe
``ambiguous`` (grupo, candidato) nunca sustenta: vira "necessita validação humana". A declaração vence a evidência, e onde as duas discordam o
item sai ``contested`` com a evidência contrária listada. Não há nota, pontuação nem percentual: toda saída numérica é uma contagem inteira.
"""

from __future__ import annotations

from collections import defaultdict
from collections.abc import Mapping, Sequence
from dataclasses import dataclass

from contracts import parity as contract
from contracts.parity import LEGACY, MODERN, Declaration, Facts, Observation
from knowledge.analysis import strength
from knowledge.parity import evidence, matcher

RULES = 1

IMPLEMENTED = "implemented"
PARTIAL = "partial"
NOT_IMPLEMENTED = "not_implemented"
DIFFERENT_BEHAVIOR = "different_behavior"
REPLACED = "replaced"
DEPENDENCY_NOT_MIGRATED = "dependency_not_migrated"
RULE_NOT_IDENTIFIED = "rule_not_identified"
NEEDS_HUMAN_VALIDATION = "needs_human_validation"
NOT_APPLICABLE = "not_applicable"
# A ordem do documento 5, seção 6: é a ordem em que o relatório lista.
STATES = (
    IMPLEMENTED, PARTIAL, NOT_IMPLEMENTED, DIFFERENT_BEHAVIOR, REPLACED, DEPENDENCY_NOT_MIGRATED, RULE_NOT_IDENTIFIED, NEEDS_HUMAN_VALIDATION,
    NOT_APPLICABLE,
)

VALIDATED = "validated"
NOT_VALIDATED = "not_validated"
VALIDATIONS = (VALIDATED, NOT_VALIDATED)

BEHAVIOR = "behavior"
CONTRACT = "contract"
DATA = "data"
STRUCTURE = "structure"
TEXT = "text"
DECLARATION = "declaration"
RULE = "rule"
NONE = "none"
SUSTAINED_BY = (BEHAVIOR, CONTRACT, DATA, STRUCTURE, TEXT, DECLARATION, RULE, NONE)

SUSTAINS = "sustains"
OPEN = "open"
REFUSED = "refused"
ROLES = (SUSTAINS, OPEN, REFUSED)
# O par que só a pessoa apontou: o casador não o propôs.
DECLARED = "declared"
KINDS = (*matcher.KINDS, DECLARED)

DECLARED_NOT_APPLICABLE = "declared_not_applicable"
DECLARED_REPLACED = "declared_replaced"
EVIDENCE_CONFLICT = "evidence_conflict"
SCENARIO_FAILED = "scenario_failed"
RULE_UNMATCHED = "rule_unmatched"
CALLS_UNCOVERED = "calls_uncovered"
SUSTAINED = "sustained"
DEPENDENCY_ABSENT = "dependency_absent"
ONLY_AMBIGUOUS = "only_ambiguous"
ALL_REFUSED = "all_refused"
NO_COUNTERPART = "no_counterpart"
REASONS = (
    DECLARED_NOT_APPLICABLE, DECLARED_REPLACED, EVIDENCE_CONFLICT, SCENARIO_FAILED, RULE_UNMATCHED, CALLS_UNCOVERED, SUSTAINED, DEPENDENCY_ABSENT,
    ONLY_AMBIGUOUS, ALL_REFUSED, NO_COUNTERPART,
)

APPLIED = "applied"
IDLE = "idle"
OVERRIDDEN = "overridden"
ORPHANED = "orphaned"
EFFECTS = (APPLIED, IDLE, OVERRIDDEN, ORPHANED)

# Do mais fraco para o mais forte: o que abre a dúvida na linha 9 é o mais forte que houver.
_OPEN_RANK = (TEXT, STRUCTURE, CONTRACT)


@dataclass(frozen=True)
class Classified:
    """``items``: um por capacidade do legado. ``modern_only``: as do moderno que nenhum par em pé aponta. ``effects``: o que cada declaração fez."""

    items: tuple[dict, ...]
    modern_only: tuple[dict, ...]
    effects: tuple[dict, ...]
    unused_facts: int


@dataclass(frozen=True)
class _Ruling:
    capability: Mapping[str, Declaration]
    pairs: Mapping[tuple[str, str], Declaration]
    effects: tuple[dict, ...]


@dataclass(frozen=True)
class _Decision:
    state: str
    reason: str
    sustained_by: str
    confidence: str | None
    validation: str | None = None
    missing: tuple[dict, ...] = ()
    truncated: bool = False


def classify(correspondences: Sequence[dict], unmatched: Mapping[str, Sequence[dict]], declarations: Sequence[Declaration], facts: Facts) -> Classified:
    """``declarations`` são as que valem, uma por assunto, na ordem em que foram gravadas. Um fato ``None`` em ``facts`` não foi lido e não decide nada."""
    universe = {role: _universe(correspondences, unmatched[role], role) for role in contract.ROLES}
    proposed: dict[str, list[dict]] = defaultdict(list)
    for found in correspondences:
        proposed[found[LEGACY]["id"]].append(found)
    ruling = _rule(declarations, universe, {(found[LEGACY]["id"], found[MODERN]["id"]) for found in correspondences})
    observations = {(item.legacy, item.modern): item for item in facts.observations or ()}
    dependencies = _by_capability(facts.dependencies)
    rules = _by_capability(facts.rules)
    used: set[tuple[str, str]] = set()
    items = []
    for ref in sorted(universe[LEGACY].values(), key=_order):
        pairs = _counterparts(ref["id"], proposed[ref["id"]], ruling, observations, universe[MODERN])
        used.update((ref["id"], pair["modern"]["id"]) for pair in pairs if pair["observed"] is not None)
        items.append(_item(ref, pairs, ruling.capability.get(ref["id"]), dependencies[ref["id"]], rules[ref["id"]]))
    standing = {pair["modern"]["id"] for item in items for pair in item["counterparts"] if pair["role"] != REFUSED}
    unused = (
        len(observations.keys() - used)
        + sum(len(found) for capability, found in (*dependencies.items(), *rules.items()) if capability not in universe[LEGACY])
    )
    return Classified(
        tuple(items), tuple(ref for ref in sorted(universe[MODERN].values(), key=_order) if ref["id"] not in standing), ruling.effects, unused,
    )


def _universe(correspondences: Sequence[dict], unmatched: Sequence[dict], role: str) -> dict[str, dict]:
    """As capacidades de um lado que o casamento viu: as que entraram em alguma correspondência e as que ficaram sem par."""
    return {ref["id"]: ref for ref in (*(found[role] for found in correspondences), *(left["capability"] for left in unmatched))}


def _order(ref: dict) -> tuple:
    return (ref["path"] or "", ref["kind"], ref["method"] or "", ref["id"])


def _by_capability(found: Sequence | None) -> dict[str, list]:
    grouped: dict[str, list] = defaultdict(list)
    for item in found or ():
        grouped[item.capability].append(item)
    return grouped


def _rule(declarations: Sequence[Declaration], universe: Mapping[str, Mapping[str, dict]], proposed: set[tuple[str, str]]) -> _Ruling:
    """
    O que cada declaração faz. Órfã: uma das capacidades sumiu, e ela não decide nada. Entre a declaração sobre a capacidade e a confirmação de um
    par da mesma capacidade vale a mais nova, e a outra fica vencida. A recusa de um par que o casador não propõe não tem o que desfazer.
    """
    missing = {
        item.id: [role for role, capability in ((LEGACY, item.legacy), (MODERN, item.modern)) if capability is not None and capability not in universe[role]]
        for item in declarations
    }
    alive = [(at, item) for at, item in enumerate(declarations) if not missing[item.id]]
    about_capability = {item.legacy: at for at, item in alive if item.modern is None}
    last_confirmation = {item.legacy: at for at, item in alive if item.verdict == contract.CONFIRM}
    capability: dict[str, Declaration] = {}
    pairs: dict[tuple[str, str], Declaration] = {}
    effects = {item.id: ORPHANED for item in declarations if missing[item.id]}
    for at, item in alive:
        if item.modern is None:
            lost = last_confirmation.get(item.legacy, -1) > at
        else:
            lost = item.verdict == contract.CONFIRM and about_capability.get(item.legacy, -1) > at
        if lost:
            effects[item.id] = OVERRIDDEN
        elif item.modern is None:
            capability[item.legacy] = item
            effects[item.id] = APPLIED
        elif item.verdict == contract.REFUSE and (item.legacy, item.modern) not in proposed:
            effects[item.id] = IDLE
        else:
            pairs[(item.legacy, item.modern)] = item
            effects[item.id] = APPLIED
    return _Ruling(capability, pairs, tuple({"id": item.id, "effect": effects[item.id], "missing": missing[item.id]} for item in declarations))


def _counterparts(
    legacy: str, proposed: Sequence[dict], ruling: _Ruling, observations: Mapping[tuple[str, str], Observation], modern: Mapping[str, dict],
) -> list[dict]:
    found = [_counterpart(item[MODERN], item, ruling.pairs.get((legacy, item[MODERN]["id"])), observations.get((legacy, item[MODERN]["id"]))) for item in proposed]
    seen = {pair["modern"]["id"] for pair in found}
    found.extend(
        _counterpart(modern[other], None, declared, observations.get((legacy, other)))
        for (capability, other), declared in ruling.pairs.items() if capability == legacy and other not in seen
    )
    return found


def _counterpart(modern: dict, found: dict | None, declared: Declaration | None, observed: Observation | None) -> dict:
    kind = found["kind"] if found else DECLARED
    verdict = declared.verdict if declared else None
    if verdict == contract.REFUSE:
        role = REFUSED
    else:
        role = SUSTAINS if verdict == contract.CONFIRM or kind == matcher.MATCHED else OPEN
    return {
        "modern": modern,
        "correspondence": found["id"] if found else None,
        "kind": kind,
        "role": role,
        # Só a declaração sustenta o par que o contrato não deu: a classe é a de uma decisão aprovada pela pessoa.
        "confidence": found["confidence"] if found else strength.APPROVED,
        "basis": found["basis"] if found else [],
        "declaration": declared.id if declared else None,
        "verdict": verdict,
        "observed": {"passed": observed.passed, "failed": observed.failed} if observed else None,
        "evidence": found["evidence"] if found else {"for": [], "against": []},
        "notCompared": found["notCompared"] if found else [],
    }


def _item(ref: dict, pairs: list[dict], declared: Declaration | None, dependencies: Sequence, rules: Sequence) -> dict:
    decision = _decide(pairs, declared, dependencies, rules)
    sustaining = [pair for pair in pairs if pair["role"] == SUSTAINS]
    return {
        "capability": ref,
        "state": decision.state,
        "validation": decision.validation,
        "reason": decision.reason,
        "confidence": decision.confidence,
        "sustainedBy": decision.sustained_by,
        "contested": _contested(pairs, declared),
        "declaration": declared.id if declared else None,
        "observed": {
            name: sum(pair["observed"][name] for pair in sustaining if pair["observed"] is not None) for name in ("passed", "failed")
        },
        "counterparts": pairs,
        "missing": {"calls": list(decision.missing), "truncated": decision.truncated},
        "dependencies": [{"kind": item.kind, "name": item.name, "confidence": item.confidence} for item in dependencies],
        "rules": [item.rule for item in rules],
    }


def _decide(pairs: Sequence[dict], declared: Declaration | None, dependencies: Sequence, rules: Sequence) -> _Decision:
    """A tabela de decisão, na ordem: a primeira linha que vale decide."""
    sustaining = [pair for pair in pairs if pair["role"] == SUSTAINS]
    waiting = [pair for pair in pairs if pair["role"] == OPEN]
    conflicts = [pair for pair in waiting if pair["kind"] == matcher.CONFLICTING]
    if declared is not None and declared.verdict == contract.NOT_APPLICABLE:
        return _Decision(NOT_APPLICABLE, DECLARED_NOT_APPLICABLE, DECLARATION, strength.APPROVED)
    if declared is not None:
        return _Decision(REPLACED, DECLARED_REPLACED, DECLARATION, strength.APPROVED, NOT_VALIDATED)
    if conflicts:
        return _Decision(NEEDS_HUMAN_VALIDATION, EVIDENCE_CONFLICT, CONTRACT, _weakest(pair["confidence"] for pair in conflicts))
    if sustaining:
        return _present(sustaining, rules)
    if dependencies:
        return _Decision(DEPENDENCY_NOT_MIGRATED, DEPENDENCY_ABSENT, DATA, _weakest(item.confidence for item in dependencies))
    if waiting:
        return _Decision(NEEDS_HUMAN_VALIDATION, ONLY_AMBIGUOUS, max((_opened_by(pair) for pair in waiting), key=_OPEN_RANK.index), strength.AMBIGUOUS)
    if pairs:
        return _Decision(NOT_IMPLEMENTED, ALL_REFUSED, DECLARATION, strength.APPROVED)
    return _Decision(NOT_IMPLEMENTED, NO_COUNTERPART, NONE, None)


def _present(sustaining: Sequence[dict], rules: Sequence) -> _Decision:
    """As linhas 4 a 7: há quem sustente. Um cenário vermelho ou uma regra sem correspondente tiram a presença; chamadas sem cobertura fazem dela parcial."""
    # O par que só a declaração sustenta não tem a classe de um conflito que a pessoa desfez nem a de um candidato: é a decisão dela.
    confidence = _weakest(pair["confidence"] if pair["kind"] == matcher.MATCHED else strength.APPROVED for pair in sustaining)
    observed = [pair["observed"] for pair in sustaining if pair["observed"] is not None]
    if any(found["failed"] for found in observed):
        return _Decision(DIFFERENT_BEHAVIOR, SCENARIO_FAILED, BEHAVIOR, confidence)
    if rules:
        return _Decision(RULE_NOT_IDENTIFIED, RULE_UNMATCHED, RULE, confidence)
    validated = any(found["passed"] for found in observed)
    if validated:
        sustained_by = BEHAVIOR
    else:
        sustained_by = CONTRACT if any(pair["kind"] == matcher.MATCHED for pair in sustaining) else DECLARATION
    validation = VALIDATED if validated else NOT_VALIDATED
    missing, truncated = _uncovered(sustaining)
    if missing:
        return _Decision(PARTIAL, CALLS_UNCOVERED, sustained_by, confidence, validation, tuple(missing), truncated)
    return _Decision(IMPLEMENTED, SUSTAINED, sustained_by, confidence, validation)


def _uncovered(sustaining: Sequence[dict]) -> tuple[list[dict], bool]:
    """
    As chamadas do legado que nenhum par que sustenta cobre. Só é dito onde as chamadas de todo par foram comparadas e concordam: um par que
    sustenta só pela rota, ou só pela declaração, não diz o que falta. ``truncated`` avisa que alguma lista guardada foi cortada.
    """
    left: dict[tuple, dict] | None = None
    truncated = False
    for pair in sustaining:
        if not any(item["finding"] in evidence.AGREEING for item in pair["evidence"]["for"]):
            return [], False
        only = next((item for item in pair["evidence"]["against"] if item["finding"] == evidence.CALLS_ONLY_LEGACY), None)
        calls = {(call["method"], call["host"], call["path"]): call for call in only["calls"]} if only else {}
        truncated = truncated or bool(only and only["omitted"])
        left = calls if left is None else {key: call for key, call in left.items() if key in calls}
    return list((left or {}).values()), truncated


def _opened_by(pair: dict) -> str:
    """Um grupo é contrato que não escolhe o par; o candidato abre pelo que o sustenta: chamadas em comum, a forma do conjunto ou só o nome."""
    if pair["kind"] == matcher.GROUPED or evidence.CALLS in pair["basis"]:
        return CONTRACT
    return STRUCTURE if evidence.SHAPE in pair["basis"] else TEXT


def _contested(pairs: Sequence[dict], declared: Declaration | None) -> bool:
    """A declaração contradiz a evidência: recusou o que o contrato casava, confirmou um conflito, ou tirou do destino uma capacidade que o contrato casa."""
    return any(
        (pair["verdict"] == contract.REFUSE and pair["kind"] == matcher.MATCHED)
        or (pair["verdict"] == contract.CONFIRM and pair["kind"] == matcher.CONFLICTING)
        or (declared is not None and pair["kind"] == matcher.MATCHED and pair["role"] != REFUSED)
        for pair in pairs
    )


def _weakest(found) -> str | None:
    confidence = None
    for item in found:
        confidence = strength.weakest(confidence, item)
    return confidence
