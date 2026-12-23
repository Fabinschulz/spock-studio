"""Em que estado está o índice: a revisão do grafo, as camadas de extração e quantos arquivos elas ainda não reprocessaram, e o que mudou nas arestas desde uma revisão.

A diferença de arestas é a de ``knowledge.revisions`` (o saldo dos eventos, não a sequência); as camadas são as de ``knowledge.extract``. Um arquivo está
**desatualizado** quando a camada da linguagem dele subiu de versão depois que ele foi lido: a mesma conta que ``index.manifest`` faz para pedir o reenvio.
Consultar nunca grava.
"""

from __future__ import annotations

from datetime import UTC, datetime

from contracts.messages import RevisionOptions
from knowledge import revisions, store, timeline
from knowledge.analysis import blind_spots
from knowledge.extract import describe, fingerprint

SCOPE = "timeline_scope"
OUTDATED = "outdated_extractors"
UNKNOWN_REVISION = "unknown_revision"
WINDOW = "timeline_window"

LIMITATIONS = (
    "A diferença é o saldo entre as duas revisões: uma relação que entrou e saiu (ou saiu e voltou) no intervalo não aparece.",
    "Cada relação é o arquivo que depende e a chave que ele procura (targetKey), como o extrator a gravou; a chave não é necessariamente um arquivo que exista.",
    f"O detalhe das arestas vale para as últimas {timeline.DETAIL_REVISIONS} revisões; antes disso só há contagem por mês.",
)


def state(index_root: str, project_id: str, options: RevisionOptions) -> dict:
    """A revisão atual, as camadas e, com ``since``, o que mudou depois dela. Sem índice, a mesma forma vazia com o ponto cego ``not_indexed``."""
    path = store.index_file(index_root, project_id)
    if not path.exists():
        spot = blind_spots.BlindSpot(blind_spots.NOT_INDEXED, "O projeto ainda não foi indexado: não há revisão nem diferença para mostrar.")
        return _shape(None, [], 0, 0, None, None, [], [spot])
    current = revisions.current(index_root, project_id)
    with store.session(path) as conn:
        rows = conn.execute("SELECT language, extractor_fp, indexed_at FROM documents WHERE path NOT LIKE '@%'").fetchall()
    layers, outdated = _layers(rows)
    spots = [blind_spots.BlindSpot(SCOPE, "A linha do tempo só registra relações do mapa: mudança de conteúdo que não cria nem remove relação não aparece, e linguagem sem extrator não tem relação.")]
    if outdated:
        spots.append(blind_spots.BlindSpot(OUTDATED, f"{outdated} arquivo(s) foram lidos por uma versão antiga do extrator da linguagem: as relações deles podem mudar na próxima atualização do índice."))
    changes, months = None, []
    latest = current["revision"] if current else 0
    if options.since is not None and options.since > latest:
        spots.append(blind_spots.BlindSpot(UNKNOWN_REVISION, f"A revisão {options.since} não existe neste índice (a atual é {latest}). Um índice reconstruído recomeça a numeração."))
    elif options.since is not None:
        changes = revisions.since(index_root, project_id, options.since, limit=options.limit)
        if changes and not changes["complete"]:
            months = revisions.monthly(index_root, project_id)
            spots.append(blind_spots.BlindSpot(WINDOW, f"A revisão {options.since} é anterior à janela de detalhe: a lista de arestas está incompleta e o resumo por mês cobre o resto."))
    indexed_at = max((row[2] for row in rows), default=None)
    return _shape(current, layers, len(rows), outdated, indexed_at, changes, months, spots)


def _layers(rows: list[tuple]) -> tuple[list[dict], int]:
    """Cada camada com quantos arquivos das linguagens dela há e quantos estão desatualizados, e o total de desatualizados (um arquivo conta uma vez)."""
    current: dict[str, str] = {}
    documents: dict[str, int] = {}
    outdated: dict[str, int] = {}
    for language, extracted_with, _ in rows:
        if language not in current:
            current[language] = fingerprint(language)
        documents[language] = documents.get(language, 0) + 1
        if extracted_with != current[language]:
            outdated[language] = outdated.get(language, 0) + 1
    layers = [
        {**layer, "documents": sum(documents.get(name, 0) for name in layer["languages"]), "outdated": sum(outdated.get(name, 0) for name in layer["languages"])}
        for layer in describe()
    ]
    read = {name for layer in layers for name in layer["languages"]}
    return layers, sum(count for language, count in outdated.items() if language in read)


def _shape(current: dict | None, layers: list[dict], documents: int, outdated: int, indexed_at: str | None, changes: dict | None, months: list[dict], spots: list) -> dict:
    return {
        "graphRevision": current["revision"] if current else None,
        "generatedAt": datetime.now(UTC).isoformat(timespec="seconds").replace("+00:00", "Z"),
        "current": current,
        "indexedAt": indexed_at,
        "documents": documents,
        "outdated": outdated,
        "layers": layers,
        "changes": changes,
        "monthly": months,
        "blindSpots": [{"kind": spot.kind, "detail": spot.detail, "where": spot.where} for spot in spots],
        "limitations": list(LIMITATIONS),
    }
