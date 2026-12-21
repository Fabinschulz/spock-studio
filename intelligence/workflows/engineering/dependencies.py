"""As dependências dos arquivos que o impacto cita, lidas do mapa no momento da execução e gravadas no resultado: o mapa de depois
pode ser outro, e quem revê a execução precisa do que valia quando ela rodou. A leitura (um salto e o transitivo) é de ``reach_graph``."""

from __future__ import annotations

import sqlite3
import sys

from contracts.engineering import GRAPH_SCHEMA, MAX_GRAPH_FILES, impact_ok
from infrastructure.events import now
from knowledge import graph as knowledge_graph
from knowledge.index import KnowledgeError
from workflows.engineering import reach_graph
from workflows.engineering.state import Segment, limit

IMPACT_GRAPH_NOT_READ = "IMPACT_GRAPH_NOT_READ"
# Sem modelo o impacto cita poucos trechos e a leitura cabe em qualquer limite; com modelo o teto é o do contrato.
MAX_FILES = 5
INDEX_INCOMPLETE = ("INDEX_PENDING", "INDEX_INVALID", "INDEX_FILES_TRUNCATED")
# A leitura não pode empurrar a execução para o limite de tempo: perto dele os arquivos que faltam ficam como não lidos.
_RESERVE_MS = 1000


def cited_files(state: dict, ceiling: int) -> list[str]:
    """Os arquivos do projeto dos trechos que o impacto cita; documentos do motor (``@...``) não são arquivos do projeto."""
    cited = set((state.get("impact") or {}).get("evidence") or [])
    files: list[str] = []
    for item in state.get("evidence") or []:
        if not isinstance(item, dict) or item.get("chunkId") not in cited:
            continue
        name = item.get("filePath")
        if isinstance(name, str) and name and not name.startswith("@") and name not in files:
            files.append(name)
    return files[:ceiling]


def impact_graph(state: dict, segment: Segment) -> dict:
    if state.get("failure") or not impact_ok(state.get("impact"), state.get("evidence")):
        return state
    files = cited_files(state, MAX_GRAPH_FILES if segment.model is not None else MAX_FILES)
    root = state.get("knowledge_root")
    if not files or not root:
        return state

    def out_of_time() -> bool:
        return segment.work_ms() + _RESERVE_MS >= segment.max_milliseconds

    try:
        body = reach_graph.read(root, state["project_id"], files, out_of_time)
    except (KnowledgeError, sqlite3.Error, OSError) as ex:
        cause = type(ex.__cause__).__name__ if ex.__cause__ else type(ex).__name__
        print(f"[ai] mapa indisponível nas dependências do impacto: {cause}", file=sys.stderr, flush=True)
        body = reach_graph.unread(files)
    state["impact_graph"] = {
        "schema": GRAPH_SCHEMA,
        "source": "index",
        "indexComplete": not any(item.get("code") in INDEX_INCOMPLETE for item in state.get("limitations") or []),
        "readAt": now(),
        **body,
    }
    if any(entry["state"] == knowledge_graph.NOT_READ for entry in body["files"]):
        limit(state, IMPACT_GRAPH_NOT_READ, "As dependências de parte dos arquivos citados não foram lidas do mapa (tempo ou falha do índice).")
    return state
