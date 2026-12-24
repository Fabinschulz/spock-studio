"""O pedido ``ai.parity.state.start.v1`` respondido com o ``ai.parity.state.ack.v1``: os estados de paridade de um par e o relatório deles.

Como o do casamento (``match``), não é um grafo de etapas: são leituras e um cálculo puro, sem modelo, sem pausa e sem evento no caminho. Só lê:
quem calcula o casamento é o fluxo dele, e quem guarda a declaração da pessoa é o motor, que a manda no pedido. Pedido fora do contrato volta
recusado; falha no arquivo do par volta como falha dita, nunca como erro do servidor.
"""

from __future__ import annotations

from collections.abc import Iterator

from contracts.messages import ContractError
from contracts.parity import PAIR_ID, PARITY_ID, STATE_ACK_SCHEMA, StateRequest, parse_state
from infrastructure.events import now
from knowledge.parity import state_reading, store

STORE_UNAVAILABLE = "PARITY_STORE_UNAVAILABLE"

__all__ = ["run_parity_state"]


def run_parity_state(payload: dict) -> Iterator[dict]:
    try:
        request = parse_state(payload)
    except ContractError as ex:
        yield _rejected(payload, str(ex))
        return
    at = now()
    try:
        body = state_reading.read(request)
    except store.ParityError:
        yield {**_head(request), "status": "failed", "failure": STORE_UNAVAILABLE, "generatedAt": at}
        return
    yield {**_head(request), "status": "completed_with_limitations" if body["limitations"] else "completed", "generatedAt": at, **body}


def _head(request: StateRequest) -> dict:
    return {"schema": STATE_ACK_SCHEMA, "parityId": request.pair.parity_id, "pairId": request.pair.pair_id, "action": request.pair.action}


def _rejected(payload: object, reason: str) -> dict:
    body = payload if isinstance(payload, dict) else {}
    return {
        "schema": STATE_ACK_SCHEMA, "parityId": _known(body.get("parityId"), PARITY_ID), "pairId": _known(body.get("pairId"), PAIR_ID),
        "status": "rejected", "failure": "CONTRACT_INVALID", "field": reason,
    }


def _known(value: object, pattern) -> str:
    return value if isinstance(value, str) and pattern.match(value) else ""
