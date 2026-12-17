from __future__ import annotations

from agents import prompts
from agents.runner import Model, Outcome, ask
from contracts.engineering import PLAN_SCHEMA, Rejected, known_chunks, plan_from_model

AGENT_ID = "planning"
AGENT_VERSION = "1"
MAX_OUTPUT_TOKENS = 1024

_TASK = (
    "Você é o agente de planejamento de um assistente de engenharia de software. Escreva um plano curto e verificável "
    "para o pedido, em português, com 2 a 8 etapas. Formato exato, em JSON: "
    f'{{"schema":"{PLAN_SCHEMA}","steps":[{{"id":"slug-em-minusculas","title":"texto de uma linha","evidence":["id-do-trecho"]}}]}}. '
    "O 'id' de cada etapa é único, começa por uma letra minúscula, usa só letras minúsculas, números e hífen e tem no máximo 32 caracteres.O 'title' tem no máximo 120 caracteres. "
    "Em 'evidence' cite os ids dos trechos do projeto que sustentam a etapa, copiados por inteiro como aparecem entre colchetes "
    "(com o que vem depois do '#') e sem os colchetes; cite só ids que aparecem "
    "no conteúdo. Se houver trechos, ao menos uma etapa precisa citar um. Não invente fatos que o conteúdo não mostre."
)


def messages(goal: str, stacks: list[str], evidence: list[dict], locale: str | None = None) -> list[dict]:
    stack_line = ", ".join(stacks) if stacks else "nenhuma detectada"
    user = f"Stacks detectadas: {stack_line}\n\n{prompts.request_block(goal)}\n\n{prompts.project_block(evidence)}"
    return [prompts.system(_TASK, locale), {"role": "user", "content": user}]


def plan(model: Model, state: dict, can_spend) -> Outcome:
    known = known_chunks(state.get("evidence"))

    def parse(document: dict) -> dict:
        return plan_from_model(document, known)

    return ask(
        model,
        agent_id=AGENT_ID,
        purpose="plan",
        messages=messages(state["goal"], list(state["stacks"]), list(state.get("evidence") or []), state.get("agents_locale")),
        max_tokens=MAX_OUTPUT_TOKENS,
        response_schema=PLAN_SCHEMA,
        parse=parse,
        can_spend=can_spend,
        strip_context=True,
    )


__all__ = ["AGENT_ID", "AGENT_VERSION", "MAX_OUTPUT_TOKENS", "Rejected", "messages", "plan"]
