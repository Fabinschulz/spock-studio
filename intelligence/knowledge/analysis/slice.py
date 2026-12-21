"""A fatia do grafo que uma análise pede: quem depende de cada arquivo, lido do SQLite e entregue como registros imutáveis.

É o único módulo de ``analysis`` que lê o banco (``graph_edges``, ``edge_evidence``, ``documents`` e ``graph_revisions``, pela sessão de
``knowledge.store``): os outros trabalham sobre o que daqui sai. A ligação do alvo (``cs:``, ``ts:``, ``py:``, ``dart:``, ``jvm:``, ``name:``,
``path:``) é a de ``knowledge.graph`` e não se repete aqui: o que ``users`` e ``neighbors`` ligam, a fatia liga igual.

A fatia lê **por demanda**: pedir quem depende de um arquivo custa uma consulta e fica guardado, de modo que uma travessia só paga pelos arquivos
que de fato visita. Ler por demanda, e não a profundidade inteira de uma vez, é o que impede um concentrador (um tipo usado pelo projeto todo) de
puxar milhares de arquivos que o teto da travessia vai descartar. Não grava nada.
"""

from __future__ import annotations

import sqlite3
from collections.abc import Iterator
from contextlib import contextmanager

from knowledge import graph, graph_rows, store
from knowledge.analysis.records import Edge, Evidence, FileFacts
from knowledge.structure import MAPPED_LANGUAGES

# O limite de variáveis de uma consulta do SQLite é 999; as listas daqui são menores, e o lote só garante que um teto novo não o quebre.
_BATCH = 300
# Uma chave ambígua mostra os primeiros candidatos e o total, como ``graph.neighbors``.
MAX_CANDIDATES = graph.MAX_CANDIDATES
# A pasta do projeto ``@...`` guarda documentos do motor (commits, execuções), não arquivos.
_ENGINE_PREFIX = "@"


class Slice:
    """Quem depende de cada arquivo, lido do índice a cada pergunta nova e guardado. Fecha com a sessão de ``open_slice``."""

    def __init__(self, conn: sqlite3.Connection) -> None:
        self._conn = conn
        self._incoming: dict[str, tuple[Edge, ...]] = {}
        self._cut: set[str] = set()

    @property
    def revision(self) -> int | None:
        """A revisão do grafo em que a fatia foi lida (a mais recente), ou ``None`` quando o índice ainda não registrou nenhuma."""
        return self._conn.execute("SELECT MAX(revision) FROM graph_revisions").fetchone()[0]

    @property
    def size(self) -> tuple[int, int]:
        """O que a fatia já leu: quantos arquivos teve a pergunta de quem depende deles e quantas arestas isso trouxe."""
        return len(self._incoming), sum(len(edges) for edges in self._incoming.values())

    @property
    def cut(self) -> tuple[str, ...]:
        """Os arquivos já lidos cujos dependentes o índice cortou em ``graph.MAX_INCOMING``: a lista deles é a dos primeiros, não a inteira."""
        return tuple(sorted(self._cut))

    def incoming(self, path: str) -> tuple[Edge, ...]:
        """Quem depende de ``path``, por caminho, com a classe e a evidência de cada relação. Uma segunda pergunta pelo mesmo arquivo não volta ao banco."""
        if path not in self._incoming:
            found = graph.incoming(self._conn, path)
            evidence = self._evidence(found)
            self._incoming[path] = tuple(self._edge(path, item, evidence) for item in found)
            if self._incoming[path] and graph.incoming_cut(self._conn, path):
                self._cut.add(path)
        return self._incoming[path]

    def facts(self, paths: list[str]) -> dict[str, FileFacts]:
        """O estado de leitura de cada arquivo, na ordem pedida: os que o índice não conhece saem ``notIndexed``."""
        wanted = list(dict.fromkeys(paths))
        rows: dict[str, tuple[str, int]] = {}
        for start in range(0, len(wanted), _BATCH):
            batch = wanted[start : start + _BATCH]
            marks = ",".join("?" * len(batch))
            for path, language, dropped in self._conn.execute(f"SELECT path, language, edges_dropped FROM documents WHERE path IN ({marks})", batch):
                rows[path] = (language, dropped)
        return {path: self._facts(path, rows.get(path)) for path in wanted}

    def unmapped_languages(self) -> dict[str, int]:
        """Quantos arquivos do projeto estão em linguagem de código que nenhum extrator lê: quem depende de um arquivo assim nunca aparece."""
        found: dict[str, int] = {}
        for (path,) in self._conn.execute("SELECT path FROM documents WHERE language = 'text' AND path NOT LIKE ?", (_ENGINE_PREFIX + "%",)):
            name = graph.unmapped_name(path, "text")
            if name:
                found[name] = found.get(name, 0) + 1
        return found

    def dropped(self) -> tuple[int, int]:
        """Quantos arquivos do projeto tiveram arestas cortadas pelo extrator (``MAX_EDGES``) e quantas arestas foram no total."""
        files, edges = self._conn.execute(
            "SELECT COUNT(*), COALESCE(SUM(edges_dropped), 0) FROM documents WHERE edges_dropped > 0 AND path NOT LIKE ?", (_ENGINE_PREFIX + "%",)
        ).fetchone()
        return files, edges

    def _evidence(self, found: list[graph.Dependent]) -> dict[str, Evidence]:
        ids = {graph_rows.edge_id(item.note.kind, graph_rows.file_id(item.path), item.note.key): item.path for item in found if item.note.key}
        result: dict[str, Evidence] = {}
        keys = list(ids)
        for start in range(0, len(keys), _BATCH):
            batch = keys[start : start + _BATCH]
            marks = ",".join("?" * len(batch))
            rows = self._conn.execute(
                f"SELECT edge_id, start_line, end_line, snippet_hash FROM edge_evidence WHERE edge_id IN ({marks}) ORDER BY edge_id, start_line", batch
            )
            for edge, first, last, digest in rows:
                result.setdefault(edge, Evidence(ids[edge], first, last, digest))
        return result

    @staticmethod
    def _edge(target: str, item: graph.Dependent, evidence: dict[str, Evidence]) -> Edge:
        identifier = graph_rows.edge_id(item.note.kind, graph_rows.file_id(item.path), item.note.key)
        candidates = tuple(sorted(item.note.candidates)[:MAX_CANDIDATES])
        return Edge(item.path, target, item.kind, item.note.confidence, evidence.get(identifier), candidates, len(item.note.candidates))

    @staticmethod
    def _facts(path: str, row: tuple[str, int] | None) -> FileFacts:
        if row is None:
            return FileFacts(path, graph.NOT_INDEXED)
        language, dropped = row
        name = graph.unmapped_name(path, language)
        if name:
            return FileFacts(path, graph.UNMAPPED, language, dropped, name)
        return FileFacts(path, graph.READ if language in MAPPED_LANGUAGES else graph.NO_EXTRACTOR, language, dropped)


@contextmanager
def open_slice(index_root: str, project_id: str) -> Iterator[Slice | None]:
    """A fatia do índice do projeto, ou ``None`` quando ele ainda não existe (consultar nunca o cria)."""
    file = store.index_file(index_root, project_id)
    if not file.exists():
        yield None
        return
    with store.session(file) as conn:
        yield Slice(conn)
