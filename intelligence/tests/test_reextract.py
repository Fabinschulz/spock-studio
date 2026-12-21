"""A reextração por linguagem (``index.sync`` com o mesmo texto e um extrator de versão nova), o que o ``manifest`` diz sobre ela, e a
conferência por amostragem (``knowledge.reconcile``)."""

import hashlib
import re
import sqlite3
import tempfile
import unittest
from contextlib import contextmanager
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401

from knowledge import extract as layers
from knowledge import index as rag
from knowledge import reconcile, revisions, store
from knowledge.extract import DartExtractor, LexicalExtractor

PROJECT = "p-0123456789ab"
TS_A = "import { b } from './b';\nexport const a = b;\n"
TS_B = "export const b = 1;\n"
DART_ONE = "import 'two.dart';\nclass One {}\n"
DART_TWO = "class Two {}\n"


def _source(path: str, text: str, with_text: bool = True) -> dict:
    item = {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest()}
    if with_text:
        item["text"] = text
    return item


def _project(with_text: bool = True) -> list[dict]:
    return [
        _source("src/a.ts", TS_A, with_text), _source("src/b.ts", TS_B, with_text),
        _source("lib/one.dart", DART_ONE, with_text), _source("lib/two.dart", DART_TWO, with_text),
    ]


@contextmanager
def _connect(root: str):
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
    finally:
        conn.close()


def _rows(root: str, sql: str) -> list:
    with _connect(root) as conn:
        return list(conn.execute(sql))


class LanguageReextraction(unittest.TestCase):
    def test_so_os_arquivos_da_linguagem_cujo_extrator_mudou_sao_extraidos_de_novo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            seen: list[str] = []
            real = rag.extract

            def spy(path, text, *args, **kwargs):
                seen.append(path)
                return real(path, text, *args, **kwargs)

            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1), mock.patch.object(rag, "extract", spy):
                result = rag.sync(root, PROJECT, _project())

            self.assertEqual(["lib/one.dart", "lib/two.dart"], sorted(seen))
            self.assertEqual((2, 2, 0), (result["updated"], result["unchanged"], result["pending"]))

    def test_depois_do_lote_o_fts_tem_os_mesmos_trechos_e_a_busca_continua_achando(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            before = _rows(root, "SELECT chunk_id FROM chunks_fts ORDER BY chunk_id")
            with mock.patch.object(LexicalExtractor, "version", LexicalExtractor.version + 1):
                rag.sync(root, PROJECT, _project())

            self.assertEqual(before, _rows(root, "SELECT chunk_id FROM chunks_fts ORDER BY chunk_id"))
            self.assertEqual(_rows(root, "SELECT COUNT(*) FROM chunks"), _rows(root, "SELECT COUNT(*) FROM chunks_fts"))
            self.assertEqual(
                [("src/b.ts",)], _rows(root, "SELECT DISTINCT path FROM chunks WHERE chunk_id IN (SELECT chunk_id FROM chunks_fts WHERE chunks_fts MATCH 'export const b') AND path = 'src/b.ts'"))

    def test_o_documento_que_o_banco_recusa_no_lote_fica_como_estava_e_os_outros_seguem(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            real = rag._replace

            def refuse_b(conn, project_id, item, *args, **kwargs):
                if item["path"] == "src/b.ts":
                    real(conn, project_id, item, *args, **kwargs)
                    raise sqlite3.IntegrityError("recusado")
                return real(conn, project_id, item, *args, **kwargs)

            with mock.patch.object(LexicalExtractor, "version", LexicalExtractor.version + 1), mock.patch.object(rag, "_replace", refuse_b):
                result = rag.sync(root, PROJECT, _project())

            self.assertFalse(result["valid"])
            # O FTS sai junto com o documento dentro do mesmo savepoint: recusado, nada dele se perde, nem a busca.
            self.assertEqual(_rows(root, "SELECT COUNT(*) FROM chunks"), _rows(root, "SELECT COUNT(*) FROM chunks_fts"))
            self.assertEqual([("src/b.ts",)], _rows(root, "SELECT DISTINCT path FROM chunks WHERE path = 'src/b.ts'"))
            # Continua marcado: a próxima atualização tenta de novo, e só ele.
            with mock.patch.object(LexicalExtractor, "version", LexicalExtractor.version + 1):
                marked = {item["path"] for item in rag.manifest(root, PROJECT) if item["hash"].endswith(rag.STALE_MARK)}
                again = rag.sync(root, PROJECT, _project())
            self.assertEqual({"src/b.ts"}, marked)
            self.assertTrue(again["valid"])
            self.assertEqual((1, 0), (again["updated"], again["pending"]))

    def test_o_documento_guarda_o_resumo_dos_extratores_da_linguagem_dele(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            before = dict(_rows(root, "SELECT path, extractor_fp FROM documents"))
            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                after_bump = layers.fingerprint("dart")
                rag.sync(root, PROJECT, _project())
            after = dict(_rows(root, "SELECT path, extractor_fp FROM documents"))

            self.assertEqual(layers.fingerprint("typescript"), before["src/a.ts"])
            self.assertEqual(layers.fingerprint("dart"), before["lib/one.dart"])
            self.assertNotEqual(before["lib/one.dart"], after_bump)
            self.assertEqual(after_bump, after["lib/one.dart"])
            self.assertEqual(before["src/a.ts"], after["src/a.ts"])

    def test_uma_camada_que_atende_varias_linguagens_refaz_todas_elas(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            with mock.patch.object(LexicalExtractor, "version", LexicalExtractor.version + 1):
                result = rag.sync(root, PROJECT, _project())

            self.assertEqual((2, 2), (result["updated"], result["unchanged"]))

    def test_a_linha_do_tempo_nao_zera_quando_o_conjunto_de_arestas_e_o_mesmo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            revision = revisions.current(root, PROJECT)
            events = _rows(root, "SELECT COUNT(*) FROM edge_events")
            stamps = _rows(root, "SELECT owner_file, first_revision, last_revision FROM graph_edges ORDER BY owner_file, id")

            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                rag.sync(root, PROJECT, _project())

            self.assertEqual(revision, revisions.current(root, PROJECT))
            self.assertEqual(events, _rows(root, "SELECT COUNT(*) FROM edge_events"))
            self.assertEqual(stamps, _rows(root, "SELECT owner_file, first_revision, last_revision FROM graph_edges ORDER BY owner_file, id"))

    def test_uma_aresta_realmente_nova_vira_evento_e_a_antiga_continua_na_revisao_um(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            real = rag.extract

            def richer(path, text, *args, **kwargs):
                found = real(path, text, *args, **kwargs)
                if path == "lib/one.dart":
                    found.edges.append(("imports", "dart:lib/novo.dart"))
                return found

            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1), mock.patch.object(rag, "extract", richer):
                rag.sync(root, PROJECT, _project())

            self.assertEqual(2, revisions.current(root, PROJECT)["revision"])
            self.assertEqual(
                [("imports", "dart:lib/novo.dart", 2)],
                _rows(root, "SELECT kind, target_key, first_revision FROM graph_edges WHERE owner_file = 'lib/one.dart' AND target_key LIKE '%novo%'"),
            )
            self.assertEqual({1}, {row[0] for row in _rows(root, "SELECT first_revision FROM graph_edges WHERE owner_file = 'src/a.ts'")})

    def test_a_versao_do_documento_nao_sobe(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                rag.sync(root, PROJECT, _project())

            self.assertEqual({1}, {row[0] for row in _rows(root, "SELECT version FROM documents")})

    def test_sem_o_texto_nada_e_refeito_e_o_arquivo_fica_pendente(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            before = _rows(root, "SELECT path, extractor_fp, indexed_at FROM documents ORDER BY path")
            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                result = rag.sync(root, PROJECT, _project(with_text=False))

            self.assertEqual((0, 2, 2), (result["updated"], result["unchanged"], result["pending"]))
            self.assertEqual(before, _rows(root, "SELECT path, extractor_fp, indexed_at FROM documents ORDER BY path"))

    def test_o_lote_limita_o_que_um_sync_refaz_e_o_seguinte_continua(self) -> None:
        sources = [_source(f"lib/f{i}.dart", f"class C{i} {{}}\n") for i in range(5)]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1), mock.patch.object(rag, "REEXTRACT_BATCH", 2):
                first = rag.sync(root, PROJECT, sources)
                self.assertEqual((2, 0, 3), (first["updated"], first["unchanged"], first["pending"]))
                self.assertEqual(3, sum(1 for row in rag.manifest(root, PROJECT) if row["hash"].endswith(rag.STALE_MARK)))
                second = rag.sync(root, PROJECT, sources)
                third = rag.sync(root, PROJECT, sources)
                fourth = rag.sync(root, PROJECT, sources)
                left = sum(1 for row in rag.manifest(root, PROJECT) if row["hash"].endswith(rag.STALE_MARK))

            self.assertEqual((2, 1), (second["updated"], second["pending"]))
            self.assertEqual((1, 0), (third["updated"], third["pending"]))
            self.assertEqual((0, 0), (fourth["updated"], fourth["pending"]))
            self.assertEqual(0, left)

    def test_o_manifest_marca_o_hash_do_que_foi_extraido_por_extrator_antigo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            clean = {row["path"]: row["hash"] for row in rag.manifest(root, PROJECT)}
            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                marked = {row["path"]: row["hash"] for row in rag.manifest(root, PROJECT)}

            self.assertEqual(clean["src/a.ts"], marked["src/a.ts"])
            for path in ("lib/one.dart", "lib/two.dart"):
                self.assertEqual(clean[path] + rag.STALE_MARK, marked[path])
                self.assertIsNone(re.fullmatch(r"[0-9a-f]{64}", marked[path]))
                self.assertNotEqual(hashlib.sha256(DART_TWO.encode()).hexdigest(), marked[path])

    def test_um_arquivo_que_mudou_e_tem_o_extrator_velho_sai_com_a_versao_nova_e_o_extrator_novo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            changed = DART_TWO + "class Three {}\n"
            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                rag.sync(root, PROJECT, [_source("lib/two.dart", changed)])
                fp = layers.fingerprint("dart")

            self.assertEqual((2, fp), _rows(root, "SELECT version, extractor_fp FROM documents WHERE path = 'lib/two.dart'")[0])

    def test_o_historico_de_commits_nao_e_afetado(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            commit = {"path": "@activity/abc.md", "hash": "a" * 64, "text": "Data: 2026-01-01\nUm commit\n", "touches": ["src/a.ts"]}
            rag.sync(root, PROJECT, [commit], scope="activity")
            with mock.patch.object(LexicalExtractor, "version", LexicalExtractor.version + 1):
                result = rag.sync(root, PROJECT, [commit], scope="activity")
                marked = [row for row in rag.manifest(root, PROJECT) if row["path"].startswith("@activity/")]

            self.assertEqual((0, 1, 0), (result["updated"], result["unchanged"], result["pending"]))
            self.assertEqual("a" * 64, marked[0]["hash"])


class Reconciliation(unittest.TestCase):
    def _indexed(self, project: Path, root: str, files: dict[str, str]) -> None:
        for name, text in files.items():
            target = project / name
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(text.encode("utf-8"))
        rag.sync(root, PROJECT, [_source(name, text) for name, text in files.items()])

    def test_um_indice_integro_nao_tem_divergencia(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self._indexed(Path(work), root, {"src/a.ts": TS_A, "src/b.ts": TS_B, "lib/one.dart": DART_ONE})

            report = reconcile.reconcile(root, PROJECT, work, sample=10, seed=1)

            self.assertEqual((3, 3, []), (report["sampled"], report["compared"], report["divergent"]))

    def test_acha_a_divergencia_plantada_em_provides_arestas_e_escopos(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self._indexed(Path(work), root, {"src/a.ts": TS_A, "src/b.ts": TS_B})
            with _connect(root) as conn:
                conn.execute("DELETE FROM graph_edges WHERE owner_file = 'src/a.ts'")
                conn.execute("INSERT INTO provides(key, scope, path) VALUES ('py:fantasma', '', 'src/b.ts')")
                conn.execute("INSERT INTO scopes(path, namespace) VALUES ('src/b.ts', 'Fantasma')")
                conn.commit()

            report = reconcile.reconcile(root, PROJECT, work, sample=10, seed=1)

            found = {item["path"]: item for item in report["divergent"]}
            self.assertEqual({"src/a.ts", "src/b.ts"}, set(found))
            self.assertEqual({"added": [["imports", "path:src/b"]], "removed": []}, found["src/a.ts"]["edges"])
            self.assertEqual(["py:fantasma", ""], found["src/b.ts"]["provides"]["removed"][0])
            self.assertEqual(["Fantasma"], found["src/b.ts"]["scopes"]["removed"])
            self.assertEqual(2, report["compared"])

    def test_a_amostra_respeita_o_tamanho_e_a_semente(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self._indexed(Path(work), root, {f"src/f{i}.ts": f"export const v{i} = {i};\n" for i in range(12)})

            first = reconcile.reconcile(root, PROJECT, work, sample=4, seed=7)
            again = reconcile.reconcile(root, PROJECT, work, sample=4, seed=7)
            everything = reconcile.reconcile(root, PROJECT, work, sample=100)

            self.assertEqual((4, 4), (first["sampled"], first["compared"]))
            self.assertEqual(first, again)
            self.assertEqual(12, everything["sampled"])

    def test_arquivo_que_mudou_desde_a_indexacao_nao_e_divergencia(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self._indexed(Path(work), root, {"src/a.ts": TS_A, "src/b.ts": TS_B})
            (Path(work) / "src/a.ts").write_text("export const novo = 1;\n", encoding="utf-8")

            report = reconcile.reconcile(root, PROJECT, work, sample=10, seed=1)

            self.assertEqual((["src/a.ts"], 1, []), (report["changed"], report["compared"], report["divergent"]))

    def test_extrator_antigo_e_arquivo_ausente_ficam_em_listas_proprias(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self._indexed(Path(work), root, {"src/a.ts": TS_A, "lib/one.dart": DART_ONE})
            (Path(work) / "src/a.ts").unlink()

            with mock.patch.object(DartExtractor, "version", DartExtractor.version + 1):
                report = reconcile.reconcile(root, PROJECT, work, sample=10, seed=1)

            self.assertEqual((["lib/one.dart"], ["src/a.ts"], 0), (report["outdated"], report["unreadable"], report["compared"]))

    def test_o_texto_pode_vir_de_quem_chama_e_um_caminho_fora_da_pasta_nao_e_lido(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self._indexed(Path(work), root, {"src/a.ts": TS_A})

            given = reconcile.reconcile(root, PROJECT, None, sample=5, texts={"src/a.ts": TS_A})
            unreadable = reconcile.reconcile(root, PROJECT, None, sample=5)
            with _connect(root) as conn:
                conn.execute("UPDATE documents SET path = '../fora.ts' WHERE path = 'src/a.ts'")
                conn.commit()
            outside = reconcile.reconcile(root, PROJECT, work, sample=5)

            self.assertEqual(1, given["compared"])
            self.assertEqual(["src/a.ts"], unreadable["unreadable"])
            self.assertEqual(["../fora.ts"], outside["unreadable"])

    def test_sem_indice_ou_sem_amostra_devolve_vazio(self) -> None:
        with tempfile.TemporaryDirectory() as root, tempfile.TemporaryDirectory() as work:
            self.assertEqual(0, reconcile.reconcile(root, PROJECT, work)["sampled"])
            self._indexed(Path(work), root, {"src/a.ts": TS_A})
            self.assertEqual(0, reconcile.reconcile(root, PROJECT, work, sample=0)["sampled"])


class Revision(unittest.TestCase):
    def test_o_resumo_de_extratores_gravado_e_o_que_o_motor_conhece(self) -> None:
        source = (Path(__file__).resolve().parents[1] / "knowledge" / "extract" / "__init__.py").read_text(encoding="utf-8")
        declared = re.search(r'^REVISION = "([0-9a-f]{12})"$', source, re.MULTILINE)

        self.assertIsNotNone(declared)
        self.assertEqual(layers.fingerprint(), declared.group(1), "uma camada mudou de versão: atualize REVISION e ExtractorRevision no motor")


if __name__ == "__main__":
    unittest.main()
