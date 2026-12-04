"""Atualiza o índice sem abrir fluxo nem prévia: recebe do motor a lista inteira das fontes, com o texto só do que mudou, e
devolve o que foi feito. Não busca e não chama modelo. O que não vier na lista sai do índice, como em qualquer sincronização.
"""

from __future__ import annotations

from contracts.messages import SyncRequest
from knowledge import index

SYNC_ACK = "ai.knowledge.sync.ack.v1"


def refresh(request: SyncRequest) -> dict:
    return {
        "schema": SYNC_ACK,
        **index.sync(request.knowledge_root, request.project_id, request.sources, request.scope, request.remove, request.keep),
    }
