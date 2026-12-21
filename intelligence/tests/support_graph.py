import sqlite3


def expanded_edges(conn: sqlite3.Connection) -> list[tuple[str, str, str]]:
    """(origem, tipo, chave) de cada aresta gravada em ``graph_edges``, repetida tantas vezes quanto o peso dela, em ordem."""
    return sorted(
        (source, kind, target)
        for source, kind, target, weight in conn.execute("SELECT owner_file, kind, target_key, weight FROM graph_edges")
        for _ in range(weight)
    )
