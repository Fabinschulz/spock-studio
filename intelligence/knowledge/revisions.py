"""A leitura da linha do tempo do grafo (``graph_revisions``, ``edge_events`` e ``edge_events_monthly``), gravada por ``knowledge.timeline``.

Nenhum leitor do produto a usa ainda: a ferramenta ``spock_brain_revision`` e a vista de Evolução são fases seguintes, e a forma do que
sai daqui é a que o documento 8 pede delas (revisão atual, diferenças de arestas desde uma revisão, resumo por mês). Como os demais
leitores, consultar nunca grava.
"""

from __future__ import annotations

from collections import Counter

from knowledge import store, timeline

# Um pedido sem teto devolveria todas as arestas do projeto (``since(0)``): a lista sai cortada e ``truncated`` diz que houve corte.
DEFAULT_LIMIT = 1000
_FILE = "file:"


def current(index_root: str, project_id: str) -> dict | None:
    """A última revisão do grafo, ou ``None`` quando o índice não existe ou ainda não registrou nenhuma."""
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return None
    with store.session(path) as conn:
        row = conn.execute(
            "SELECT revision, head, extractors_hash, created_at, nodes, edges FROM graph_revisions ORDER BY revision DESC LIMIT 1"
        ).fetchone()
    return None if row is None else _revision(row)


def since(index_root: str, project_id: str, revision: int, until: int | None = None, limit: int = DEFAULT_LIMIT) -> dict | None:
    """
    O que mudou nas arestas depois da revisão ``revision`` até ``until`` (a atual, se omitida): o resultado líquido, não a sequência. Uma
    aresta que entrou e saiu no intervalo não aparece; uma que saiu e voltou também não. ``revision`` de cada item é a do último evento dela.

    ``complete`` é falso quando o intervalo começa antes da janela de detalhe (``timeline.DETAIL_REVISIONS``): o que o detalhe já não tem
    só existe no resumo mensal (``monthly``), e a lista não tem como estar inteira. Sem índice, ``None``.
    """
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return None
    with store.session(path) as conn:
        latest = conn.execute("SELECT COALESCE(MAX(revision), 0) FROM graph_revisions").fetchone()[0]
        end = latest if until is None else min(until, latest)
        start = max(revision, 0)
        rows = conn.execute(
            "SELECT revision, edge_id, event, kind, source_id, target_key FROM edge_events WHERE revision > ? AND revision <= ? "
            "ORDER BY revision, rowid",
            (start, end),
        ).fetchall()
    first: dict[str, str] = {}
    last: dict[str, tuple] = {}
    for row in rows:
        first.setdefault(row[1], row[2])
        last[row[1]] = row
    # Em uma aresta os eventos se alternam (entrou, saiu, entrou...): se o primeiro e o último são o mesmo, o saldo é esse; se diferem, ela voltou ao que era.
    standing = sorted((row for edge, row in last.items() if first[edge] == row[2]), key=lambda row: (row[0], row[3], row[4], row[5]))
    kinds: dict[str, Counter] = {}
    for row in standing:
        kinds.setdefault(row[3], Counter())[row[2]] += 1
    added = [_item(row) for row in standing if row[2] == timeline.ADDED]
    removed = [_item(row) for row in standing if row[2] == timeline.REMOVED]
    return {
        "from": start,
        "to": end,
        "complete": start >= max(latest - timeline.DETAIL_REVISIONS, 0),
        "added": added[:limit],
        "removed": removed[:limit],
        "addedCount": len(added),
        "removedCount": len(removed),
        "truncated": len(added) > limit or len(removed) > limit,
        "byKind": {kind: {"added": count[timeline.ADDED], "removed": count[timeline.REMOVED]} for kind, count in sorted(kinds.items())},
    }


def monthly(index_root: str, project_id: str) -> list[dict]:
    """
    Quantas arestas de cada tipo entraram e saíram em cada mês (``YYYY-MM``, em UTC): o resumo das revisões que já saíram da janela de
    detalhe somado ao detalhe que ainda está nela, por mês de criação da revisão. Uma aresta que entra e sai no mesmo mês conta nos dois.
    """
    path = store.index_file(index_root, project_id)
    if not path.exists():
        return []
    totals: dict[tuple[str, str], list[int]] = {}
    with store.session(path) as conn:
        summarized = conn.execute("SELECT month, kind, added, removed FROM edge_events_monthly").fetchall()
        detailed = conn.execute(
            "SELECT substr(r.created_at, 1, 7), e.kind, SUM(e.event = 'added'), SUM(e.event = 'removed') "
            "FROM edge_events e JOIN graph_revisions r ON r.revision = e.revision GROUP BY 1, 2"
        ).fetchall()
    for month, kind, added, removed in (*summarized, *detailed):
        entry = totals.setdefault((month, kind), [0, 0])
        entry[0] += added
        entry[1] += removed
    return [{"month": month, "kind": kind, "added": added, "removed": removed} for (month, kind), (added, removed) in sorted(totals.items())]


def _revision(row: tuple) -> dict:
    return {"revision": row[0], "head": row[1], "extractorsHash": row[2], "createdAt": row[3], "nodes": row[4], "edges": row[5]}


def _item(row: tuple) -> dict:
    source = row[4]
    return {
        "revision": row[0],
        "edgeId": row[1],
        "kind": row[3],
        "source": source[len(_FILE):] if source.startswith(_FILE) else source,
        "targetKey": row[5],
    }
