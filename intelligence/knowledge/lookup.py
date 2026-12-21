"""Busca no índice para quem está fora do Spock (a IDE pelo MCP). Só lê: não sincroniza nem cria o índice, então devolve o que
o aplicativo indexou da última vez. O motor confere cada caminho contra as regras de conhecimento antes de repassar.
"""

from __future__ import annotations

from contracts.messages import SearchRequest
from knowledge import activity, code_language, graph, index, releases, retrieval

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


def _graph(request: SearchRequest) -> dict:
    root, project = request.knowledge_root, request.project_id
    if request.graph_op == "summary":
        return graph.summary(root, project)
    if request.graph_op == "snapshot":
        return graph.snapshot(root, project, request.graph_paths[0] if request.graph_paths else None)
    if request.graph_op == "series":
        return graph.series(root, project)
    if request.graph_op == "language":
        return index.code_language(root, project) or {}
    if request.graph_op == "depends":
        return {"depends": graph.depends(root, project, list(request.graph_paths))}
    if request.graph_op == "definitions":
        return {"definitions": graph.definitions(root, project, list(request.graph_paths))}
    if request.graph_op == "dependents":
        return {"dependents": graph.users(root, project, list(request.graph_paths))}
    return {"neighbors": {path: graph.neighbors(root, project, path, NEIGHBORS_PER_PATH, request.graph_root or None) for path in request.graph_paths}}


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
