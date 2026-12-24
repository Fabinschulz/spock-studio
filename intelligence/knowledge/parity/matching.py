"""As duas operações do casamento de um par: ler o que o espaço guarda e calcular.

Junta ``sides`` (os dois índices, somente leitura), ``space`` (abrir o espaço), ``signals`` e ``matcher`` (o cálculo, puro), ``match_store`` (o que
fica guardado) e ``match_report`` (o que a resposta diz). ``read`` não grava nada em lugar nenhum. ``run`` grava só no arquivo do par: abre o
espaço (ou o refaz, se a revisão do grafo de um lado mudou), calcula e guarda. Um casamento já guardado para as revisões lidas e para as regras
de hoje não é refeito: a resposta é a que está guardada.
"""

from __future__ import annotations

from contracts.parity import ROLES, RUN, MatchRequest
from knowledge.parity import match_report, match_store, matcher, report, sides, signals, space, store


def run(request: MatchRequest, at: str) -> dict:
    """O corpo da resposta de ``request``; ``at`` é a hora que fica guardada quando algo é gravado. Falha do arquivo do par sai como ``store.ParityError``."""
    pair = request.pair
    read = [sides.read(pair.knowledge_root, role, pair.project_of(role)) for role in ROLES]
    if pair.action != RUN:
        recorded = store.read(pair.knowledge_root, pair.pair_id)
        stored = match_store.read(pair.knowledge_root, pair.pair_id) if recorded is not None else None
        return match_report.build(read, recorded, stored, request.limit)
    recorded, space_change, refused = space.ensure(pair, read, at)
    previous = match_store.read(pair.knowledge_root, pair.pair_id) if recorded is not None else None
    if refused or recorded is None:
        return match_report.build(read, recorded, previous, request.limit, space_change, refused=True)
    if previous is not None and previous.summary["rules"] == matcher.RULES:
        return match_report.build(read, recorded, previous, request.limit, space_change)
    surveys = [sides.survey(pair.knowledge_root, side) for side in read]
    if any(found is None for found in surveys):
        return match_report.build(read, recorded, None, request.limit, space_change, index_changed=True)
    legacy, modern = (signals.read(role, found) for role, found in zip(ROLES, surveys, strict=True))
    stored = match_store.write(pair.knowledge_root, pair.pair_id, recorded, matcher.match(legacy, modern), at)
    # Um espaço refeito já valia para outra revisão: o que se guarda agora entra no lugar do que ele tinha.
    change = match_report.RECOMPUTED if previous is not None or space_change == report.REBUILT else match_report.COMPUTED
    return match_report.build(read, recorded, stored, request.limit, space_change, change)
