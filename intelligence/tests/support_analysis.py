import hashlib
import sqlite3
from collections.abc import Callable, Sequence
from pathlib import Path

from knowledge.analysis.records import Edge, Evidence


def edge(source: str, target: str, kind: str = "imports", confidence: str = "extracted", *, lines: tuple[int, int] | None = None,
         candidates: tuple[str, ...] = ()) -> Edge:
    """``source`` depende de ``target``."""
    found = Evidence(source, lines[0], lines[1], "0" * 16) if lines else None
    return Edge(source, target, kind, confidence, found, tuple(sorted(candidates)[:5]), len(candidates))


def incoming_of(*edges: Edge) -> Callable[[str], Sequence[Edge]]:
    """A pergunta ``quem depende de X`` respondida por uma lista de arestas, no lugar do índice."""
    by_target: dict[str, list[Edge]] = {}
    for item in edges:
        by_target.setdefault(item.target, []).append(item)
    return lambda path: by_target.get(path, ())


def outgoing_of(*edges: Edge) -> Callable[[str], Sequence[Edge]]:
    """A pergunta ``de quem X depende`` respondida por uma lista de arestas, no lugar do índice."""
    by_source: dict[str, list[Edge]] = {}
    for item in edges:
        by_source.setdefault(item.source, []).append(item)
    return lambda path: by_source.get(path, ())


def source(path: str, text: str) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}


def dump(file: Path, ignore: Sequence[str] = ("analysis_results",)) -> dict[str, list]:
    """O conteúdo de cada tabela do índice, menos o cache de resultados: prova que uma consulta não gravou nada além dele."""
    conn = sqlite3.connect(file)
    try:
        names = [name for (name,) in conn.execute("SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name") if name not in ignore]
        return {name: conn.execute(f'SELECT * FROM "{name}" ORDER BY 1, 2').fetchall() for name in names}
    finally:
        conn.close()
