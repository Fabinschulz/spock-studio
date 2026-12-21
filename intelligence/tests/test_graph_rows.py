"""O esquema 6 do grafo ao lado de ``edges``: a visão ``edges_compat`` devolve exatamente as linhas de ``edges``, as linhas novas são do
arquivo que as gerou, e mudar a versão do esquema apaga o índice antigo e o refaz."""

import hashlib
import sqlite3
import tempfile
import unittest
from contextlib import contextmanager
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401

from evaluations import relations as relations_eval
from knowledge import graph_rows, store
from knowledge import index as rag
from knowledge.extract import LexicalExtractor
from knowledge.structure import Relations

PROJECT = "p-0123456789ab"
LEXICAL = f"lexical@{LexicalExtractor.version}"
REPO = Path(__file__).resolve().parents[2]


def _source(path: str, text: str, **links: list[str]) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text, **links}


@contextmanager
def _connect(root: str):
    # Fechar de verdade: no Windows um arquivo aberto impede o TemporaryDirectory de apagar a pasta.
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
        conn.commit()
    finally:
        conn.close()


def _table(conn: sqlite3.Connection) -> list[tuple]:
    return sorted(conn.execute("SELECT source, kind, target FROM edges"))


def _compat(conn: sqlite3.Connection) -> list[tuple]:
    return sorted(conn.execute("SELECT source, kind, target FROM edges_compat"))


def _owned(conn: sqlite3.Connection, path: str) -> dict:
    return {
        "edges": sorted(conn.execute("SELECT * FROM graph_edges WHERE owner_file = ?", (path,))),
        "nodes": sorted(conn.execute("SELECT * FROM nodes WHERE file = ?", (path,))),
    }


def _links() -> list[dict]:
    # Listas repetidas de propósito: a origem não as deduplica, e a visão tem de devolver cada repetição.
    return [
        _source("@activity/abc.md", "# Commit abc\nData: 2026-01-02\n", touches=["src/a.ts", "src/b.ts", "src/a.ts"]),
        _source("@analysis/visao-geral.md", "# Violacoes\n", violates=["src/a.ts"], anchors=["src/b.ts", "src/b.ts"]),
        _source("@run/1.md", "# Execucao\n", changes=["src/a.ts"], includes=["src/b.ts"]),
    ]


class ViewMatchesEdges(unittest.TestCase):
    def test_o_corpus_inteiro_e_os_links_do_motor(self) -> None:
        sources = relations_eval.corpus_sources()
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            rag.sync(root, PROJECT, _links(), scope="activity")
            rag.sync(root, PROJECT, [item for item in _links() if not item["path"].startswith("@activity/")] + sources)
            with _connect(root) as conn:
                table = _table(conn)
                self.assertGreater(len(table), 100)
                self.assertEqual(table, _compat(conn))
                self.assertEqual(3, conn.execute("SELECT COUNT(*) FROM edges WHERE kind = 'touches'").fetchone()[0])
                self.assertEqual(3, conn.execute("SELECT COUNT(*) FROM edges_compat WHERE kind = 'touches'").fetchone()[0])

    def test_uma_amostra_do_proprio_repositorio(self) -> None:
        sources = []
        for pattern, limit in (
            ("intelligence/knowledge/**/*.py", 60), ("intelligence/tests/*.py", 40), ("runtime/Mariliz.Application/**/*.cs", 80),
            ("desktop/ui/src/**/*.ts", 50), ("desktop/ui/src/**/*.tsx", 50),
        ):
            for file in sorted(REPO.glob(pattern))[:limit]:
                text = file.read_text(encoding="utf-8", errors="replace")[: rag.MAX_TEXT_CHARS]
                if text.strip():
                    sources.append(_source(file.relative_to(REPO).as_posix(), text))
        if len(sources) < 50:
            self.skipTest("o repositório não está inteiro nesta cópia")
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            with _connect(root) as conn:
                table = _table(conn)
                self.assertGreater(len(table), 500)
                self.assertEqual(table, _compat(conn))


class RowsBelongToTheFile(unittest.TestCase):
    def _two_files(self, root: str, a_text: str = "import { b } from './b';\nexport const a = b;\n") -> None:
        rag.sync(root, PROJECT, [_source("src/a.ts", a_text), _source("src/b.ts", "export const b = 1;\n")])

    def test_reindexar_um_arquivo_refaz_so_as_linhas_dele(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._two_files(root)
            with _connect(root) as conn:
                before_b, before_a = _owned(conn, "src/b.ts"), _owned(conn, "src/a.ts")
            self._two_files(root, "import { b } from './b';\nimport { c } from './c';\nexport const a = b + c;\n")
            with _connect(root) as conn:
                after_b, after_a = _owned(conn, "src/b.ts"), _owned(conn, "src/a.ts")
                self.assertEqual(before_b, after_b)
                self.assertNotEqual(before_a, after_a)
                self.assertEqual(len(before_a["edges"]) + 1, len(after_a["edges"]))
                self.assertEqual(_table(conn), _compat(conn))

    def test_remover_um_arquivo_apaga_nos_arestas_e_evidencia_dele(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._two_files(root)
            with _connect(root) as conn:
                edge = conn.execute("SELECT id FROM graph_edges WHERE owner_file = 'src/a.ts'").fetchone()[0]
                conn.execute("INSERT INTO edge_evidence(edge_id, file, start_line, end_line, snippet_hash) VALUES (?, 'src/a.ts', 1, 1, 'x')", (edge,))
                conn.commit()
            rag.sync(root, PROJECT, [_source("src/b.ts", "export const b = 1;\n")])
            with _connect(root) as conn:
                self.assertEqual({"edges": [], "nodes": []}, _owned(conn, "src/a.ts"))
                self.assertEqual(0, conn.execute("SELECT COUNT(*) FROM edge_evidence").fetchone()[0])
                self.assertTrue(_owned(conn, "src/b.ts")["nodes"])
                self.assertEqual(_table(conn), _compat(conn))

    def test_nada_muda_quando_nada_mudou(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._two_files(root)
            with _connect(root) as conn:
                before = conn.execute("SELECT * FROM graph_edges ORDER BY id").fetchall(), conn.execute("SELECT * FROM nodes ORDER BY id").fetchall()
            self._two_files(root)
            with _connect(root) as conn:
                self.assertEqual(before, (conn.execute("SELECT * FROM graph_edges ORDER BY id").fetchall(), conn.execute("SELECT * FROM nodes ORDER BY id").fetchall()))

    def test_o_id_da_aresta_e_estavel_entre_reindexacoes(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._two_files(root)
            with _connect(root) as conn:
                before = {row[0] for row in conn.execute("SELECT id FROM graph_edges WHERE owner_file = 'src/a.ts'")}
            self._two_files(root, "import { b } from './b';\n// outro comentário\nexport const a = b;\n")
            with _connect(root) as conn:
                self.assertEqual(before, {row[0] for row in conn.execute("SELECT id FROM graph_edges WHERE owner_file = 'src/a.ts'")})


class Classes(unittest.TestCase):
    def test_extrator_confianca_e_destinos(self) -> None:
        domain = "namespace Loja.Dominio;\npublic class Pedido {}\n"
        app = "using Loja.Dominio;\nnamespace Loja.App;\npublic class Fecha { Pedido p; }\n"
        jvm = "package loja.dominio;\npublic class Cliente {}\n"
        sources = [
            _source("src/Pedido.cs", domain), _source("src/Fecha.cs", app), _source("src/Cliente.java", jvm),
            _source("test/PedidoTests.cs", "public class PedidoTests {}\n"), *_links(),
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            rag.sync(root, PROJECT, sources, scope="activity")
            with _connect(root) as conn:
                self.assertEqual(
                    {("uses", "inferred", LEXICAL), ("tests", "inferred", LEXICAL),
                     ("touches", "extracted", graph_rows.ENGINE_EXTRACTOR), ("violates", "broken", graph_rows.ENGINE_EXTRACTOR),
                     ("anchors", "declared", graph_rows.ENGINE_EXTRACTOR), ("changes", "declared", graph_rows.ENGINE_EXTRACTOR),
                     ("includes", "declared", graph_rows.ENGINE_EXTRACTOR)},
                    set(conn.execute("SELECT kind, confidence, extractor FROM graph_edges")),
                )
                # Os arquivos e os links de análise criaram a revisão 1; os commits não entram na linha do tempo e levam a que já existe.
                self.assertEqual({(1, 1)}, set(conn.execute("SELECT first_revision, last_revision FROM graph_edges")))
                missing = conn.execute(
                    "SELECT COUNT(*) FROM graph_edges g WHERE NOT EXISTS (SELECT 1 FROM nodes n WHERE n.id = g.source_id AND n.kind = 'file')"
                ).fetchone()[0]
                self.assertEqual(0, missing)
                # Chave bruta: a ligação continua na consulta, então o destino por chave fica nulo.
                self.assertEqual(
                    (0, 1),
                    conn.execute(
                        "SELECT SUM(target_id IS NOT NULL), COUNT(*) > 0 FROM graph_edges WHERE target_key LIKE 'cs:%' OR target_key LIKE 'path:%' OR target_key LIKE 'jvm:%'"
                    ).fetchone(),
                )
                # Caminho cru: o destino é o nó de arquivo, de id determinístico.
                self.assertEqual(
                    {("touches", "file:src/a.ts"), ("touches", "file:src/b.ts"), ("violates", "file:src/a.ts"), ("anchors", "file:src/b.ts"),
                     ("changes", "file:src/a.ts"), ("includes", "file:src/b.ts")},
                    set(conn.execute("SELECT kind, target_id FROM graph_edges WHERE target_id IS NOT NULL")),
                )
                self.assertEqual(2, conn.execute("SELECT weight FROM graph_edges WHERE kind = 'touches' AND target_key = 'src/a.ts'").fetchone()[0])
                self.assertIsNone(conn.execute("SELECT name FROM sqlite_master WHERE name = 'edge_candidates'").fetchone())

    def test_todo_tipo_de_aresta_do_indice_tem_classe_registrada(self) -> None:
        self.assertLessEqual({"imports", "uses", "tests", rag.TOUCHES, *rag.LINK_KINDS}, set(graph_rows.CONFIDENCE_BY_KIND))
        # Só a gravação afirma estas; as outras dependem de análise semântica, da ligação ou de uma pessoa.
        self.assertLessEqual(set(graph_rows.CONFIDENCE_BY_KIND.values()), {"extracted", "inferred", "declared", "broken"})
        self.assertEqual("inferred", graph_rows.DEFAULT_CONFIDENCE)

    def test_o_id_nao_depende_do_extrator(self) -> None:
        self.assertEqual(graph_rows.edge_id("imports", "file:a.ts", "path:b"), graph_rows.edge_id("imports", "file:a.ts", "path:b"))
        self.assertNotEqual(graph_rows.edge_id("imports", "file:a.ts", "path:b"), graph_rows.edge_id("uses", "file:a.ts", "path:b"))

    def test_nos_de_simbolo_dos_tipos_declarados(self) -> None:
        sources = [
            _source("src/Pedido.cs", "namespace Loja.Dominio;\npublic class Pedido {}\n"),
            _source("src/Cliente.java", "package loja.dominio;\npublic class Cliente {}\n"),
            _source("src/a.ts", "export const a = 1;\n"),
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            with _connect(root) as conn:
                symbols = set(conn.execute("SELECT qualified_name, file, language, module_id FROM nodes WHERE kind = 'symbol'"))
                self.assertEqual({("Loja.Dominio.Pedido", "src/Pedido.cs", "csharp", "src"), ("loja.dominio.Cliente", "src/Cliente.java", "java", "src")}, symbols)
                self.assertEqual(3, conn.execute("SELECT COUNT(*) FROM nodes WHERE kind = 'file'").fetchone()[0])
                self.assertEqual("live", conn.execute("SELECT DISTINCT status FROM nodes").fetchone()[0])


class DartKeys(unittest.TestCase):
    def test_chaves_dart_e_pubspec_ficam_na_aresta_e_na_visao(self) -> None:
        sources = [
            _source("app/pubspec.yaml", "name: loja\nversion: 1.0.0\n"),
            _source("app/lib/modelo/pedido.dart", "class Pedido {}\n"),
            _source("app/lib/tela.dart", "import 'package:loja/modelo/pedido.dart';\nimport 'util.dart';\nclass Tela {}\n"),
            _source("app/lib/util.dart", "class Util {}\n"),
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            with _connect(root) as conn:
                self.assertIn(("app/lib/tela.dart", "imports", "dart:modelo/pedido"), _compat(conn))
                self.assertEqual(_table(conn), _compat(conn))
                self.assertEqual(
                    {"dart:modelo/pedido"},
                    {key for (key,) in conn.execute("SELECT target_key FROM graph_edges WHERE target_key LIKE 'dart:%'")},
                )
                self.assertEqual(
                    ("app", 1),
                    conn.execute("SELECT scope, COUNT(*) FROM provides WHERE key = 'dart:modelo/pedido'").fetchone(),
                )
                # Chave de apelido do arquivo: só o nó de arquivo, nenhum nó de símbolo por prefixo ``dart``.
                self.assertEqual(0, conn.execute("SELECT COUNT(*) FROM nodes WHERE kind = 'symbol' AND file LIKE 'app/%'").fetchone()[0])
                self.assertEqual("yaml", conn.execute("SELECT language FROM nodes WHERE id = 'file:app/pubspec.yaml'").fetchone()[0])


class UnknownPrefixes(unittest.TestCase):
    def _conn(self) -> sqlite3.Connection:
        conn = sqlite3.connect(":memory:")
        self.addCleanup(conn.close)
        store.ensure(conn)
        return conn

    def test_um_prefixo_que_nenhum_extrator_emite_funciona_sem_registro(self) -> None:
        conn = self._conn()
        found = Relations(provides=[("dart:pacote/a.dart", ""), ("dart:Widget", "pacote")], edges=[("imports", "dart:pacote/b.dart"), ("imports", "dart:pacote/b.dart")])
        graph_rows.write(conn, "lib/a.dart", "dart", "lib", found, [])
        self.assertEqual([("lib/a.dart", "imports", "dart:pacote/b.dart")] * 2, sorted(conn.execute("SELECT * FROM edges_compat")))
        self.assertEqual([(graph_rows.UNATTRIBUTED_EXTRACTOR, "extracted")], list(conn.execute("SELECT extractor, confidence FROM graph_edges")))
        self.assertEqual([("file",)], list(conn.execute("SELECT kind FROM nodes")))

    def test_registrar_o_prefixo_so_acrescenta_o_no_de_simbolo(self) -> None:
        conn = self._conn()
        found = Relations(provides=[("dart:Widget", "pacote")], edges=[("imports", "dart:pacote/b.dart")])
        with mock.patch.object(graph_rows, "SYMBOL_PREFIXES", frozenset({"cs", "jvm", "dart"})):
            graph_rows.write(conn, "lib/a.dart", "dart", "lib", found, [])
        self.assertEqual({("file", "lib/a.dart"), ("symbol", "pacote.Widget")}, set(conn.execute("SELECT kind, qualified_name FROM nodes")))
        self.assertEqual([("lib/a.dart", "imports", "dart:pacote/b.dart")], list(conn.execute("SELECT * FROM edges_compat")))


_V5 = """
    CREATE TABLE documents (path TEXT PRIMARY KEY, content_hash TEXT NOT NULL, version INTEGER NOT NULL, language TEXT NOT NULL,
        module TEXT NOT NULL, indexed_at TEXT NOT NULL, technologies TEXT NOT NULL DEFAULT '');
    CREATE TABLE edges (source TEXT NOT NULL, kind TEXT NOT NULL, target TEXT NOT NULL);
    CREATE TABLE index_meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);
    PRAGMA user_version = 5;
"""


class Migration(unittest.TestCase):
    def _old_index(self, root: str) -> Path:
        path = store.index_file(root, PROJECT)
        path.parent.mkdir(parents=True)
        conn = sqlite3.connect(path)
        conn.executescript(_V5)
        conn.execute("INSERT INTO documents VALUES ('antigo.ts', ?, 1, 'typescript', '', '2026-01-01T00:00:00+00:00', '')", ("a" * 64,))
        conn.execute("INSERT INTO edges VALUES ('antigo.ts', 'imports', 'path:velho')")
        conn.commit()
        conn.close()
        return path

    def test_indice_da_versao_5_e_apagado_e_refeito(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            path = self._old_index(root)
            self.assertEqual(10, store.SCHEMA_VERSION)
            store.prepare_for_write(root, path)
            self.assertEqual([], rag.manifest(root, PROJECT))
            rag.sync(root, PROJECT, [_source("src/a.ts", "import { b } from './b';\n"), _source("src/b.ts", "export const b = 1;\n")])
            with _connect(root) as conn:
                self.assertEqual(store.SCHEMA_VERSION, conn.execute("PRAGMA user_version").fetchone()[0])
                self.assertEqual({"src/a.ts", "src/b.ts"}, {row[0] for row in conn.execute("SELECT path FROM documents")})
                self.assertEqual(0, conn.execute("SELECT COUNT(*) FROM edges WHERE target = 'path:velho'").fetchone()[0])
                self.assertGreater(conn.execute("SELECT COUNT(*) FROM graph_edges").fetchone()[0], 0)
                self.assertEqual(_table(conn), _compat(conn))

    def test_indice_da_versao_6_com_valores_provisorios_tambem_e_refeito(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            path = self._old_index(root)
            conn = sqlite3.connect(path)
            conn.execute("PRAGMA user_version = 6")
            conn.commit()
            conn.close()
            rag.sync(root, PROJECT, [_source("src/a.ts", "import { b } from './b';\n"), _source("src/b.ts", "export const b = 1;\n")])
            with _connect(root) as conn:
                self.assertEqual(store.SCHEMA_VERSION, conn.execute("PRAGMA user_version").fetchone()[0])
                self.assertEqual({("extracted", LEXICAL)}, set(conn.execute("SELECT confidence, extractor FROM graph_edges WHERE kind = 'imports'")))
                self.assertEqual(1, conn.execute("SELECT COUNT(*) FROM edge_evidence").fetchone()[0])

    def test_o_indice_legado_continua_sendo_removido(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            legacy = Path(root) / PROJECT / "index.sqlite"
            legacy.parent.mkdir(parents=True)
            legacy.write_bytes(b"antigo")
            path = store.index_file(root, PROJECT)
            store.prepare_for_write(root, path)
            self.assertFalse(legacy.exists())
            self.assertTrue(path.parent.is_dir())

    def test_o_esquema_pronto_nao_muda_ao_abrir_de_novo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source("src/a.ts", "export const a = 1;\n")])
            with _connect(root) as conn:
                before = conn.execute("SELECT type, name, sql FROM sqlite_master ORDER BY name").fetchall()
            rag.manifest(root, PROJECT)
            with _connect(root) as conn:
                self.assertEqual(before, conn.execute("SELECT type, name, sql FROM sqlite_master ORDER BY name").fetchall())


if __name__ == "__main__":
    unittest.main()
