"""Os nós do fluxo de impacto: quatro leituras do motor, a montagem e a explicação do modelo.

As leituras (``scope``, ``reach``, ``attention``, ``boundaries``) chamam as operações do motor em memória, uma vez cada: o impacto é uma travessia só (``reach``
a três saltos, com o recorte de dois saltos dentro dela) e a atenção e as fronteiras olham os arquivos que essa travessia trouxe. Nenhum nó inventa arquivo nem
relação, e nenhum grava no projeto (a única gravação é a do cache de resultados do motor). O modelo só entra em ``explain``, depois do resultado montado.
"""

from __future__ import annotations

import sqlite3
import sys
from dataclasses import dataclass
from typing import Callable

from agents import impact as agent
from contracts.impact_flow import MAX_SEEDS, ImpactRequest
from contracts.messages import AttentionOptions, BoundariesOptions
from knowledge.analysis.boundaries import boundaries
from knowledge.analysis.reach import reach
from knowledge.analysis.survey import attend
from knowledge.index import KnowledgeError
from workflows.engineering import reach_graph
from workflows.engineering.budget import model_call
from workflows.engineering.state import Segment, fail, limit
from workflows.impact import reading
from workflows.impact import scope as scope_module

NO_MODEL = "IMPACT_NO_MODEL"
NOT_INDEXED = "IMPACT_NOT_INDEXED"
UNKNOWN_MODULE = "IMPACT_UNKNOWN_MODULE"
SEEDS_CUT = "IMPACT_SEEDS_CUT"
STEP_SKIPPED = "IMPACT_STEP_SKIPPED"
INDEX_UNAVAILABLE = "INDEX_UNAVAILABLE"
ANALYSIS_SKIPPED = "analysis_skipped"
NARRATIVE_FALLBACK = "IMPACT_NARRATIVE_FALLBACK"

NO_NARRATIVE = {"source": "none", "summary": None, "lookFirst": [], "testsFirst": [], "blindSpots": []}


@dataclass
class Run:
    request: ImpactRequest
    segment: Segment


def scope(state: dict, run: Run) -> dict:
    found = scope_module.resolve(run.request.knowledge_root, run.request.project_id, run.request.change)
    state["scope"] = found
    if found.unknown_modules:
        limit(state, UNKNOWN_MODULE, f"O índice não conhece {len(found.unknown_modules)} módulo(s) pedido(s): {', '.join(found.unknown_modules)[:200]}.")
    if found.cut:
        limit(state, SEEDS_CUT, f"A mudança passou do teto de {MAX_SEEDS} arquivos: {found.cut} ficaram fora da análise.")
    if not found.seeds:
        fail(state, "IMPACT_NO_SEEDS", "Nenhum arquivo para analisar: os módulos pedidos não têm arquivo no índice.")
    return state


def reach_step(state: dict, run: Run) -> dict:
    answer = _read(lambda: reach(run.request.knowledge_root, run.request.project_id, list(state["scope"].seeds), reading.REACH_OPTIONS))
    if answer is None:
        return fail(state, INDEX_UNAVAILABLE, "O mapa do índice não respondeu (índice indisponível ou com falha): nada se sabe das relações dos arquivos da mudança.")
    state["reach"] = answer
    if answer["graphRevision"] is None:
        limit(state, NOT_INDEXED, "O projeto ainda não foi indexado: nada foi analisado além do que o pedido disse.")
    return state


def attention_step(state: dict, run: Run) -> dict:
    paths = reading.attention_paths(state["scope"], state["reach"])
    options = AttentionOptions(top=reading.ATTENTION_TOP)
    state["attention"] = _read(lambda: attend(run.request.knowledge_root, run.request.project_id, paths, options))
    return state


def boundaries_step(state: dict, run: Run) -> dict:
    state["boundaries"] = _read(lambda: boundaries(run.request.knowledge_root, run.request.project_id, BoundariesOptions()))
    return state


def assemble(state: dict, run: Run) -> dict:
    notes = []
    for name in ("attention", "boundaries"):
        if state.get(name) is None:
            message = f"A análise '{name}' não foi lida (tempo ou falha do índice): o resultado não traz o que ela mede."
            limit(state, f"{STEP_SKIPPED}_{name.upper()}", message)
            notes.append(reach_graph.blind_spot(ANALYSIS_SKIPPED, message, None))
    answers = reading.Answers(state["reach"], state.get("attention"), state.get("boundaries"))
    state["result"] = reading.assemble(run.request.change, state["scope"], answers, notes)
    return state


def explain(state: dict, run: Run) -> dict:
    state["narrative"] = NO_NARRATIVE
    segment = run.segment
    if segment.model is None:
        limit(state, NO_MODEL, "Sem modelo, o resultado traz só o que o motor calculou: a explicação em texto não foi escrita.")
        return state

    def adopt(outcome) -> None:
        state["narrative"] = {"source": "model", **outcome.value}

    def work() -> int:
        return model_call(
            state, segment,
            lambda can_spend: agent.explain(segment.model, run.request.change.text, state["result"], can_spend),
            adopt, NARRATIVE_FALLBACK, "A explicação não veio do modelo; o resultado é o que o motor calculou.",
        )

    started = segment.clock()
    segment.emitter.emit("agent.started", {"agentVersion": agent.AGENT_VERSION}, agent.AGENT_ID)
    tokens = work()
    segment.emitter.emit(
        "agent.completed", {"status": "completed", "durationMs": int((segment.clock() - started) * 1000), "tokens": tokens}, agent.AGENT_ID,
    )
    return state


def _read(call: Callable[[], dict]) -> dict | None:
    """Uma leitura do motor. O índice com falha vira ``None`` (e o resultado diz que a análise não veio); só o tipo da falha vai para o diagnóstico, nunca a mensagem."""
    try:
        return call()
    except (KnowledgeError, sqlite3.Error, OSError) as ex:
        cause = type(ex.__cause__).__name__ if ex.__cause__ else type(ex).__name__
        print(f"[ai] mapa indisponível no fluxo de impacto: {cause}", file=sys.stderr, flush=True)
        return None


__all__ = ["NO_MODEL", "NO_NARRATIVE", "Run", "assemble", "attention_step", "boundaries_step", "explain", "reach_step", "scope"]
