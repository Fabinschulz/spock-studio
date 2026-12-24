"""As três operações do espaço de comparação de um par: dizer o estado, abrir e apagar.

Junta ``sides`` (os dois índices, somente leitura), ``store`` (o arquivo do par) e ``report`` (o que a resposta diz). ``status`` não grava nada em
lugar nenhum. ``open`` grava só no arquivo do par: cria o espaço com a revisão do grafo de cada lado e, se ele ficou desatualizado ou ilegível,
refaz do zero, porque o que foi comparado numa revisão não vale na seguinte. ``drop`` apaga o arquivo do par sem abrir índice nenhum.
"""

from __future__ import annotations

from contracts.parity import DROP, OPEN, ROLES, ParityRequest
from knowledge.parity import report, sides, store


def run(request: ParityRequest, at: str) -> dict:
    """O corpo da resposta de ``request``; ``at`` é a hora que o espaço guarda quando é gravado. Falha do arquivo do par sai como ``store.ParityError``."""
    if request.action == DROP:
        return _drop(request)
    read = [sides.read(request.knowledge_root, role, request.project_of(role)) for role in ROLES]
    return _open(request, read, at) if request.action == OPEN else report.build(read, store.read(request.knowledge_root, request.pair_id))


def _open(request: ParityRequest, read: list[sides.Side], at: str) -> dict:
    recorded, change, refused = ensure(request, read, at)
    return report.build(read, recorded, change, refused)


def ensure(request: ParityRequest, read: list[sides.Side], at: str) -> tuple[store.Recorded | None, str, bool]:
    """Deixa o espaço do par aberto nas revisões lidas e diz o que ele guarda, o que mudou e se abrir foi recusado (um lado sem índice comparável)."""
    recorded, legible = _recorded(request)
    if not all(side.comparable for side in read):
        return recorded, report.NONE, True
    if recorded is not None and legible and not report.stale_sides(read, recorded):
        return recorded, report.NONE, False
    legacy, modern = (store.RecordedSide(side.project_id, side.graph_revision) for side in read)
    fresh = store.create(request.knowledge_root, request.pair_id, legacy, modern, at)
    return fresh, report.CREATED if recorded is None and legible else report.REBUILT, False


def _recorded(request: ParityRequest) -> tuple[store.Recorded | None, bool]:
    """O que o espaço guarda e se o arquivo pôde ser lido: um arquivo ilegível não impede abrir, só obriga a refazer."""
    try:
        return store.read(request.knowledge_root, request.pair_id), True
    except store.ParityError:
        return None, False


def _drop(request: ParityRequest) -> dict:
    existed = store.drop(request.knowledge_root, request.pair_id)
    untouched = [sides.skipped(role, request.project_of(role)) for role in ROLES]
    return report.build(untouched, None, report.DROPPED if existed else report.NONE)
