"""Busca no índice para quem está fora do Spock (a IDE pelo MCP). Só lê: não sincroniza nem cria o índice, então devolve o que
o aplicativo indexou da última vez. O motor confere cada caminho contra as regras de conhecimento antes de repassar.
"""

from __future__ import annotations

from collections.abc import Callable

from contracts.messages import (
    AttentionOptions,
    BetweenOptions,
    BoundariesOptions,
    CapabilitiesOptions,
    EntryPointsOptions,
    EntryReachOptions,
    ReachOptions,
    RevisionOptions,
    SearchRequest,
)
from knowledge import activity, code_language, graph, index, index_state, releases, retrieval
from knowledge.analysis import between, boundaries, capabilities, composition, cycle_membership, entry_points, entry_reach, reach, survey

SEARCH_ACK = "ai.knowledge.search.ack.v1"
NEIGHBORS_PER_PATH = 60


def lookup(request: SearchRequest) -> dict:
    if request.graph_op:
        return {
            "schema": SEARCH_ACK,
            "indexed": bool(index.manifest(request.knowledge_root, request.project_id)),
            "hits": [],
            "graph": _graph(request),
        }
    if request.releases:
        # "O que mudou na última versão": as tags do git indexadas e os commits de cada uma, lidos do índice (nunca do git).
        found = releases.history(request.knowledge_root, request.project_id, request.release_match, request.limit, request.release_commits)
        return {
            "schema": SEARCH_ACK,
            "indexed": bool(index.manifest(request.knowledge_root, request.project_id)),
            "hits": found["hits"],
            "versionsTotal": found["total"],
        }
    if request.touching:
        # "Por que este arquivo mudou": os commits que o tocaram, lidos do índice (nunca do git).
        return {
            "schema": SEARCH_ACK,
            "indexed": bool(index.manifest(request.knowledge_root, request.project_id)),
            "hits": activity.history(request.knowledge_root, request.project_id, request.touching, request.limit),
        }
    if request.around:
        # "O que liga este módulo ao resto": o mapa estrutural, lido do índice.
        return {
            "schema": SEARCH_ACK,
            "indexed": bool(index.manifest(request.knowledge_root, request.project_id)),
            "hits": [],
            **graph.around(request.knowledge_root, request.project_id, request.around),
        }
    scope = request.scope
    pool = retrieval.pool_for(scope.areas, scope.only) if scope else None
    hits, trace = retrieval.search_traced(request.knowledge_root, request.project_id, request.query, request.limit, request.technologies, pool=pool)
    bodies = index.chunk_bodies(request.knowledge_root, request.project_id, [hit["chunkId"] for hit in hits])
    stamps = index.indexed_at(request.knowledge_root, request.project_id, [hit["filePath"] for hit in hits])
    reply = {
        "schema": SEARCH_ACK,
        "indexed": bool(index.manifest(request.knowledge_root, request.project_id)),
        "hits": [_hit(hit, bodies.get(hit["chunkId"], ""), stamps.get(hit["filePath"])) for hit in hits],
    }
    if reply["indexed"]:
        # Só a busca por texto tem rastro, e só quando houve onde buscar: ``trace.results`` segue a ordem de ``hits``. Sem índice,
        # não houve busca para explicar.
        reply["trace"] = trace
        reply["language"] = _language(request)
        if scope:
            reply["areaCounts"] = {
                "window": retrieval.COUNT_WINDOW,
                "areas": retrieval.area_counts(request.knowledge_root, request.project_id, request.query, scope.areas, request.technologies),
            }
    return reply


def _language(request: SearchRequest) -> dict:
    """O idioma do código e o da pergunta, para quem busca saber quando perguntou no idioma errado. Nunca muda a busca."""
    estimate = index.code_language(request.knowledge_root, request.project_id) or {}
    code = estimate.get("language")
    return {"code": code, "query": code_language.detect_text(request.query), "mismatch": code_language.mismatch(code, request.query)}


def _neighbors(request: SearchRequest) -> dict:
    root, project = request.knowledge_root, request.project_id
    return {"neighbors": {path: graph.neighbors(root, project, path, NEIGHBORS_PER_PATH, request.graph_root or None) for path in request.graph_paths}}


def _reach(request: SearchRequest) -> dict:
    return {"reach": reach.reach(request.knowledge_root, request.project_id, request.graph_paths, request.graph_reach or ReachOptions(), request.graph_root)}


def _between(request: SearchRequest) -> dict:
    source, target = request.graph_paths
    return {"between": between.between(request.knowledge_root, request.project_id, source, target, request.graph_between or BetweenOptions(), request.graph_root)}


def _cycles(request: SearchRequest) -> dict:
    return {"cycles": cycle_membership.through(request.knowledge_root, request.project_id, request.graph_paths)}


def _attention(request: SearchRequest) -> dict:
    return {"attention": survey.attend(request.knowledge_root, request.project_id, request.graph_paths, request.graph_attention or AttentionOptions())}


def _boundaries(request: SearchRequest) -> dict:
    return {"boundaries": boundaries.boundaries(request.knowledge_root, request.project_id, request.graph_boundaries or BoundariesOptions())}


def _composition(request: SearchRequest) -> dict:
    return {"composition": composition.composition(request.knowledge_root, request.project_id)}


def _revision(request: SearchRequest) -> dict:
    return {"revision": index_state.state(request.knowledge_root, request.project_id, request.graph_revision or RevisionOptions())}


def _entry_points(request: SearchRequest) -> dict:
    options = request.graph_entry_points or EntryPointsOptions()
    return {"entryPoints": entry_points.entry_points(request.knowledge_root, request.project_id, request.graph_paths, options.limit, request.graph_root)}


def _capabilities(request: SearchRequest) -> dict:
    options = request.graph_capabilities or CapabilitiesOptions()
    return {"capabilities": capabilities.capabilities(request.knowledge_root, request.project_id, request.graph_paths, options, request.graph_root)}


def _entry_reach(request: SearchRequest) -> dict:
    options = request.graph_entry_reach or EntryReachOptions()
    return {"entryReach": entry_reach.entry_reach(request.knowledge_root, request.project_id, request.graph_paths, options.limit, request.graph_root)}


# Uma pergunta ao mapa é uma entrada desta tabela: uma operação nova (``GRAPH_OPS`` no contrato) acrescenta uma linha, sem mexer nas outras.
_GRAPH_OPERATIONS: dict[str, Callable[[SearchRequest], dict]] = {
    "summary": lambda request: graph.summary(request.knowledge_root, request.project_id),
    "snapshot": lambda request: graph.snapshot(request.knowledge_root, request.project_id, request.graph_paths[0] if request.graph_paths else None),
    "series": lambda request: graph.series(request.knowledge_root, request.project_id),
    "language": lambda request: index.code_language(request.knowledge_root, request.project_id) or {},
    "depends": lambda request: {"depends": graph.depends(request.knowledge_root, request.project_id, list(request.graph_paths))},
    "definitions": lambda request: {"definitions": graph.definitions(request.knowledge_root, request.project_id, list(request.graph_paths))},
    "dependents": lambda request: {"dependents": graph.users(request.knowledge_root, request.project_id, list(request.graph_paths))},
    "reach": _reach,
    "attention": _attention,
    "boundaries": _boundaries,
    "between": _between,
    "cycles": _cycles,
    "composition": _composition,
    "revision": _revision,
    "entryPoints": _entry_points,
    "capabilities": _capabilities,
    "entryReach": _entry_reach,
    "neighbors": _neighbors,
}


def _graph(request: SearchRequest) -> dict:
    return _GRAPH_OPERATIONS[request.graph_op](request)


def _hit(hit: dict, body: str, indexed_at: str | None) -> dict:
    return {
        "filePath": hit["filePath"],
        "hash": hit["hash"],
        "heading": hit["heading"],
        "startLine": hit["startLine"],
        "kind": hit["kind"],
        "body": body,
        "indexedAt": indexed_at,
        # Só a busca por texto tem nota e canal: a nota só se compara com as outras da mesma resposta.
        "score": hit.get("score"),
        "channel": hit.get("retriever"),
    }
