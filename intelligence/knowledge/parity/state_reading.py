"""A leitura dos estados de paridade de um par: o casamento que o espaço guarda, classificado com as declarações e os fatos do pedido.

Junta ``sides`` (os dois índices, somente leitura), ``store`` e ``match_store`` (o que o espaço guarda), ``match_report`` (se o casamento vale),
``states`` (a classificação, pura) e ``state_report`` (o que a resposta diz). Não grava nada em lugar nenhum: os estados não ficam guardados, são
recalculados a cada leitura a partir do casamento, e por isso nunca ficam para trás de uma declaração nova nem de um casamento refeito.
"""

from __future__ import annotations

from contracts.parity import ROLES, StateRequest
from knowledge.parity import match_report, match_store, sides, state_report, states, store


def read(request: StateRequest) -> dict:
    """O corpo da resposta de ``request``. Falha do arquivo do par sai como ``store.ParityError``."""
    pair = request.pair
    found = [sides.read(pair.knowledge_root, role, pair.project_of(role)) for role in ROLES]
    recorded = store.read(pair.knowledge_root, pair.pair_id)
    stored = match_store.read(pair.knowledge_root, pair.pair_id) if recorded is not None else None
    base = match_report.build(found, recorded, stored, request.limit)
    ready = stored is not None and base["matching"]["state"] == match_report.READY
    classified = states.classify(stored.correspondences, stored.unmatched, request.declarations, request.facts) if ready else None
    return state_report.build(base, classified, request.facts, request.limit)
