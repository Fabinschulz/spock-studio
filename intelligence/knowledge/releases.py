"""As versões do projeto (tags do git) já indexadas: as mais recentes, ou as que um número nomeia, cada uma com os seus commits.

Só lê o índice; quem lê o git é o motor, na atualização. O formato dos documentos (``@release/<tag>.md`` e ``@activity/<sha>.md``) é do
motor; daqui só importam a linha ``Data: aaaa-mm-dd`` e as arestas ``includes`` que ligam a versão aos commits dela.
"""

from __future__ import annotations

import re

from knowledge import store
from knowledge.activity import _DAY
from knowledge.index import ACTIVITY_PREFIX

RELEASE_PREFIX = "@release/"
INCLUDES = "includes"
MAX_VERSIONS = 5


def history(index_root: str, project_id: str, match: str = "", limit: int = 1, commits: int = 5) -> dict:
    """``hits``: cada versão escolhida, a mais recente primeiro, seguida dos commits dela (``release`` diz de qual). ``total``: quantas versões o índice tem."""
    file = store.index_file(index_root, project_id)
    if not file.exists():
        return {"hits": [], "total": 0}
    with store.session(file) as conn:
        found = []
        for path, digest, at in conn.execute(
            "SELECT path, content_hash, indexed_at FROM documents WHERE substr(path, 1, ?) = ?", (len(RELEASE_PREFIX), RELEASE_PREFIX)
        ):
            body = _body(conn, path)
            day = _DAY.search(body)
            found.append((day.group(1) if day else "", path, digest, at, body))
        found.sort(key=lambda item: (item[0], item[1]), reverse=True)
        chosen = [item for item in found if _names(item[1], match)] if match else found
        hits: list[dict] = []
        for _day, path, digest, at, body in chosen[: max(1, min(limit, MAX_VERSIONS))]:
            hits.append({"filePath": path, "hash": digest, "heading": "", "startLine": 1, "kind": "release", "body": body, "indexedAt": at})
            hits.extend({**commit, "release": path} for commit in _commits(conn, path, commits))
    return {"hits": hits, "total": len(found)}


def _names(path: str, wanted: str) -> bool:
    """``1.2`` nomeia ``v1.2.0`` e ``v1.2.1``; ``v1.1.0`` nomeia só ``v1.1.0``. Sem caixa e sem o ``v`` da frente."""
    tag = _normal(path[len(RELEASE_PREFIX):].removesuffix(".md"))
    wanted = _normal(wanted)
    return bool(wanted) and (tag == wanted or tag.startswith(wanted + "."))


def _normal(value: str) -> str:
    return re.sub(r"^v(?=\d)", "", value.strip().lower())


def _body(conn, path: str) -> str:
    return "\n".join(row[0] for row in conn.execute("SELECT body FROM chunks WHERE path = ? ORDER BY start_line", (path,)))


def _commits(conn, release: str, limit: int) -> list[dict]:
    found = []
    for (source,) in conn.execute("SELECT DISTINCT target_key FROM graph_edges WHERE owner_file = ? AND kind = ?", (release, INCLUDES)):
        document = conn.execute("SELECT content_hash, indexed_at FROM documents WHERE path = ?", (source,)).fetchone()
        if document is None or not source.startswith(ACTIVITY_PREFIX):
            continue
        body = _body(conn, source)
        day = _DAY.search(body)
        found.append((day.group(1) if day else "", source, document[0], document[1], body))
    found.sort(key=lambda item: (item[0], item[1]), reverse=True)
    return [
        {"filePath": source, "hash": digest, "heading": "", "startLine": 1, "kind": "commit", "body": body, "indexedAt": at}
        for _, source, digest, at, body in found[:limit]
    ]
