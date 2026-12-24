"""O que a resposta dos estados de paridade diz: o estado do casamento em que eles se apoiam, a distribuição, a lista por estado e o que não foi visto.

Função pura sobre o que ``match_report`` já diz do par e o que ``states`` classificou: não lê banco nem disco. Os estados só saem quando o
casamento guardado vale para as revisões lidas agora; sem isso a lista sai vazia e a limitação diz por quê. A distribuição conta por estado (com
a validação ao lado), por classe de evidência e por menor classe: não há nota global nem "porcentagem migrada". Os pontos cegos do casamento
valem para todo estado que sai dele e vêm junto; cada fato não lido (comportamento, dependência, regra) vira um ponto cego próprio, e o
comportamento lido traz o seu: só o que os cenários exercitam foi observado.
"""

from __future__ import annotations

from collections import Counter

from contracts.parity import CLASSES, Facts
from knowledge.parity import match_report, states
from knowledge.parity.states import Classified

NO_CONFIDENCE = "none"

BEHAVIOR_NOT_OBSERVED = "behavior_not_observed"
BEHAVIOR_BY_SCENARIO = "behavior_by_scenario"
DEPENDENCIES_NOT_READ = "dependencies_not_read"
RULES_NOT_READ = "rules_not_read"
MISSING_BY_CALLS = "missing_by_calls"
DECLARED_NOT_READ = "declared_not_read"

STATES_NOT_CLASSIFIED = "STATES_NOT_CLASSIFIED"
STATES_TRUNCATED = "STATES_TRUNCATED"
DECLARATIONS_ORPHANED = "DECLARATIONS_ORPHANED"
FACTS_UNUSED = "FACTS_UNUSED"

_NOT_READ = (
    ("observations", BEHAVIOR_NOT_OBSERVED, "Nenhum comportamento observado foi lido: não há execução de cenário de caracterização. Nenhum estado sai validado nem como comportamento diferente, e todo estado que afirma presença no destino sai como não validado."),
    ("dependencies", DEPENDENCIES_NOT_READ, "As dependências do legado ausentes no destino (pacote, serviço, tabela, fila) não foram lidas: os dois lados não são comparados por dependência. Nenhuma capacidade sai como dependência não migrada."),
    ("rules", RULES_NOT_READ, "As regras de negócio aprovadas sem correspondente no destino não foram lidas: não há vínculo entre a regra do legado e o que a cumpre no destino. Nenhuma capacidade sai como regra não identificada."),
)
_BY_SCENARIO = "O comportamento foi observado só por cenário de caixa-preta executado no legado e no moderno, em {pairs} par(es) de capacidades. Um cenário verde nos dois lados valida o que ele exercita, não a capacidade inteira; o par sem cenário segue como não validado; e o resultado vale para a versão que estava publicada em cada ambiente quando o cenário rodou."
_MISSING = "O que falta num estado parcial é contado só pelas chamadas externas do legado que nenhum par que sustenta cobre. O conjunto vem do fecho por arquivo e cada par guarda até 10 chamadas: pode faltar mais do que o listado, e uma chamada que a tela só alcança pelo arquivo comum pode sair como falta sem ser."


def build(base: dict, classified: Classified | None, facts: Facts, limit: int) -> dict:
    """``base`` é a resposta do casamento do mesmo par; ``classified`` é ``None`` quando o casamento não vale para as revisões lidas."""
    ordered = sorted(classified.items, key=lambda item: states.STATES.index(item["state"])) if classified else []
    items = ordered[:limit]
    modern_only = list(classified.modern_only[:limit]) if classified else []
    cut = {
        "limit": limit,
        "items": len(ordered) - len(items),
        "modernOnly": len(classified.modern_only) - len(modern_only) if classified else 0,
    }
    summary = _summary(classified) if classified else None
    return {
        "sides": base["sides"],
        "space": base["space"],
        "matching": base["matching"],
        "rules": states.RULES,
        "summary": summary,
        "items": items,
        "modernOnly": modern_only,
        "declarations": list(classified.effects) if classified else [],
        "cut": cut,
        "blindSpots": [*_spots(facts, summary), *base["blindSpots"]],
        "limitations": [
            # O corte das listas do casamento é da resposta dele: os estados são calculados sobre tudo o que o espaço guarda.
            *(limit for limit in base["limitations"] if limit["code"] != match_report.MATCH_TRUNCATED),
            *_limits(classified, summary, cut),
        ],
    }


def _summary(classified: Classified) -> dict:
    by_state = Counter((item["state"], item["validation"]) for item in classified.items)
    evidence = Counter(item["sustainedBy"] for item in classified.items)
    confidence = Counter(item["confidence"] or NO_CONFIDENCE for item in classified.items)
    effects = Counter(item["effect"] for item in classified.effects)
    return {
        "capabilities": len(classified.items),
        "byState": {
            state: {
                "total": sum(by_state[(state, validation)] for validation in (*states.VALIDATIONS, None)),
                "validated": by_state[(state, states.VALIDATED)],
                "notValidated": by_state[(state, states.NOT_VALIDATED)],
            }
            for state in states.STATES
        },
        "byEvidence": {kind: evidence[kind] for kind in states.SUSTAINED_BY},
        "byConfidence": {name: confidence[name] for name in (*CLASSES, NO_CONFIDENCE)},
        "contested": sum(1 for item in classified.items if item["contested"]),
        "declarations": {"received": len(classified.effects), **{effect: effects[effect] for effect in states.EFFECTS}},
        "modernOnly": len(classified.modern_only),
    }


def _spot(kind: str, detail: str) -> dict:
    return {"kind": kind, "detail": detail, "where": None}


def _spots(facts: Facts, summary: dict | None) -> list[dict]:
    found = [_spot(kind, detail) for name, kind, detail in _NOT_READ if getattr(facts, name) is None]
    if facts.observations is not None:
        found.insert(0, _spot(BEHAVIOR_BY_SCENARIO, _BY_SCENARIO.format(pairs=len(facts.observations))))
    found.append(_spot(MISSING_BY_CALLS, _MISSING))
    declared = summary["byEvidence"][states.DECLARATION] if summary else 0
    if declared:
        found.append(_spot(DECLARED_NOT_READ, f"{declared} estado(s) saem de declaração da pessoa e não de evidência lida: a declaração vence a evidência, e onde as duas discordam o item sai marcado como contestado, com a evidência contrária listada."))
    return found


def _limit(code: str, message: str) -> dict:
    return {"code": code, "message": message, "side": None}


def _limits(classified: Classified | None, summary: dict | None, cut: dict) -> list[dict]:
    if classified is None or summary is None:
        return [_limit(STATES_NOT_CLASSIFIED, "Os estados de paridade não foram calculados: o casamento deste par não vale para as revisões lidas agora. Isso não quer dizer que nada foi migrado.")]
    found: list[dict] = []
    orphaned = summary["declarations"][states.ORPHANED]
    if orphaned:
        found.append(_limit(DECLARATIONS_ORPHANED, f"{orphaned} declaração(ões) apontam uma capacidade que não existe na revisão lida: não decidem estado nenhum e continuam guardadas. Voltam a valer se a capacidade voltar."))
    if classified.unused_facts:
        found.append(_limit(FACTS_UNUSED, f"{classified.unused_facts} fato(s) recebido(s) apontam uma capacidade ou um par que não está na revisão lida e não entraram em nenhum estado."))
    if cut["items"] or cut["modernOnly"]:
        found.append(_limit(STATES_TRUNCATED, f"A resposta lista até {cut['limit']} itens por lista, na ordem dos estados: {cut['items']} capacidade(s) do legado e {cut['modernOnly']} do moderno ficaram de fora desta resposta. A distribuição conta todas."))
    return found
