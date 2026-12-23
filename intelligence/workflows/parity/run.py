"""O pedido ``ai.parity.start.v1`` respondido com o ``ai.parity.ack.v1``: o estado do espaço de comparação de um par de projetos.

Não é um grafo de etapas: são leituras do motor, sem modelo, sem pausa e sem evento no caminho. A resposta sai como a última linha do NDJSON
porque é o molde dos fluxos de leitura (o ``ai.impact.ack.v1``) e porque o casamento, que vem depois, pode passar do tempo de uma resposta simples.
Pedido fora do contrato volta recusado; falha no arquivo do par volta como falha dita, nunca como erro do servidor.
"""

from __future__ import annotations

from collections.abc import Iterator

from contracts.messages import ContractError
from contracts.parity import ACK_SCHEMA, PAIR_ID, PARITY_ID, ParityRequest, parse_parity
from infrastructure.events import now
from knowledge.parity import space, store

STORE_UNAVAILABLE = "PARITY_STORE_UNAVAILABLE"

__all__ = ["run_parity"]


def run_parity(payload: dict) -> Iterator[dict]:
    try:
        request = parse_parity(payload)
    except ContractError as ex:
        yield _rejected(payload, str(ex))
        return
    at = now()
    try:
        body = space.run(request, at)
    except store.ParityError:
        yield {**_head(request), "status": "failed", "failure": STORE_UNAVAILABLE, "generatedAt": at}
        return
    yield {**_head(request), "status": "completed_with_limitations" if body["limitations"] else "completed", "generatedAt": at, **body}


def _head(request: ParityRequest) -> dict:
    return {"schema": ACK_SCHEMA, "parityId": request.parity_id, "pairId": request.pair_id, "action": request.action}


def _rejected(payload: object, reason: str) -> dict:
    body = payload if isinstance(payload, dict) else {}
    return {
        "schema": ACK_SCHEMA, "parityId": _known(body.get("parityId"), PARITY_ID), "pairId": _known(body.get("pairId"), PAIR_ID),
        "status": "rejected", "failure": "CONTRACT_INVALID", "field": reason,
    }


def _known(value: object, pattern) -> str:
    return value if isinstance(value, str) and pattern.match(value) else ""
