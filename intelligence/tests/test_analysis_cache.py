"""O cache de resultados das análises: a chave, o acerto e o erro, a revisão nova, o teto, a falha de gravação que não derruba a consulta e, pelo índice de verdade,
``reach`` e ``attention`` servidos do cache sem mudar a resposta, com ``stale`` sempre refeito e o ``sync`` limpando o que a edição invalida."""

import contextlib
import hashlib
import io
import json
import sqlite3
import tempfile
import time
import unittest
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
from support_analysis import dump, source

from contracts import messages
from contracts.messages import parse_search
from knowledge import index as rag
from knowledge import lookup, store
from knowledge.analysis import attention, cache, traversal
from knowledge.analysis import slice as graph_slice

PROJECT = "p-eeeeeeeeeeee"

SOURCES = [
    ("src/core.ts", "export const core = 1;\n"),
    ("src/a.ts", "import { core } from './core';\nexport const a = core;\n"),
    ("src/b.ts", "import { a } from './a';\nexport const b = a;\n"),
    ("src/c.ts", "import { b } from './b';\nexport const c = b;\n"),
    ("tests/a.test.ts", "import { a } from '../src/a';\nit('a', () => a);\n"),
]


class _Memory(unittest.TestCase):
    def _results(self, revision: int | None = 1) -> tuple[sqlite3.Connection, cache.Results]:
        """Um índice em memória com o esquema e, se pedido, a revisão do grafo que o cache usa de chave."""
        conn = sqlite3.connect(":memory:")
        self.addCleanup(conn.close)
        store.ensure(conn)
        if revision is not None:
            self._revision(conn, revision)
        return conn, cache.Results(conn)

    def _file(self) -> Path:
        """Um arquivo de índice numa pasta que sai por último: as conexões abertas depois dela fecham antes (o Windows não apaga arquivo aberto)."""
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        return Path(folder.name, "index.sqlite")

    @staticmethod
    def _revision(conn: sqlite3.Connection, number: int) -> None:
        conn.execute("INSERT INTO graph_revisions(revision, head, extractors_hash, created_at, nodes, edges) VALUES (?, '', '', '2026-12-21T00:00:00+00:00', 0, 0)", (number,))
        conn.commit()


def _rows(conn: sqlite3.Connection) -> int:
    return conn.execute("SELECT COUNT(*) FROM analysis_results").fetchone()[0]


class _Counter:
    def __init__(self, value: dict) -> None:
        self.calls = 0
        self._value = value

    def __call__(self) -> dict:
        self.calls += 1
        return self._value


class KeyTests(unittest.TestCase):
    def test_a_chave_nao_depende_da_ordem_dos_campos(self) -> None:
        self.assertEqual(cache.scope_key({"seeds": ["a"], "depth": 3}), cache.scope_key({"depth": 3, "seeds": ["a"]}))

    def test_pedido_diferente_e_chave_diferente(self) -> None:
        keys = {cache.scope_key({"seeds": ["a"], "depth": depth}) for depth in (1, 2, 3)} | {cache.scope_key({"seeds": ["b"], "depth": 1})}

        self.assertEqual(4, len(keys))

    def test_a_chave_e_um_texto_curto_e_estavel(self) -> None:
        key = cache.scope_key({"seeds": ["src/ação.ts"]})

        self.assertRegex(key, r"^[0-9a-f]{32}$")
        self.assertEqual(key, cache.scope_key({"seeds": ["src/ação.ts"]}))


class ResultsTests(_Memory):
    def test_a_primeira_pergunta_calcula_e_a_segunda_vem_do_cache(self) -> None:
        conn, results = self._results()
        compute = _Counter({"affected": ["a.ts", "b.ts"]})

        first = results.cached("reach", {"seeds": ["x"]}, compute)
        second = results.cached("reach", {"seeds": ["x"]}, compute)

        self.assertEqual((1, 1), (compute.calls, _rows(conn)))
        self.assertEqual(first, second)

    def test_o_valor_volta_como_json_nos_dois_casos(self) -> None:
        _, results = self._results()
        compute = _Counter({"ordem": ("a", "b")})

        self.assertEqual({"ordem": ["a", "b"]}, results.cached("reach", {}, compute))
        self.assertEqual({"ordem": ["a", "b"]}, results.cached("reach", {}, compute))

    def test_tipos_e_pedidos_diferentes_nao_se_misturam(self) -> None:
        _, results = self._results()
        compute = _Counter({"v": 1})

        results.cached("reach", {"seeds": ["x"]}, compute)
        results.cached("attention", {"seeds": ["x"]}, compute)
        results.cached("reach", {"seeds": ["y"]}, compute)

        self.assertEqual(3, compute.calls)

    def test_uma_revisao_nova_nao_acha_o_que_a_antiga_guardou(self) -> None:
        conn, results = self._results(1)
        compute = _Counter({"v": 1})
        results.cached("reach", {}, compute)

        self._revision(conn, 2)
        results.cached("reach", {}, compute)

        self.assertEqual(2, compute.calls)
        self.assertEqual([1, 2], [row[0] for row in conn.execute("SELECT revision FROM analysis_results ORDER BY revision")])

    def test_sem_revisao_calcula_sem_gravar(self) -> None:
        conn, results = self._results(None)
        compute = _Counter({"v": 1})

        results.cached("reach", {}, compute)
        results.cached("reach", {}, compute)

        self.assertEqual((2, 0), (compute.calls, _rows(conn)))

    def test_invalidate_apaga_tudo(self) -> None:
        conn, results = self._results()
        results.cached("reach", {"a": 1}, _Counter({}))
        results.cached("attention", {"a": 1}, _Counter({}))

        cache.invalidate(conn)

        self.assertEqual(0, _rows(conn))

    def test_o_resultado_gravado_sobrevive_ao_fechar_a_conexao(self) -> None:
        file = self._file()
        conn = sqlite3.connect(file)
        store.ensure(conn)
        self._revision(conn, 1)
        cache.Results(conn).cached("reach", {"s": 1}, _Counter({"v": 1}))
        conn.close()

        other = sqlite3.connect(file)
        self.addCleanup(other.close)
        self.assertEqual(1, _rows(other))

    def test_a_chave_repetida_substitui_a_linha(self) -> None:
        conn, results = self._results()
        results.cached("reach", {"s": 1}, _Counter({"v": 1}))
        key = cache.scope_key({"s": 1})
        conn.execute("DELETE FROM analysis_results WHERE scope_key = ?", (key,))
        conn.commit()

        results.cached("reach", {"s": 1}, _Counter({"v": 2}))

        self.assertEqual(1, _rows(conn))


class CeilingTests(_Memory):
    def test_passou_do_teto_de_linhas_sai_o_mais_antigo(self) -> None:
        conn, results = self._results()
        with mock.patch.object(cache, "MAX_ROWS", 3):
            for number in range(5):
                results.cached("attention", {"n": number}, _Counter({"v": number}))

        self.assertEqual(3, _rows(conn))
        kept = {row[0] for row in conn.execute("SELECT scope_key FROM analysis_results")}
        self.assertEqual({cache.scope_key({"n": number}) for number in (2, 3, 4)}, kept)

    def test_o_teto_de_bytes_do_conjunto_tambem_descarta_o_mais_antigo(self) -> None:
        conn, results = self._results()
        with mock.patch.object(cache, "MIN_TOTAL_BYTES", 150), mock.patch.object(cache, "MAX_TOTAL_BYTES", 150):
            for number in range(5):
                results.cached("attention", {"n": number}, _Counter({"v": "x" * 60}))

        self.assertLessEqual(conn.execute("SELECT SUM(size) FROM analysis_results").fetchone()[0], 150)
        self.assertIn(cache.scope_key({"n": 4}), {row[0] for row in conn.execute("SELECT scope_key FROM analysis_results")})

    def test_o_teto_do_conjunto_acompanha_o_tamanho_do_indice_entre_o_piso_e_o_limite(self) -> None:
        conn, results = self._results()
        size = conn.execute("PRAGMA page_count").fetchone()[0] * conn.execute("PRAGMA page_size").fetchone()[0]

        self.assertEqual(cache.MIN_TOTAL_BYTES, results._budget())
        with mock.patch.object(cache, "MIN_TOTAL_BYTES", 10), mock.patch.object(cache, "TOTAL_SHARE", 0.5):
            self.assertEqual(int(size * 0.5), results._budget())
            with mock.patch.object(cache, "MAX_TOTAL_BYTES", 100):
                self.assertEqual(100, results._budget())

    def test_o_teto_vale_por_revisao(self) -> None:
        conn, results = self._results(1)
        with mock.patch.object(cache, "MAX_ROWS", 2):
            for revision in (1, 2):
                if revision == 2:
                    self._revision(conn, 2)
                for number in range(2):
                    results.cached("attention", {"n": number}, _Counter({"v": number}))

        self.assertEqual(4, _rows(conn))

    def test_carga_maior_que_o_teto_nao_entra_e_a_consulta_responde(self) -> None:
        conn, results = self._results()
        errors = io.StringIO()
        with mock.patch.object(cache, "MAX_PAYLOAD_BYTES", 50), contextlib.redirect_stderr(errors):
            found = results.cached("reach", {}, _Counter({"v": "x" * 200}))

        self.assertEqual({"v": "x" * 200}, found)
        self.assertEqual(0, _rows(conn))
        self.assertIn("passam do teto", errors.getvalue())


class FailureTests(_Memory):
    """O banco que recusa a gravação (cheio, ocupado, só leitura) nunca derruba a consulta: ela responde calculada e o motivo vai para o erro padrão."""

    @staticmethod
    def _refuse_writes(conn: sqlite3.Connection) -> None:
        conn.execute("CREATE TRIGGER no_cache BEFORE INSERT ON analysis_results BEGIN SELECT RAISE(ABORT, 'database or disk is full'); END")
        conn.commit()

    def test_gravacao_recusada_devolve_a_resposta_e_registra_o_motivo(self) -> None:
        conn, results = self._results()
        self._refuse_writes(conn)
        errors = io.StringIO()

        with contextlib.redirect_stderr(errors):
            found = results.cached("reach", {}, _Counter({"v": 1}))

        self.assertEqual({"v": 1}, found)
        self.assertEqual(0, _rows(conn))
        self.assertIn("resultado de reach não gravado", errors.getvalue())
        self.assertIn("disk is full", errors.getvalue())

    def test_depois_da_falha_a_conexao_continua_usavel(self) -> None:
        conn, results = self._results()
        self._refuse_writes(conn)
        with contextlib.redirect_stderr(io.StringIO()):
            results.cached("reach", {}, _Counter({"v": 1}))

        self.assertEqual(1, conn.execute("SELECT 1").fetchone()[0])

    def test_carga_ilegivel_conta_como_erro_de_cache_e_recalcula(self) -> None:
        conn, results = self._results()
        results.cached("reach", {"s": 1}, _Counter({"v": 1}))
        conn.execute("UPDATE analysis_results SET payload = '{nao e json'")
        conn.commit()
        compute = _Counter({"v": 2})
        errors = io.StringIO()

        with contextlib.redirect_stderr(errors):
            found = results.cached("reach", {"s": 1}, compute)

        self.assertEqual(({"v": 2}, 1), (found, compute.calls))
        self.assertIn("não lido", errors.getvalue())

    def test_sync_que_grava_durante_o_calculo_confirma_sem_esperar_e_o_resultado_velho_nao_entra(self) -> None:
        file = self._file()
        reader = sqlite3.connect(file)
        self.addCleanup(reader.close)
        store.ensure(reader)
        self._revision(reader, 1)
        errors = io.StringIO()

        def compute() -> dict:
            writer = sqlite3.connect(file, timeout=0)
            try:
                cache.invalidate(writer)
                writer.commit()
            finally:
                writer.close()
            return {"v": 1}

        with contextlib.redirect_stderr(errors):
            found = cache.Results(reader).cached("reach", {}, compute)

        self.assertEqual({"v": 1}, found)
        self.assertEqual(0, _rows(reader))
        self.assertIn("o índice mudou durante o cálculo", errors.getvalue())

    def test_banco_ocupado_por_um_sync_faz_o_cache_desistir_logo_e_a_espera_volta_ao_que_era(self) -> None:
        file = self._file()
        reader = sqlite3.connect(file, timeout=5)
        self.addCleanup(reader.close)
        store.ensure(reader)
        self._revision(reader, 1)
        writer = sqlite3.connect(file)
        self.addCleanup(writer.close)
        writer.execute("BEGIN IMMEDIATE")
        errors = io.StringIO()

        started = time.perf_counter()
        with contextlib.redirect_stderr(errors):
            found = cache.Results(reader).cached("reach", {}, _Counter({"v": 1}))
        elapsed = time.perf_counter() - started

        self.assertEqual({"v": 1}, found)
        self.assertLess(elapsed, 2.0)
        self.assertIn("não gravado", errors.getvalue())
        self.assertEqual(5000, reader.execute("PRAGMA busy_timeout").fetchone()[0])
        writer.rollback()

    def test_o_erro_do_calculo_continua_sendo_erro(self) -> None:
        _, results = self._results()

        def broken() -> dict:
            raise RuntimeError("falha de cálculo")

        with self.assertRaises(RuntimeError):
            results.cached("reach", {}, broken)


def _request(op: str, *paths: str, root: str, project_root: str = "", **options) -> messages.SearchRequest:
    graph_body: dict = {"op": op, "paths": list(paths)}
    if options:
        graph_body[op] = options
    if project_root:
        graph_body["root"] = project_root
    return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "q", "knowledgeRoot": root, "limit": 1, "graph": graph_body})


class _Index(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        self.sources = list(SOURCES)
        self._sync()
        self.file = store.index_file(self.root, PROJECT)

    def _sync(self) -> dict:
        return rag.sync(self.root, PROJECT, [source(path, text) for path, text in self.sources])

    def _ask(self, op: str, *paths: str, project_root: str = "", **options) -> dict:
        return lookup.lookup(_request(op, *paths, root=self.root, project_root=project_root, **options))["graph"][op]

    def _cached_rows(self) -> list[tuple]:
        conn = sqlite3.connect(self.file)
        try:
            return conn.execute("SELECT revision, kind, scope_key, created_at FROM analysis_results ORDER BY rowid").fetchall()
        finally:
            conn.close()

    @staticmethod
    def _timeless(found: dict) -> dict:
        return {key: value for key, value in found.items() if key != "generatedAt"}


class ReachCacheTests(_Index):
    def test_a_segunda_pergunta_vem_do_cache_e_a_resposta_e_a_mesma(self) -> None:
        with mock.patch.object(traversal, "walk", wraps=traversal.walk) as walk:
            first = self._ask("reach", "src/core.ts", depth=3)
            second = self._ask("reach", "src/core.ts", depth=3)

        self.assertEqual(1, walk.call_count)
        self.assertEqual(self._timeless(first), self._timeless(second))
        self.assertEqual(1, len(self._cached_rows()))

    def test_a_ordem_das_sementes_nao_muda_a_chave_nem_a_resposta(self) -> None:
        with mock.patch.object(traversal, "walk", wraps=traversal.walk) as walk:
            first = self._ask("reach", "src/core.ts", "src/a.ts")
            second = self._ask("reach", "src/a.ts", "src/core.ts")

        self.assertEqual(1, walk.call_count)
        self.assertEqual(self._timeless(first), self._timeless(second))

    def test_opcao_diferente_e_outra_pergunta(self) -> None:
        with mock.patch.object(traversal, "walk", wraps=traversal.walk) as walk:
            self._ask("reach", "src/core.ts", depth=1)
            self._ask("reach", "src/core.ts", depth=2)
            self._ask("reach", "src/core.ts", depth=2, kinds=["imports"])

        self.assertEqual(3, walk.call_count)

    def test_com_e_sem_cache_a_resposta_e_a_mesma(self) -> None:
        cached = self._timeless(self._ask("reach", "src/core.ts", depth=6))
        hit = self._timeless(self._ask("reach", "src/core.ts", depth=6))
        recompute = lambda self_, kind, scope, compute: json.loads(json.dumps(compute()))  # noqa: E731
        with mock.patch.object(cache.Results, "cached", recompute):
            plain = self._timeless(self._ask("reach", "src/core.ts", depth=6))

        self.assertEqual(plain, cached)
        self.assertEqual(plain, hit)

    def test_a_pasta_do_projeto_nao_entra_na_chave(self) -> None:
        with tempfile.TemporaryDirectory() as project:
            with mock.patch.object(traversal, "walk", wraps=traversal.walk) as walk:
                self._ask("reach", "src/core.ts")
                self._ask("reach", "src/core.ts", project_root=project)

        self.assertEqual(1, walk.call_count)


class StaleCacheTests(_Index):
    def _write(self, folder: str, overrides: dict[str, str] | None = None) -> None:
        for path, text in SOURCES:
            target = Path(folder, path)
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(((overrides or {}).get(path, text)).encode("utf-8"))

    def test_arquivo_alterado_depois_do_indice_aparece_como_velho_mesmo_com_a_travessia_no_cache(self) -> None:
        with tempfile.TemporaryDirectory() as project:
            self._write(project)
            with mock.patch.object(traversal, "walk", wraps=traversal.walk) as walk:
                clean = self._ask("reach", "src/core.ts", project_root=project)
                self._write(project, {"src/b.ts": "// nova linha no topo\nimport { a } from './a';\nexport const b = a;\n"})
                changed = self._ask("reach", "src/core.ts", project_root=project)
                self._write(project)
                restored = self._ask("reach", "src/core.ts", project_root=project)

        self.assertEqual(1, walk.call_count)
        self.assertEqual([], clean["stale"]["files"])
        self.assertEqual(["src/b.ts"], changed["stale"]["files"])
        self.assertEqual(["src/b.ts"], [spot["where"] for spot in changed["blindSpots"] if spot["kind"] == "stale_map"])
        self.assertEqual([], restored["stale"]["files"])
        self.assertEqual([], [spot for spot in restored["blindSpots"] if spot["kind"] == "stale_map"])

    def test_sem_a_pasta_do_projeto_o_aviso_de_nao_conferido_continua_na_resposta_do_cache(self) -> None:
        self._ask("reach", "src/core.ts")
        hit = self._ask("reach", "src/core.ts")

        self.assertEqual({"checked": False, "files": []}, hit["stale"])
        self.assertIn("stale_unchecked", [spot["kind"] for spot in hit["blindSpots"]])

    def test_o_cache_nunca_guarda_o_que_depende_do_disco(self) -> None:
        with tempfile.TemporaryDirectory() as project:
            self._write(project, {"src/b.ts": "// topo\nimport { a } from './a';\nexport const b = a;\n"})
            self._ask("reach", "src/core.ts", project_root=project)

        conn = sqlite3.connect(self.file)
        try:
            payload = json.loads(conn.execute("SELECT payload FROM analysis_results").fetchone()[0])
        finally:
            conn.close()
        self.assertNotIn("generatedAt", payload)
        self.assertNotIn("stale", payload)
        self.assertEqual([], [spot for spot in payload["blindSpots"] if spot["kind"] in ("stale_map", "stale_unchecked")])


class AttentionCacheTests(_Index):
    def test_a_segunda_pergunta_vem_do_cache_e_a_resposta_e_a_mesma(self) -> None:
        with mock.patch.object(attention, "assess", wraps=attention.assess) as assess:
            first = self._ask("attention", top=50)
            second = self._ask("attention", top=50)

        self.assertEqual(1, assess.call_count)
        self.assertEqual(self._timeless(first), self._timeless(second))
        self.assertEqual(1, len(self._cached_rows()))

    def test_com_e_sem_cache_a_resposta_e_a_mesma(self) -> None:
        cached = self._timeless(self._ask("attention", top=50))
        hit = self._timeless(self._ask("attention", top=50))
        recompute = lambda self_, kind, scope, compute: json.loads(json.dumps(compute()))  # noqa: E731
        with mock.patch.object(cache.Results, "cached", recompute):
            plain = self._timeless(self._ask("attention", top=50))

        self.assertEqual(plain, cached)
        self.assertEqual(plain, hit)

    def test_modulo_e_lista_de_arquivos_sao_perguntas_separadas(self) -> None:
        with mock.patch.object(attention, "assess", wraps=attention.assess) as assess:
            self._ask("attention", top=50)
            self._ask("attention", "src/a.ts", top=50)
            self._ask("attention", "src/a.ts", top=50)
            self._ask("attention", top=50, module="src")

        self.assertEqual(3, assess.call_count)

    def test_a_hora_e_a_da_pergunta_e_a_resposta_mantem_a_ordem_dos_campos(self) -> None:
        first = self._ask("attention")
        hit = self._ask("attention")

        self.assertEqual(list(first)[:2], ["graphRevision", "generatedAt"])
        self.assertEqual(list(first), list(hit))


class SyncInvalidationTests(_Index):
    def _revision(self) -> int:
        conn = sqlite3.connect(self.file)
        try:
            return conn.execute("SELECT MAX(revision) FROM graph_revisions").fetchone()[0]
        finally:
            conn.close()

    def test_sync_que_muda_o_grafo_invalida_e_a_pergunta_seguinte_ve_o_novo(self) -> None:
        before = self._ask("reach", "src/core.ts", depth=1)
        revision = self._revision()
        self.sources.append(("src/novo.ts", "import { core } from './core';\nexport const novo = core;\n"))
        self._sync()

        self.assertEqual([], self._cached_rows())
        after = self._ask("reach", "src/core.ts", depth=1)

        self.assertGreater(self._revision(), revision)
        self.assertEqual({"src/a.ts"}, {item["file"] for item in before["affected"]})
        self.assertEqual({"src/a.ts", "src/novo.ts"}, {item["file"] for item in after["affected"]})
        self.assertEqual([self._revision()], [row[0] for row in self._cached_rows()])

    def test_so_a_revisao_corrente_fica_guardada(self) -> None:
        self._ask("reach", "src/core.ts")
        self._ask("attention")
        self.sources.append(("src/novo.ts", "import { core } from './core';\nexport const novo = core;\n"))
        self._sync()
        self._ask("reach", "src/core.ts")

        self.assertEqual({self._revision()}, {row[0] for row in self._cached_rows()})

    def test_sync_sem_mudanca_mantem_o_cache(self) -> None:
        self._ask("reach", "src/core.ts")
        self._ask("attention")
        before = self._cached_rows()

        result = self._sync()

        self.assertEqual(0, result["updated"] + result["removed"])
        self.assertEqual(before, self._cached_rows())
        with mock.patch.object(traversal, "walk", wraps=traversal.walk) as walk:
            self._ask("reach", "src/core.ts")
        self.assertEqual(0, walk.call_count)

    def _stamp(self) -> str | None:
        conn = sqlite3.connect(self.file)
        try:
            row = conn.execute("SELECT value FROM index_meta WHERE key = 'analysis_stamp'").fetchone()
        finally:
            conn.close()
        return row and row[0]

    def test_o_carimbo_sobe_quando_o_sync_grava_e_fica_quando_nada_mudou(self) -> None:
        first = self._stamp()
        self._sync()
        unchanged = self._stamp()
        self.sources.append(("src/novo.ts", "export const novo = 1;\n"))
        self._sync()

        self.assertEqual((first, int(first) + 1), (unchanged, int(self._stamp())))

    def test_edicao_que_nao_muda_aresta_tambem_invalida_porque_a_evidencia_mudou(self) -> None:
        # Sem aresta nova a revisão do grafo não abre, mas as linhas da evidência andam: o cache da revisão antiga mostraria a linha velha.
        first = self._ask("reach", "src/core.ts", depth=1)
        revision = self._revision()
        self.sources[1] = ("src/a.ts", "// comentario\nimport { core } from './core';\nexport const a = core;\n")
        self._sync()

        second = self._ask("reach", "src/core.ts", depth=1)

        self.assertEqual(revision, self._revision())
        self.assertEqual(1, first["affected"][0]["evidence"][0]["startLine"])
        self.assertEqual(2, second["affected"][0]["evidence"][0]["startLine"])

    def test_arquivo_que_sai_do_indice_invalida(self) -> None:
        self._ask("reach", "src/core.ts")
        self.sources = [item for item in self.sources if item[0] != "src/c.ts"]
        self._sync()

        self.assertEqual([], self._cached_rows())
        self.assertNotIn("src/c.ts", {item["file"] for item in self._ask("reach", "src/core.ts", depth=6)["affected"]})

    def test_commit_novo_invalida_a_atencao_mesmo_sem_revisao_nova(self) -> None:
        self._ask("attention")
        revision = self._revision()
        text = "# c\nData: 2026-01-01\n"
        commit = {"path": "@activity/c01.md", "hash": hashlib.sha256(text.encode()).hexdigest(), "text": text, "touches": ["src/a.ts"]}
        rag.sync(self.root, PROJECT, [commit], scope="activity")

        self.assertEqual([], self._cached_rows())
        self.assertEqual(revision, self._revision())


class FailureEndToEndTests(_Index):
    def test_cache_que_nao_grava_nao_derruba_a_consulta_e_diz_o_motivo(self) -> None:
        conn = sqlite3.connect(self.file)
        conn.execute("CREATE TRIGGER no_cache BEFORE INSERT ON analysis_results BEGIN SELECT RAISE(ABORT, 'database or disk is full'); END")
        conn.commit()
        conn.close()
        errors = io.StringIO()

        with contextlib.redirect_stderr(errors):
            reached = self._ask("reach", "src/core.ts")
            attended = self._ask("attention")

        self.assertEqual({"src/a.ts", "src/b.ts", "src/c.ts", "tests/a.test.ts"}, {item["file"] for item in reached["affected"]})
        self.assertIn("graphRevision", attended)
        self.assertEqual([], self._cached_rows())
        self.assertIn("resultado de reach não gravado", errors.getvalue())
        self.assertIn("resultado de attention não gravado", errors.getvalue())

    def test_consultar_nao_grava_nada_alem_do_cache(self) -> None:
        before = dump(self.file)
        self._ask("reach", "src/core.ts")
        self._ask("attention")

        self.assertEqual(before, dump(self.file))
        self.assertEqual(2, len(self._cached_rows()))

    def test_sem_indice_nao_ha_cache_e_a_consulta_nao_cria_o_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            found = lookup.lookup(_request("reach", "src/a.ts", root=empty))["graph"]["reach"]
            noted = lookup.lookup(_request("attention", root=empty))["graph"]["attention"]

            self.assertEqual("notIndexed", found["seeds"][0]["state"])
            self.assertIsNone(noted["graphRevision"])
            self.assertFalse(store.index_file(empty, PROJECT).exists())


class SchemaTests(_Index):
    def test_o_esquema_tem_a_tabela_e_a_chave_composta(self) -> None:
        conn = sqlite3.connect(self.file)
        try:
            columns = {row[1]: row[5] for row in conn.execute("PRAGMA table_info(analysis_results)")}
            version = conn.execute("PRAGMA user_version").fetchone()[0]
        finally:
            conn.close()

        self.assertEqual({"revision": 1, "kind": 2, "scope_key": 3, "payload": 0, "size": 0, "created_at": 0}, columns)
        self.assertEqual(store.SCHEMA_VERSION, version)

    def test_a_fatia_expoe_os_resultados_na_mesma_conexao(self) -> None:
        with graph_slice.open_slice(self.root, PROJECT) as found:
            self.assertIsInstance(found.results, cache.Results)


if __name__ == "__main__":
    unittest.main()
