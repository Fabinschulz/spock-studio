"""A gravação da linha do tempo do grafo: uma revisão por ``sync`` que mudou o grafo, os eventos de aresta dessa revisão e a retenção.

O ``Recorder`` vive durante um ``sync`` e usa a transação que ele já abriu. A diferença é calculada por arquivo, na hora em que as
linhas dele são regravadas (``graph_rows.write``) ou apagadas (``removed``): compara os ids antigos com os novos e grava só o que entrou
e o que saiu. O id da aresta não inclui posição nem extrator, então uma aresta que só muda de lugar ou de versão de extrator não é
evento. A leitura está em ``knowledge.revisions``; o desenho e a retenção, em ``04_KNOWLEDGE_GRAPH_SPEC.md`` (seção 6).
"""

from __future__ import annotations

import sqlite3
from dataclasses import dataclass, field
from datetime import datetime, timezone

# Os commits do histórico do git (``index.ACTIVITY_PREFIX``) entram no grafo como ``touches``, mas não são arquitetura: cada commit novo
# seria uma revisão e gastaria a janela de detalhe com o que o git já guarda. Ficam fora da linha do tempo.
UNTRACKED_PREFIX = "@activity/"
# A janela de detalhe (DD-PBI-4): as revisões mais antigas viram resumo mensal.
DETAIL_REVISIONS = 200
ADDED = "added"
REMOVED = "removed"


@dataclass
class Previous:
    """As linhas que um arquivo possuía antes de ser regravado ou apagado: ``id -> (primeira revisão, última, tipo, origem, chave)``."""

    edges: dict[str, tuple[int, int, str, str, str]] = field(default_factory=dict)
    nodes: dict[str, tuple[int, int]] = field(default_factory=dict)


def previous_of(conn: sqlite3.Connection, path: str) -> Previous:
    return Previous(
        {row[0]: row[1:] for row in conn.execute(
            "SELECT id, first_revision, last_revision, kind, source_id, target_key FROM graph_edges WHERE owner_file = ?", (path,)
        )},
        {row[0]: row[1:] for row in conn.execute("SELECT id, first_revision, last_revision FROM nodes WHERE file = ?", (path,))},
    )


def tracked(path: str) -> bool:
    return not path.startswith(UNTRACKED_PREFIX)


class Recorder:
    """
    A revisão só nasce quando o primeiro arquivo muda o grafo (ids de aresta ou de nó diferentes dos que ele tinha): um ``sync`` em que
    nada mudou, ou em que cada arquivo foi regravado com as mesmas arestas, não cria revisão e não grava linha alguma. Os arquivos
    de um mesmo ``sync`` dividem a mesma revisão.
    """

    def __init__(self, conn: sqlite3.Connection, now: datetime | None = None) -> None:
        self._conn = conn
        self._now = now
        self._revision: int | None = None
        self._latest: int | None = None

    def checkpoint(self) -> int | None:
        """Para o ``sync`` desfazer a revisão que um documento recusado pelo banco chegou a abrir (o ``ROLLBACK TO`` desfaz as linhas)."""
        return self._revision

    def restore(self, mark: int | None) -> None:
        self._revision = mark

    def latest(self) -> int:
        """A última revisão que existe: o carimbo das linhas que a linha do tempo não acompanha."""
        if self._revision is not None:
            return self._revision
        if self._latest is None:
            self._latest = self._conn.execute("SELECT COALESCE(MAX(revision), 0) FROM graph_revisions").fetchone()[0]
        return self._latest

    def settle(self, path: str, previous: Previous, nodes: set[str], edges: dict[str, tuple[str, str, str]]) -> int | None:
        """
        Compara o que o arquivo vai ter com o que tinha. Devolve a revisão com que carimbar as linhas dele, ou ``None`` quando nada mudou
        (as linhas regravadas guardam os carimbos de antes). ``edges`` é ``id -> (tipo, origem, chave)``.
        """
        if not tracked(path):
            return self.latest()
        added = [edge for edge in edges if edge not in previous.edges]
        removed = [edge for edge in previous.edges if edge not in edges]
        if not added and not removed and nodes == previous.nodes.keys():
            return None
        revision = self._open()
        self._conn.executemany(
            "INSERT INTO edge_events(revision, edge_id, event, kind, source_id, target_key) VALUES (?, ?, ?, ?, ?, ?)",
            [(revision, edge, ADDED, *edges[edge]) for edge in added] + [(revision, edge, REMOVED, *previous.edges[edge][2:]) for edge in removed],
        )
        return revision

    def removed(self, path: str, previous: Previous) -> None:
        if tracked(path) and (previous.edges or previous.nodes):
            revision = self._open()
            self._conn.executemany(
                "INSERT INTO edge_events(revision, edge_id, event, kind, source_id, target_key) VALUES (?, ?, ?, ?, ?, ?)",
                [(revision, edge, REMOVED, *old[2:]) for edge, old in previous.edges.items()],
            )

    def finish(self, head: str, extractors_hash: str) -> int | None:
        """Grava a revisão, se houve, e poda o detalhe velho. Devolve o número da revisão criada."""
        if self._revision is None:
            return None
        now = self._now or datetime.now(timezone.utc)
        nodes = self._conn.execute(
            "SELECT COUNT(*) FROM nodes WHERE substr(file, 1, ?) <> ?", (len(UNTRACKED_PREFIX), UNTRACKED_PREFIX)
        ).fetchone()[0]
        edges = self._conn.execute(
            "SELECT COUNT(*) FROM graph_edges WHERE substr(owner_file, 1, ?) <> ?", (len(UNTRACKED_PREFIX), UNTRACKED_PREFIX)
        ).fetchone()[0]
        self._conn.execute(
            "INSERT INTO graph_revisions(revision, head, extractors_hash, created_at, nodes, edges) VALUES (?, ?, ?, ?, ?, ?)",
            (self._revision, head, extractors_hash, now.astimezone(timezone.utc).isoformat(timespec="seconds"), nodes, edges),
        )
        prune(self._conn, self._revision)
        return self._revision

    def _open(self) -> int:
        if self._revision is None:
            self._revision = self.latest() + 1
        return self._revision


def prune(conn: sqlite3.Connection, revision: int) -> None:
    """
    Os eventos de revisões com mais de ``DETAIL_REVISIONS`` de idade viram contagem por mês e tipo e são apagados, na mesma transação
    que gravou a revisão nova: ou a contagem entra e o detalhe sai, ou nada muda. Repetir não soma de novo, porque o detalhe já saiu.
    A linha de ``graph_revisions`` fica (é uma por revisão): é ela que dá o mês do evento resumido.
    """
    cutoff = revision - DETAIL_REVISIONS
    if cutoff < 1:
        return
    rows = conn.execute(
        "SELECT substr(r.created_at, 1, 7), e.kind, SUM(e.event = 'added'), SUM(e.event = 'removed') "
        "FROM edge_events e JOIN graph_revisions r ON r.revision = e.revision WHERE e.revision <= ? GROUP BY 1, 2",
        (cutoff,),
    ).fetchall()
    if not rows:
        return
    conn.executemany(
        "INSERT INTO edge_events_monthly(month, kind, added, removed) VALUES (?, ?, ?, ?) "
        "ON CONFLICT(month, kind) DO UPDATE SET added = added + excluded.added, removed = removed + excluded.removed",
        rows,
    )
    conn.execute("DELETE FROM edge_events WHERE revision <= ?", (cutoff,))
