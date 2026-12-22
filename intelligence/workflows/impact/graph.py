"""O fluxo ``engineering.change_impact``: o impacto de uma mudança grande, só leitura.

Quatro leituras determinísticas do motor (escopo, alcance, atenção, fronteiras), a montagem do resultado e, se o modelo for permitido, uma explicação que só ordena
e explica o que o motor devolveu. Sem modelo, ou com o modelo fora do ar, o resultado é o mesmo, sem a narrativa e com o aviso nas limitações. Não há pausa, aprovação
nem checkpoint, e nada é gravado no projeto: o motor guarda o que quiser do ack. O tempo só corta as leituras que ainda faltam (o resultado sai com o que já existe e
diz o que faltou); o texto da mudança vai só ao modelo e o token do proxy fica só no cliente de modelo.
"""

from __future__ import annotations

from typing import Callable, Iterator, TypedDict

from langgraph.graph import END, START, StateGraph

from agents.model_client import ModelClient
from agents.runner import Model
from contracts.impact_flow import ACK_SCHEMA, IMPACT_ID, ImpactRequest, parse_impact
from contracts.messages import ContractError
from infrastructure.events import Emitter, now
from workflows.engineering.state import Segment, copy_state, limit
from workflows.impact import nodes

WORKFLOW_ID = "engineering.change_impact"
WORKFLOW_VERSION = "1"
# O motor define o orçamento; o runtime só restringe. As leituras são em memória e levam segundos num projeto grande; com modelo, a espera pela chamada tem
# o prazo do próprio motor, e o tempo que conta contra o teto é o de trabalho do runtime.
MAX_MILLISECONDS = 60000
MAX_MILLISECONDS_MODEL = 180000
LIMIT_TIME = "LIMIT_TIME"
# O alcance é obrigatório e as leituras que o seguem são o que o tempo pode pular; depois das fronteiras só falta montar.
_SKIPPABLE_AFTER = ("reach", "attention")
# Cinco leituras e montagens, mais a explicação: o teto de etapas é só uma trava de segurança do ``Segment``.
MAX_ITERATIONS = 8

__all__ = ["WORKFLOW_ID", "WORKFLOW_VERSION", "build", "run_impact"]


class State(TypedDict, total=False):
    """O estado guarda as respostas do motor em memória; nada disso vai para checkpoint."""

    impact_id: str
    project_id: str
    execution_id: str
    started_at: str
    scope: object
    reach: dict | None
    attention: dict | None
    boundaries: dict | None
    result: dict | None
    narrative: dict
    limitations: list[dict]
    failure: str
    stopped: str
    tokens: int
    model_calls: int
    input_tokens: int
    output_tokens: int


def run_impact(payload: dict, clock: Callable[[], float] | None = None,
               model_factory: Callable[[ImpactRequest], Model] | None = None) -> Iterator[dict]:
    try:
        request = parse_impact(payload)
    except ContractError as ex:
        yield _rejected(payload, str(ex))
        return
    emitter = Emitter(request.execution_id)
    model = (model_factory or _broker)(request) if request.model_allowed else None
    segment = Segment(
        emitter, clock, MAX_ITERATIONS, min(MAX_MILLISECONDS_MODEL if model else MAX_MILLISECONDS, request.max_milliseconds), None, model,
        request.max_tokens if model else 0,
    )
    yield emitter.event("workflow.started", {"workflowId": WORKFLOW_ID, "workflowVersion": WORKFLOW_VERSION})
    run = nodes.Run(request, segment)
    app = build(run).compile()
    final: dict = {}
    for mode, chunk in app.stream(_initial(request), stream_mode=["custom", "values"]):
        if mode == "custom":
            yield chunk
        else:
            final = chunk
    yield _ack(request, final)


def build(run: nodes.Run) -> StateGraph:
    segment = run.segment
    graph = StateGraph(State)
    graph.add_node("scope", _bounded(segment, lambda state: nodes.scope(state, run), "scope"))
    graph.add_node("reach", _bounded(segment, lambda state: nodes.reach_step(state, run), "reach"))
    graph.add_node("attention", _bounded(segment, lambda state: nodes.attention_step(state, run), "attention"))
    graph.add_node("boundaries", _bounded(segment, lambda state: nodes.boundaries_step(state, run), "boundaries"))
    graph.add_node("assemble", _bounded(segment, lambda state: nodes.assemble(state, run), "assemble"))
    graph.add_node("explain", lambda state: nodes.explain(copy_state(state), run))

    graph.add_edge(START, "scope")
    # Sem sementes ou sem o mapa não há o que montar; o tempo estourado pula as leituras que faltam e monta com o que existe.
    graph.add_conditional_edges("scope", lambda state: _after(state, "reach"), ["reach", "assemble", END])
    graph.add_conditional_edges("reach", lambda state: _after(state, "attention"), ["attention", "assemble", END])
    graph.add_conditional_edges("attention", lambda state: _after(state, "boundaries"), ["boundaries", "assemble", END])
    graph.add_edge("boundaries", "assemble")
    graph.add_edge("assemble", "explain")
    graph.add_edge("explain", END)
    return graph


def _after(state: dict, normal: str) -> str:
    return END if state.get("failure") else "assemble" if state.get("stopped") else normal


def _bounded(segment: Segment, node: Callable[[dict], dict], name: str) -> Callable[[dict], dict]:
    """Passar do tempo depois de uma leitura não derruba o que já existe: o que falta é pulado, dito, e o resultado sai com o que foi lido."""

    def run(state: dict) -> dict:
        state = node(copy_state(state))
        if not state.get("failure") and name in _SKIPPABLE_AFTER and segment.work_ms() > segment.max_milliseconds:
            state["stopped"] = LIMIT_TIME
            limit(state, LIMIT_TIME, "O tempo da análise acabou: as leituras que faltavam foram puladas e o resultado traz só o que já foi lido.")
        return state

    return run


def _initial(request: ImpactRequest) -> dict:
    return {
        "impact_id": request.impact_id,
        "project_id": request.project_id,
        "execution_id": request.execution_id,
        "started_at": now(),
        "reach": None,
        "attention": None,
        "boundaries": None,
        "result": None,
        "narrative": nodes.NO_NARRATIVE,
        "limitations": [],
        "failure": "",
        "stopped": "",
        "tokens": 0,
        "model_calls": 0,
        "input_tokens": 0,
        "output_tokens": 0,
    }


def _ack(request: ImpactRequest, state: dict) -> dict:
    state = copy_state(state) if state else _initial(request)
    failure = state.get("failure") or ""
    limitations = list(state.get("limitations") or [])
    status = "failed" if failure else "completed_with_limitations" if limitations else "completed"
    ack = {
        "schema": ACK_SCHEMA,
        "impactId": request.impact_id,
        "executionId": request.execution_id,
        "projectId": request.project_id,
        "status": status,
        "workflowId": WORKFLOW_ID,
        "workflowVersion": WORKFLOW_VERSION,
        "startedAt": state["started_at"],
        "completedAt": now(),
    }
    if failure:
        ack["failure"] = failure
    else:
        ack.update(state["result"])
        ack["narrative"] = state["narrative"]
    ack["limitations"] = limitations
    ack["usage"] = {
        "modelCalls": int(state.get("model_calls") or 0),
        "inputTokens": int(state.get("input_tokens") or 0),
        "outputTokens": int(state.get("output_tokens") or 0),
        "tokens": int(state.get("tokens") or 0),
    }
    return ack


def _rejected(payload: object, reason: str) -> dict:
    raw = payload.get("impactId") if isinstance(payload, dict) else None
    identifier = raw if isinstance(raw, str) and IMPACT_ID.match(raw) else ""
    return {"schema": ACK_SCHEMA, "impactId": identifier, "status": "rejected", "failure": "CONTRACT_INVALID", "field": reason}


def _broker(request: ImpactRequest) -> Model:
    return ModelClient(request.broker_url, request.broker_token, request.execution_id)
