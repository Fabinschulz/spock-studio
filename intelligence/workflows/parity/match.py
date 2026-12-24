"""O pedido ``ai.parity.match.start.v1`` respondido com o ``ai.parity.match.ack.v1``: o casamento determinístico de um par de projetos.

Como o do espaço (``run``), não é um grafo de etapas: são leituras do motor e um cálculo puro, sem modelo, sem pausa e sem evento no caminho. A
resposta sai como a última linha do NDJSON, no molde dos fluxos de leitura. Pedido fora do contrato volta recusado; falha no arquivo do par volta
como falha dita, nunca como erro do servidor.
"""

from __future__ import annotations

from collections.abc import Iterator

from contracts.messages import ContractError
from contracts.parity import MATCH_ACK_SCHEMA, PAIR_ID, PARITY_ID, MatchRequest, parse_match
from infrastructure.events import now
from knowledge.parity import matching, store

STORE_UNAVAILABLE = "PARITY_STORE_UNAVAILABLE"

__all__ = ["run_parity_match"]


def run_parity_match(payload: dict) -> Iterator[dict]:
    try:
        request = parse_match(payload)
    except ContractError as ex:
        yield _rejected(payload, str(ex))
        return
    at = now()
    try:
        body = matching.run(request, at)
    except store.ParityError:
        yield {**_head(request), "status": "failed", "failure": STORE_UNAVAILABLE, "generatedAt": at}
        return
    yield {**_head(request), "status": "completed_with_limitations" if body["limitations"] else "completed", "generatedAt": at, **body}


def _head(request: MatchRequest) -> dict:
    return {"schema": MATCH_ACK_SCHEMA, "parityId": request.pair.parity_id, "pairId": request.pair.pair_id, "action": request.pair.action}


def _rejected(payload: object, reason: str) -> dict:
    body = payload if isinstance(payload, dict) else {}
    return {
        "schema": MATCH_ACK_SCHEMA, "parityId": _known(body.get("parityId"), PARITY_ID), "pairId": _known(body.get("pairId"), PAIR_ID),
        "status": "rejected", "failure": "CONTRACT_INVALID", "field": reason,
    }


def _known(value: object, pattern) -> str:
    return value if isinstance(value, str) and pattern.match(value) else ""
