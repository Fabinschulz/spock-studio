"""A fatia do grafo que uma análise pede: quem depende de cada arquivo e de quem ele depende, lido do SQLite e entregue como registros imutáveis.

É o único módulo de ``analysis`` que lê o banco (``graph_edges``, ``edge_evidence``, ``documents``, ``graph_revisions`` e as linhas por arquivo
de ``index_meta``, pela sessão de ``knowledge.store``): os outros trabalham sobre o que daqui sai. A ligação do alvo (``cs:``, ``ts:``, ``py:``, ``dart:``, ``jvm:``, ``name:``,
``path:``) é a de ``knowledge.graph`` e não se repete aqui: o que ``users`` e ``neighbors`` ligam, a fatia liga igual.

A fatia lê **por demanda**: pedir quem depende de um arquivo custa uma consulta e fica guardado, de modo que uma travessia só paga pelos arquivos
que de fato visita. Ler por demanda, e não a profundidade inteira de uma vez, é o que impede um concentrador (um tipo usado pelo projeto todo) de
puxar milhares de arquivos que o teto da travessia vai descartar. Não grava nada de dados do projeto; a única gravação é o resultado das análises (``results``),
que ``knowledge.analysis.cache`` guarda por revisão e que o ``sync`` apaga.

A exceção declarada é ``project``: ciclo e centralidade olham o projeto inteiro e não existem por demanda, então ele lê todos os arquivos de código
de uma vez (até ``MAX_PROJECT_FILES``), junto dos commits indexados, das violações de arquitetura e das medidas de tamanho e complexidade que a atenção cruza com eles.
"""

from __future__ import annotations

import sqlite3
from collections.abc import Iterator
from contextlib import contextmanager

from knowledge import activity, external_rows, graph, graph_rows, metrics_rows, modules, store, surface_rows
from knowledge.analysis import cache, strength
from knowledge.analysis.records import Commit, Edge, Evidence, FileFacts, ProjectGraph
from knowledge.chunking import is_test_path
from knowledge.code_metrics import FileMetrics
from knowledge.external import FileCalls
from knowledge.extract import entry_points, external_calls, fingerprint
from knowledge.index import ACTIVITY_PREFIX, TOUCHES, VIOLATES
from knowledge.structure import MAPPED_LANGUAGES
from knowledge.surface import FileSurface

# Os arquivos que entram no grafo do projeto: os de linguagem que algum extrator lê, menos o JSON, que só oferece o caminho e nunca depende de nada.
CODE_LANGUAGES = MAPPED_LANGUAGES - {"json"}
# O teto de arquivos que ``project`` carrega. A fase 2 mediu os algoritmos em 10 mil nós; o dobro dá folga a um projeto grande sem deixar a leitura
# crescer sem limite, e quem passa dele recebe o corte dito (``ProjectGraph.cut``).
MAX_PROJECT_FILES = 20_000
# O limite de variáveis de uma consulta do SQLite é 999; as listas daqui são menores, e o lote só garante que um teto novo não o quebre.
_BATCH = 300
# Uma chave ambígua mostra os primeiros candidatos e o total, como ``graph.neighbors``.
MAX_CANDIDATES = graph.MAX_CANDIDATES
# A pasta do projeto ``@...`` guarda documentos do motor (commits, execuções), não arquivos.
_ENGINE_PREFIX = "@"
# Um teste só "toca" um arquivo por relação que o índice afirma: a chave que leva a vários arquivos e a relação quebrada ficam de fora.
_UNAFFIRMED = (strength.AMBIGUOUS, strength.BROKEN)


class Slice:
    """Quem depende de cada arquivo, lido do índice a cada pergunta nova e guardado. Fecha com a sessão de ``open_slice``."""

    def __init__(self, conn: sqlite3.Connection) -> None:
        self._conn = conn
        self._incoming: dict[str, tuple[Edge, ...]] = {}
        self._outgoing: dict[str, tuple[Edge, ...]] = {}
        self._cut: set[str] = set()
        self.results = cache.Results(conn)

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

    def outgoing(self, path: str) -> tuple[Edge, ...]:
        """De quem ``path`` depende, por caminho, com a classe e a evidência de cada relação, na mesma ligação de ``incoming``. O sentido de saída não tem corte: as arestas de um arquivo já têm teto no extrator."""
        if path not in self._outgoing:
            found = graph.outgoing(self._conn, [path]).get(path, [])
            evidence = self._evidence_of_source(path, found)
            self._outgoing[path] = tuple(self._edge_to(path, item, evidence) for item in found)
        return self._outgoing[path]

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

    def project(self, limit: int = MAX_PROJECT_FILES) -> ProjectGraph:
        """
        O grafo do projeto inteiro: os arquivos de código (os ``limit`` primeiros por caminho; ``cut`` diz o que ficou de fora), o módulo de cada um
        (``documents.module``) e as relações entre eles, na ligação de ``graph.outgoing``. Relação para arquivo que não entrou na fatia some.
        Lê tudo de uma vez, porque ciclo e centralidade não se calculam por demanda: a fatia por demanda de ``incoming`` não serve a elas.
        """
        marks = ",".join("?" * len(CODE_LANGUAGES))
        rows = self._conn.execute(
            f"SELECT path, module, language FROM documents WHERE language IN ({marks}) AND path NOT LIKE ? ORDER BY path",
            (*sorted(CODE_LANGUAGES), _ENGINE_PREFIX + "%"),
        ).fetchall()
        kept = rows[:limit]
        files = tuple(path for path, _, _ in kept)
        known = set(files)
        found = graph.outgoing(self._conn, list(files))
        edges = tuple(
            Edge(source, item.path, item.kind, item.note.confidence, None, tuple(sorted(item.note.candidates)[:MAX_CANDIDATES]), len(item.note.candidates))
            for source in files for item in found.get(source, ()) if item.path in known
        )
        return ProjectGraph(
            files, {path: module or graph.ROOT_MODULE for path, module, _ in kept}, edges, tuple(sorted({language for _, _, language in kept})), len(rows)
        )

    def inventory(self) -> tuple[tuple[str, str, str, int], ...]:
        """Cada arquivo do projeto como ``(caminho, módulo, linguagem, arestas cortadas)``, inclusive os que o mapa não lê: é sobre ele que se diz quanto do código está coberto."""
        return tuple(self._conn.execute(
            "SELECT path, module, language, edges_dropped FROM documents WHERE path NOT LIKE ? ORDER BY path", (_ENGINE_PREFIX + "%",)
        ))

    def module_files(self, modules: tuple[str, ...]) -> dict[str, tuple[str, ...]]:
        """Os arquivos de código de cada módulo pedido, por caminho, sem ler relação nenhuma: só a lista que ``project`` montaria, a um custo que não cresce com as arestas."""
        if not modules:
            return {}
        languages = ",".join("?" * len(CODE_LANGUAGES))
        names = ",".join("?" * len(modules))
        rows = self._conn.execute(
            f"SELECT path, COALESCE(NULLIF(module, ''), ?) AS unit FROM documents WHERE language IN ({languages}) AND path NOT LIKE ? "
            f"AND unit IN ({names}) ORDER BY path",
            (graph.ROOT_MODULE, *sorted(CODE_LANGUAGES), _ENGINE_PREFIX + "%", *modules),
        ).fetchall()
        found: dict[str, list[str]] = {}
        for path, unit in rows:
            found.setdefault(unit, []).append(path)
        return {unit: tuple(paths) for unit, paths in found.items()}

    def commits(self) -> tuple[Commit, ...]:
        """Os commits que o índice guarda (``@activity/``), do mais antigo ao mais novo, com os arquivos que cada um tocou. Commit sem a linha ``Data:`` não entra."""
        days: dict[str, str] = {}
        for path, body in self._conn.execute("SELECT path, body FROM chunks WHERE path LIKE ? ORDER BY path, start_line", (ACTIVITY_PREFIX + "%",)):
            day = activity.day_of(body)
            if day and path not in days:
                days[path] = day
        touched: dict[str, list[str]] = {}
        for owner, target in self._conn.execute("SELECT DISTINCT owner_file, target_key FROM graph_edges WHERE kind = ? AND owner_file LIKE ?", (TOUCHES, ACTIVITY_PREFIX + "%")):
            if owner in days:
                touched.setdefault(owner, []).append(target)
        return tuple(sorted((Commit(days[owner], tuple(sorted(files))) for owner, files in touched.items()), key=lambda commit: (commit.day, commit.files)))

    def violations(self) -> dict[str, int]:
        """Por arquivo, em quantos documentos do motor (análises de arquitetura) uma aresta ``violates`` aponta para ele."""
        return dict(self._conn.execute("SELECT target_key, COUNT(DISTINCT owner_file) FROM graph_edges WHERE kind = ? GROUP BY target_key", (VIOLATES,)))

    def metrics(self) -> dict[str, FileMetrics]:
        """O tamanho e a complexidade de cada arquivo que o extrator mediu (``knowledge.extract.quality``); arquivo sem linha não foi medido."""
        return metrics_rows.read_all(self._conn)

    def surfaces(self) -> list[FileSurface]:
        """O que cada arquivo declara de ponto de entrada e as constantes de texto dele, como a camada gravou (``knowledge.extract.entry_points``)."""
        return surface_rows.read_all(self._conn)

    def externals(self) -> list[FileCalls]:
        """As chamadas externas que cada arquivo escreve e as constantes de texto de C#, como a camada gravou (``knowledge.extract.external_calls``)."""
        return external_rows.read_all(self._conn)

    def exposed(self, files: list[str]) -> dict[tuple[str, str], tuple[str, Evidence | None]]:
        """Por ``(arquivo, chave)``, a classe e o primeiro trecho de cada aresta ``exposes`` dos arquivos pedidos."""
        return self._declared(files, entry_points.EXPOSES)

    def called(self, files: list[str]) -> dict[tuple[str, str], tuple[str, Evidence | None]]:
        """Como ``exposed``, para a aresta ``calls_external``."""
        return self._declared(files, external_calls.CALLS_EXTERNAL)

    def _declared(self, files: list[str], kind: str) -> dict[tuple[str, str], tuple[str, Evidence | None]]:
        found: dict[tuple[str, str], tuple[str, Evidence | None]] = {}
        ids: dict[str, str] = {}
        for start in range(0, len(files), _BATCH):
            batch = files[start : start + _BATCH]
            marks = ",".join("?" * len(batch))
            rows = self._conn.execute(
                f"SELECT owner_file, target_key, confidence, id FROM graph_edges WHERE owner_file IN ({marks}) AND kind = ?", (*batch, kind)
            )
            for file, key, confidence, identifier in rows:
                found[file, key] = (confidence, None)
                ids[identifier] = file
        spans = self._spans(ids)
        for (file, key), (confidence, _) in list(found.items()):
            found[file, key] = (confidence, spans.get(graph_rows.edge_id(kind, graph_rows.file_id(file), key)))
        return found

    def tested(self) -> dict[str, tuple[str, ...]]:
        """
        Por arquivo de teste do projeto, os arquivos de produção de que ele depende diretamente, na ligação de ``graph.outgoing``. É a leitura de todos os testes
        de uma vez, sem o corte de ``incoming`` (``graph.MAX_INCOMING``): quem pergunta que testes tocam um conjunto de arquivos precisa da lista inteira. Só entra a relação
        que o índice afirma (nem ambígua nem quebrada).
        """
        marks = ",".join("?" * len(CODE_LANGUAGES))
        rows = self._conn.execute(
            f"SELECT path FROM documents WHERE language IN ({marks}) AND path NOT LIKE ? ORDER BY path", (*sorted(CODE_LANGUAGES), _ENGINE_PREFIX + "%")
        )
        tests = [path for (path,) in rows if is_test_path(path)]
        found = graph.outgoing(self._conn, tests)
        return {
            test: targets
            for test in tests
            if (targets := tuple(item.path for item in found.get(test, ()) if not is_test_path(item.path) and item.note.confidence not in _UNAFFIRMED))
        }

    def pending_extraction(self, languages: list[str]) -> int:
        """Quantos arquivos destas linguagens o índice ainda guarda com as linhas de um conjunto de extratores anterior (a reextração anda em lotes)."""
        marks = ",".join("?" * len(languages))
        rows = self._conn.execute(
            f"SELECT language, extractor_fp, COUNT(*) FROM documents WHERE language IN ({marks}) AND path NOT LIKE ? GROUP BY language, extractor_fp",
            (*languages, _ENGINE_PREFIX + "%"),
        )
        current = {language: fingerprint(language) for language in languages}
        return sum(count for language, stored, count in rows if stored != current[language])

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

    def spans(self, edges: list[Edge]) -> dict[tuple[str, str], Evidence]:
        """O primeiro trecho de cada aresta (origem, destino) onde o extrator a viu; a aresta sem trecho (``tests`` por convenção) não aparece."""
        wanted = {(edge.source, edge.target) for edge in edges}
        ids: dict[str, tuple[str, str]] = {}
        sources = sorted({source for source, _ in wanted})
        for start in range(0, len(sources), _BATCH):
            for source, found in graph.outgoing(self._conn, sources[start : start + _BATCH]).items():
                for item in found:
                    if (source, item.path) in wanted and item.note.key:
                        ids[graph_rows.edge_id(item.note.kind, graph_rows.file_id(source), item.note.key)] = (source, item.path)
        return {ids[edge]: found for edge, found in self._spans({edge: ids[edge][0] for edge in ids}).items()}

    def manifests(self) -> dict[str, str]:
        """O manifesto que dá o nome a cada módulo declarado do índice (``{módulo: arquivo}``)."""
        return modules.ModuleMap.load(self._conn).manifests()

    def _evidence(self, found: list[graph.Dependent]) -> dict[str, Evidence]:
        return self._spans({graph_rows.edge_id(item.note.kind, graph_rows.file_id(item.path), item.note.key): item.path for item in found if item.note.key})

    def _evidence_of_source(self, source: str, found: list[graph.Dependency]) -> dict[str, Evidence]:
        return self._spans({graph_rows.edge_id(item.note.kind, graph_rows.file_id(source), item.note.key): source for item in found if item.note.key})

    def _spans(self, ids: dict[str, str]) -> dict[str, Evidence]:
        """O primeiro trecho de cada aresta de ``ids`` (``{id da aresta: arquivo de origem}``), em lotes."""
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
    def _edge_to(source: str, item: graph.Dependency, evidence: dict[str, Evidence]) -> Edge:
        identifier = graph_rows.edge_id(item.note.kind, graph_rows.file_id(source), item.note.key)
        candidates = tuple(sorted(item.note.candidates)[:MAX_CANDIDATES])
        return Edge(source, item.path, item.kind, item.note.confidence, evidence.get(identifier), candidates, len(item.note.candidates))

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


@contextmanager
def open_readonly_slice(index_root: str, project_id: str) -> Iterator[Slice | None]:
    """
    A mesma fatia para quem lê o índice de fora dele (``knowledge.parity``, que abre dois de uma vez): ``None`` quando o índice não existe e
    ``store.SchemaMismatch`` quando é de outra versão do esquema. A conexão é somente leitura: o SQLite recusa qualquer gravação, inclusive a do
    cache de resultados, que calcula e segue como quando o banco está ocupado.
    """
    file = store.index_file(index_root, project_id)
    if not file.exists():
        yield None
        return
    with store.read_session(file) as conn:
        yield Slice(conn)
