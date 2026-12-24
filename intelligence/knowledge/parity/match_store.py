"""O casamento guardado no espaço de um par: ler e gravar as correspondências, quem ficou sem par e as contagens.

Vive no mesmo arquivo do espaço (``store``), em tabelas próprias. Não tem invalidação própria: o casamento vale enquanto o espaço vale, e refazer
o espaço (a revisão do grafo de um lado mudou) recria o arquivo e leva o casamento junto. Gravar confere, dentro da mesma transação, que o espaço
ainda guarda as revisões em que o casamento foi calculado: um espaço refeito no meio do cálculo não recebe o resultado de outra revisão. Não
conhece índice, regra de casamento nem resposta.
"""

from __future__ import annotations

import json
import sqlite3
from dataclasses import dataclass

from contracts.parity import LEGACY, MODERN, ROLES
from knowledge import store as index_store
from knowledge.parity import store
from knowledge.parity.store import ParityError, Recorded

_COMPUTED_AT = "computed_at"
_SUMMARY = "summary"


@dataclass(frozen=True)
class Stored:
    computed_at: str
    summary: dict
    correspondences: tuple[dict, ...]
    unmatched: dict[str, tuple[dict, ...]]


def read(root: str, pair_id: str) -> Stored | None:
    """O casamento guardado, ou ``None`` quando o espaço não existe ou nenhum casamento foi calculado nele. Ler nunca altera o arquivo."""
    file = store.space_file(root, pair_id)
    with index_store.guard(file):
        if not file.exists():
            return None
        try:
            conn = sqlite3.connect(f"{file.as_uri()}?mode=ro", uri=True)
            try:
                _versioned(conn)
                meta = dict(conn.execute("SELECT key, value FROM match_meta"))
                if _COMPUTED_AT not in meta:
                    return None
                found = tuple(json.loads(body) for (body,) in conn.execute("SELECT body FROM correspondences ORDER BY position"))
                left = {role: tuple(json.loads(body) for (body,) in conn.execute("SELECT body FROM unmatched WHERE role = ? ORDER BY position", (role,))) for role in ROLES}
                return Stored(meta[_COMPUTED_AT], json.loads(meta[_SUMMARY]), found, left)
            finally:
                conn.close()
        except (sqlite3.Error, OSError, ValueError, KeyError) as ex:
            raise ParityError("espaço indisponível") from ex


def write(root: str, pair_id: str, expected: Recorded, result: dict, computed_at: str) -> Stored:
    """Troca o casamento guardado por ``result`` de uma vez. ``expected`` é o que o espaço guardava quando o cálculo começou."""
    file = store.space_file(root, pair_id)
    with index_store.guard(file):
        try:
            conn = sqlite3.connect(f"{file.as_uri()}?mode=rw", uri=True)
            try:
                _versioned(conn)
                conn.execute("BEGIN IMMEDIATE")
                held = {role: (project, revision) for role, project, revision in conn.execute("SELECT role, project_id, graph_revision FROM space_sides")}
                if held != {role: (expected.side(role).project_id, expected.side(role).graph_revision) for role in ROLES}:
                    raise ParityError("o espaço mudou durante o cálculo")
                for table in ("correspondences", "unmatched", "match_meta"):
                    conn.execute(f"DELETE FROM {table}")
                conn.executemany(
                    "INSERT INTO correspondences(position, id, kind, legacy_capability, modern_capability, body) VALUES (?, ?, ?, ?, ?, ?)",
                    [(at, item["id"], item["kind"], item[LEGACY]["id"], item[MODERN]["id"], _dump(item)) for at, item in enumerate(result["correspondences"])],
                )
                conn.executemany(
                    "INSERT INTO unmatched(role, position, capability, body) VALUES (?, ?, ?, ?)",
                    [(role, at, item["capability"]["id"], _dump(item)) for role in ROLES for at, item in enumerate(result["unmatched"][role])],
                )
                conn.executemany("INSERT INTO match_meta(key, value) VALUES (?, ?)", [(_COMPUTED_AT, computed_at), (_SUMMARY, _dump(result["summary"]))])
                conn.commit()
            finally:
                conn.close()
        except (sqlite3.Error, OSError) as ex:
            raise ParityError("espaço indisponível") from ex
    return Stored(computed_at, result["summary"], tuple(result["correspondences"]), {role: tuple(result["unmatched"][role]) for role in ROLES})


def _versioned(conn: sqlite3.Connection) -> None:
    if conn.execute("PRAGMA user_version").fetchone()[0] != store.SCHEMA_VERSION:
        raise ParityError("espaço de outra versão")


def _dump(value: dict) -> str:
    return json.dumps(value, separators=(",", ":"), ensure_ascii=False)
