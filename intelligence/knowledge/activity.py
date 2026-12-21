"""Os commits do histórico do git, já indexados: quais mexeram num arquivo. Só lê o índice; quem lê o git é o motor, na atualização.

O formato do documento (``@activity/<sha>.md``) é do motor. Daqui só importa a linha ``Data: aaaa-mm-dd``, que ordena os commits.
"""

from __future__ import annotations

import re

from knowledge import store
from knowledge.index import ACTIVITY_PREFIX, TOUCHES

_DAY = re.compile(r"^Data: (\d{4}-\d{2}-\d{2}(?:T\d{2}:\d{2}:\d{2}Z)?)$", re.MULTILINE)
MAX_COMMITS = 50


def day_of(body: str) -> str | None:
    """O dia (``aaaa-mm-dd``, com a hora quando o motor a grava) que o documento de um commit declara, ou ``None`` quando não há a linha ``Data:``."""
    found = _DAY.search(body)
    return found.group(1) if found else None


def history(index_root: str, project_id: str, path: str, limit: int = 5) -> list[dict]:
    """Os commits que tocaram ``path``, do mais recente para o mais antigo. Cada um sai com o documento inteiro como corpo."""
    file = store.index_file(index_root, project_id)
    if not path or not file.exists():
        return []
    with store.session(file) as conn:
        sources = [row[0] for row in conn.execute("SELECT DISTINCT owner_file FROM graph_edges WHERE kind = ? AND target_key = ?", (TOUCHES, path))]
        found = []
        for source in sources:
            document = conn.execute("SELECT content_hash, indexed_at FROM documents WHERE path = ?", (source,)).fetchone()
            if document is None or not source.startswith(ACTIVITY_PREFIX):
                continue
            body = "\n".join(row[0] for row in conn.execute("SELECT body FROM chunks WHERE path = ? ORDER BY start_line", (source,)))
            found.append((day_of(body) or "", source, document[0], document[1], body))
    found.sort(key=lambda item: (item[0], item[1]), reverse=True)
    return [
        {"filePath": source, "hash": digest, "heading": "", "startLine": 1, "kind": "commit", "body": body, "indexedAt": at}
        for _, source, digest, at, body in found[: max(1, min(limit, MAX_COMMITS))]
    ]
