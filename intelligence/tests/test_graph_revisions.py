"""A linha do tempo do grafo: uma revisão por ``sync`` que mudou o grafo, eventos só das arestas que entraram ou saíram, carimbos de
revisão nas linhas, retenção das últimas 200 revisões com resumo mensal, e a leitura em ``knowledge.revisions``."""

import hashlib
import sqlite3
import tempfile
import unittest
from contextlib import contextmanager
from datetime import datetime, timedelta, timezone
from unittest import mock

import _paths  # noqa: F401

from knowledge import extract as layers
from knowledge import index as rag
from knowledge import revisions, store, timeline
from knowledge.extract import LexicalExtractor

PROJECT = "p-0123456789ab"
A_IMPORTS_B = "import { b } from './b';\nexport const a = b;\n"
B = "export const b = 1;\n"


def _source(path: str, text: str, **links: list[str]) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text, **links}


@contextmanager
def _connect(root: str):
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
    finally:
        conn.close()


def _revision_count(root: str) -> int:
    with _connect(root) as conn:
        return conn.execute("SELECT COUNT(*) FROM graph_revisions").fetchone()[0]


def _at(day: int) -> datetime:
    return datetime(2026, 1, 1, 12, 0, tzinfo=timezone.utc) + timedelta(days=day)


def _pair(a_text: str = A_IMPORTS_B) -> list[dict]:
    return [_source("src/a.ts", a_text), _source("src/b.ts", B)]


class RevisionRises(unittest.TestCase):
    def test_sobe_so_quando_algo_muda(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self.assertIsNone(revisions.current(root, PROJECT))
            rag.sync(root, PROJECT, _pair(), head="abc123", now=_at(0))
            first = revisions.current(root, PROJECT)
            self.assertEqual(
                {"revision": 1, "head": "abc123", "extractorsHash": layers.fingerprint(), "createdAt": "2026-01-01T12:00:00+00:00", "nodes": 2, "edges": 1},
                first,
            )
            # Nada mudou: a lista inteira de novo não cria revisão.
            rag.sync(root, PROJECT, _pair(), now=_at(1))
            self.assertEqual(first, revisions.current(root, PROJECT))
            # O arquivo mudou, mas as arestas e os nós são os mesmos: o grafo não mudou, e nenhuma linha ganha outro carimbo.
            rag.sync(root, PROJECT, _pair(A_IMPORTS_B + "// só um comentário\n"), now=_at(2))
            self.assertEqual(first, revisions.current(root, PROJECT))
            with _connect(root) as conn:
                self.assertEqual({(1, 1)}, set(conn.execute("SELECT first_revision, last_revision FROM graph_edges")))
                self.assertEqual(1, conn.execute("SELECT COUNT(*) FROM edge_events").fetchone()[0])
            # Uma aresta nova muda o grafo.
            rag.sync(root, PROJECT, _pair(A_IMPORTS_B + "import { c } from './c';\n"), head="def456", now=_at(3))
            second = revisions.current(root, PROJECT)
            self.assertEqual((2, "def456", 2), (second["revision"], second["head"], second["edges"]))

    def test_sem_head_a_revisao_guarda_texto_vazio(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair())
            self.assertEqual("", revisions.current(root, PROJECT)["head"])

    def test_um_arquivo_novo_sem_arestas_tambem_muda_o_grafo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source("docs/a.md", "# A\n")], now=_at(0))
            rag.sync(root, PROJECT, [_source("docs/a.md", "# A\n"), _source("docs/b.md", "# B\n")], now=_at(1))
            current = revisions.current(root, PROJECT)
            self.assertEqual((2, 2, 0), (current["revision"], current["nodes"], current["edges"]))
            self.assertEqual({"added": [], "removed": []}, {key: revisions.since(root, PROJECT, 0)[key] for key in ("added", "removed")})

    def test_varios_arquivos_no_mesmo_sync_dividem_uma_revisao(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            rag.sync(
                root, PROJECT,
                [_source("src/a.ts", A_IMPORTS_B + "import { c } from './c';\n"), _source("src/b.ts", "import { c } from './c';\nexport const b = c;\n"),
                 _source("src/c.ts", "export const c = 1;\n")],
                now=_at(1),
            )
            with _connect(root) as conn:
                self.assertEqual([(1,), (2,)], list(conn.execute("SELECT revision FROM graph_revisions")))
                self.assertEqual([(2, "added", 2)], list(conn.execute("SELECT revision, event, COUNT(*) FROM edge_events WHERE revision = 2 GROUP BY 1, 2")))

    def test_a_base_sozinha_nao_e_revisao(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [], now=_at(0))
            self.assertIsNone(revisions.current(root, PROJECT))

    def test_commits_nao_entram_na_linha_do_tempo(self) -> None:
        commits = [_source("@activity/abc.md", "# Commit abc\nData: 2026-01-02\n", touches=["src/a.ts", "src/b.ts"])]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            rag.sync(root, PROJECT, commits, scope="activity", keep=10, now=_at(1))
            self.assertEqual(1, revisions.current(root, PROJECT)["revision"])
            rag.sync(root, PROJECT, [], scope="activity", remove=("@activity/abc.md",), now=_at(2))
            with _connect(root) as conn:
                self.assertEqual(1, conn.execute("SELECT COUNT(*) FROM graph_revisions").fetchone()[0])
                self.assertEqual({"imports"}, {row[0] for row in conn.execute("SELECT kind FROM edge_events")})
            # Os commits levam a revisão que já existe, e a contagem da revisão não os inclui.
            rag.sync(root, PROJECT, commits, scope="activity", now=_at(3))
            with _connect(root) as conn:
                self.assertEqual({(1, 1)}, set(conn.execute("SELECT first_revision, last_revision FROM graph_edges WHERE kind = 'touches'")))
            self.assertEqual((2, 1), (revisions.current(root, PROJECT)["nodes"], revisions.current(root, PROJECT)["edges"]))

    def test_o_prefixo_dos_commits_e_o_do_indice(self) -> None:
        self.assertEqual(rag.ACTIVITY_PREFIX, timeline.UNTRACKED_PREFIX)


class Events(unittest.TestCase):
    def test_added_ao_criar_e_removed_ao_apagar_o_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            created = revisions.since(root, PROJECT, 0)
            self.assertEqual([], created["removed"])
            self.assertEqual(1, created["addedCount"])
            item = created["added"][0]
            self.assertEqual((1, "imports", "src/a.ts"), (item["revision"], item["kind"], item["source"]))
            self.assertTrue(item["targetKey"].startswith("path:") and item["targetKey"].endswith("b"), item["targetKey"])
            rag.sync(root, PROJECT, [_source("src/b.ts", B)], now=_at(1))
            gone = revisions.since(root, PROJECT, 1)
            self.assertEqual([(2, "imports", "src/a.ts", item["targetKey"], item["edgeId"])],
                             [(r["revision"], r["kind"], r["source"], r["targetKey"], r["edgeId"]) for r in gone["removed"]])
            self.assertEqual({"imports": {"added": 0, "removed": 1}}, gone["byKind"])
            with _connect(root) as conn:
                self.assertEqual(0, conn.execute("SELECT COUNT(*) FROM graph_edges WHERE owner_file = 'src/a.ts'").fetchone()[0])
                self.assertEqual(2, conn.execute("SELECT nodes FROM graph_revisions WHERE revision = 1").fetchone()[0])
                self.assertEqual(1, conn.execute("SELECT nodes FROM graph_revisions WHERE revision = 2").fetchone()[0])

    def test_removed_ao_editar_para_tirar_a_relacao(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            rag.sync(root, PROJECT, _pair("export const a = 1;\n"), now=_at(1))
            result = revisions.since(root, PROJECT, 1)
            self.assertEqual(([], 1, 2), ([r for r in result["added"]], result["removedCount"], revisions.current(root, PROJECT)["revision"]))
            self.assertEqual("src/a.ts", result["removed"][0]["source"])

    def test_so_a_posicao_mudou_nao_e_evento(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            with _connect(root) as conn:
                before = conn.execute("SELECT start_line FROM edge_evidence").fetchone()
            rag.sync(root, PROJECT, _pair("// linhas\n// que empurram\n// o import\n" + A_IMPORTS_B), now=_at(1))
            with _connect(root) as conn:
                after = conn.execute("SELECT start_line FROM edge_evidence").fetchone()
                self.assertEqual((before[0] + 3,), after)
                self.assertEqual(1, conn.execute("SELECT COUNT(*) FROM edge_events").fetchone()[0])
            self.assertEqual(1, revisions.current(root, PROJECT)["revision"])

    def test_extrator_que_sobe_de_versao_com_as_mesmas_arestas_nao_e_evento(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            with _connect(root) as conn:
                old = conn.execute("SELECT extractor FROM graph_edges WHERE kind = 'imports'").fetchone()[0]
            with mock.patch.object(LexicalExtractor, "version", LexicalExtractor.version + 1):
                rag.sync(root, PROJECT, _pair(A_IMPORTS_B + "// o arquivo mudou\n"), now=_at(1))
            with _connect(root) as conn:
                new = conn.execute("SELECT extractor FROM graph_edges WHERE kind = 'imports'").fetchone()[0]
                self.assertNotEqual(old, new)
                self.assertEqual(1, conn.execute("SELECT COUNT(*) FROM edge_events").fetchone()[0])
            self.assertEqual(1, revisions.current(root, PROJECT)["revision"])

    def test_o_saldo_cancela_quem_entrou_e_saiu_e_quem_saiu_e_voltou(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))  # 1: a importa b
            rag.sync(root, PROJECT, _pair(A_IMPORTS_B + "import { c } from './c';\n"), now=_at(1))  # 2: a importa c
            rag.sync(root, PROJECT, _pair("export const a = 1;\n"), now=_at(2))  # 3: a deixa de importar b e c
            rag.sync(root, PROJECT, _pair(), now=_at(3))  # 4: a volta a importar b
            result = revisions.since(root, PROJECT, 1)
            # b saiu na 3 e voltou na 4: igual ao que era depois da 1. c entrou na 2 e saiu na 3: nunca existiu para quem olha da 1 para a 4.
            self.assertEqual((0, 0), (result["addedCount"], result["removedCount"]))
            result = revisions.since(root, PROJECT, 0)
            self.assertEqual((1, 0, 4), (result["addedCount"], result["removedCount"], result["added"][0]["revision"]))
            self.assertEqual({"imports": {"added": 1, "removed": 0}}, result["byKind"])
            until = revisions.since(root, PROJECT, 1, until=2)
            self.assertEqual((1, 0, 2), (until["addedCount"], until["removedCount"], until["to"]))

    def test_o_teto_da_lista_diz_que_cortou(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source(f"src/f{i}.ts", f"import './g{i}';\n") for i in range(5)], now=_at(0))
            result = revisions.since(root, PROJECT, 0, limit=2)
            self.assertEqual((2, 5, True), (len(result["added"]), result["addedCount"], result["truncated"]))

    def test_regravar_uma_aresta_preserva_a_primeira_revisao(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            rag.sync(root, PROJECT, _pair(A_IMPORTS_B + "import { c } from './c';\n"), now=_at(1))
            with _connect(root) as conn:
                rows = {key: (first, last) for key, first, last in conn.execute("SELECT target_key, first_revision, last_revision FROM graph_edges WHERE owner_file = 'src/a.ts'")}
                self.assertEqual({(1, 2), (2, 2)}, set(rows.values()))
                self.assertEqual((1, 2), rows[[key for key in rows if key.endswith("b")][0]])
                # O outro arquivo não foi tocado: guarda a revisão de antes.
                self.assertEqual({(1, 1)}, set(conn.execute("SELECT first_revision, last_revision FROM nodes WHERE file = 'src/b.ts'")))
                self.assertEqual(list(conn.execute("SELECT source, kind, target FROM edges ORDER BY 1, 2, 3")),
                                 list(conn.execute("SELECT source, kind, target FROM edges_compat ORDER BY 1, 2, 3")))


class Retention(unittest.TestCase):
    TOTAL = timeline.DETAIL_REVISIONS + 30

    def _grow(self, root: str, count: int) -> None:
        """Um arquivo novo por ``sync``, cada um importando o anterior: uma aresta e uma revisão por dia."""
        files = [_source("src/f0.ts", "export const f0 = 1;\n")]
        rag.sync(root, PROJECT, files, now=_at(0))
        for i in range(1, count):
            files.append(_source(f"src/f{i}.ts", f"import {{ f }} from './f{i - 1}';\nexport const f{i} = f;\n"))
            rag.sync(root, PROJECT, files, now=_at(i))

    def test_o_detalhe_fica_nas_ultimas_200_e_o_resto_vira_resumo_mensal(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._grow(root, self.TOTAL)
            self.assertEqual(self.TOTAL, revisions.current(root, PROJECT)["revision"])
            expected: dict[str, int] = {}
            for revision in range(2, self.TOTAL + 1):  # a revisão 1 não tem aresta
                month = _at(revision - 1).strftime("%Y-%m")
                expected[month] = expected.get(month, 0) + 1
            with _connect(root) as conn:
                self.assertEqual((self.TOTAL - timeline.DETAIL_REVISIONS + 1, self.TOTAL),
                                 conn.execute("SELECT MIN(revision), MAX(revision) FROM edge_events").fetchone())
                self.assertEqual(timeline.DETAIL_REVISIONS - 0, conn.execute("SELECT COUNT(DISTINCT revision) FROM edge_events").fetchone()[0])
                # O detalhe velho saiu, e as linhas de revisão ficam: é uma por revisão.
                self.assertEqual(self.TOTAL, conn.execute("SELECT COUNT(*) FROM graph_revisions").fetchone()[0])
                summarized = {month: added for month, added in conn.execute("SELECT month, SUM(added) FROM edge_events_monthly GROUP BY month")}
                self.assertEqual(30 - 1, sum(summarized.values()))
            months = {row["month"]: row for row in revisions.monthly(root, PROJECT)}
            self.assertEqual(expected, {month: row["added"] for month, row in months.items()})
            self.assertEqual({"imports"}, {row["kind"] for row in revisions.monthly(root, PROJECT)})
            self.assertEqual(0, sum(row["removed"] for row in months.values()))

    def test_a_poda_e_idempotente(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._grow(root, self.TOTAL)
            before = revisions.monthly(root, PROJECT)
            with _connect(root) as conn:
                timeline.prune(conn, self.TOTAL)
                timeline.prune(conn, self.TOTAL)
                conn.commit()
                self.assertEqual(timeline.DETAIL_REVISIONS, conn.execute("SELECT COUNT(*) FROM edge_events").fetchone()[0])
            self.assertEqual(before, revisions.monthly(root, PROJECT))

    def test_pedir_antes_da_janela_avisa_que_a_lista_nao_esta_inteira(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._grow(root, self.TOTAL)
            old = revisions.since(root, PROJECT, 0)
            self.assertFalse(old["complete"])
            self.assertEqual(timeline.DETAIL_REVISIONS, old["addedCount"])
            recent = revisions.since(root, PROJECT, self.TOTAL - timeline.DETAIL_REVISIONS)
            self.assertTrue(recent["complete"])
            self.assertEqual(timeline.DETAIL_REVISIONS, recent["addedCount"])

    def test_remocoes_tambem_entram_no_resumo(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self._grow(root, 4)
            rag.sync(root, PROJECT, [_source("src/f0.ts", "export const f0 = 1;\n")], now=_at(10))
            month = _at(10).strftime("%Y-%m")
            self.assertEqual([{"month": month, "kind": "imports", "added": 3, "removed": 3}], revisions.monthly(root, PROJECT))


class Rebuild(unittest.TestCase):
    def test_mudar_o_esquema_recomeca_a_linha_do_tempo_na_revisao_1(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _pair(), now=_at(0))
            rag.sync(root, PROJECT, _pair(A_IMPORTS_B + "import { c } from './c';\n"), now=_at(1))
            self.assertEqual(2, revisions.current(root, PROJECT)["revision"])
            with _connect(root) as conn:
                conn.execute(f"PRAGMA user_version = {store.SCHEMA_VERSION - 1}")
                conn.commit()
            rag.sync(root, PROJECT, _pair(), now=_at(2))
            self.assertEqual(1, revisions.current(root, PROJECT)["revision"])
            with _connect(root) as conn:
                self.assertEqual({1}, {row[0] for row in conn.execute("SELECT revision FROM edge_events")})

    def test_consultar_nunca_cria_o_indice(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            self.assertEqual((None, None, []), (revisions.current(root, PROJECT), revisions.since(root, PROJECT, 0), revisions.monthly(root, PROJECT)))
            self.assertFalse(store.index_file(root, PROJECT).exists())


if __name__ == "__main__":
    unittest.main()
