from __future__ import annotations

from agents import prompts
from agents.runner import Model, Outcome, ask
from contracts.engineering import AREAS, IMPACT_SCHEMA, RISKS, impact_from_model, known_chunks

AGENT_ID = "architecture"
MAX_OUTPUT_TOKENS = 1024

_TASK = (
    "Você é o agente de arquitetura de um assistente de engenharia de software. Diga quais áreas do projeto o pedido "
    "afeta e quais riscos existem, só com base no conteúdo fornecido. Formato exato, em JSON: "
    f'{{"schema":"{IMPACT_SCHEMA}","areas":[...],"risks":[...],"evidence":["id-do-trecho"]}}. '
    f"'areas' usa só estes valores: {', '.join(sorted(AREAS))}. 'risks' usa só estes valores: {', '.join(sorted(RISKS))} "
    "(use 'sem-evidencia' se nenhum trecho do projeto foi fornecido e 'sem-stack' se nenhuma stack foi detectada). "
    "'evidence' lista os ids dos trechos que sustentam o impacto, copiados por inteiro como aparecem entre colchetes (com o que "
    "vem depois do '#') e sem os colchetes; cite só ids que aparecem no conteúdo e, se houver trechos, cite ao menos um."
)


def messages(goal: str, stacks: list[str], evidence: list[dict], locale: str | None = None) -> list[dict]:
    stack_line = ", ".join(stacks) if stacks else "nenhuma detectada"
    user = f"Stacks detectadas: {stack_line}\n\n{prompts.request_block(goal)}\n\n{prompts.project_block(evidence)}"
    return [prompts.system(_TASK, locale), {"role": "user", "content": user}]


def assess(model: Model, state: dict, can_spend) -> Outcome:
    known = known_chunks(state.get("evidence"))
    has_stacks = bool(state["stacks"])

    def parse(document: dict) -> dict:
        return impact_from_model(document, known, has_stacks)

    return ask(
        model,
        agent_id=AGENT_ID,
        purpose="architecture",
        messages=messages(state["goal"], list(state["stacks"]), list(state.get("evidence") or []), state.get("agents_locale")),
        max_tokens=MAX_OUTPUT_TOKENS,
        response_schema=IMPACT_SCHEMA,
        parse=parse,
        can_spend=can_spend,
        strip_context=True,
    )
