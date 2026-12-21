"""A leitura do mapa direto de ``graph_edges``: a mesma resposta que a tabela ``edges`` dava, e agora com a classe de confiança de cada
relação (``ambiguous`` quando a chave levou a mais de um arquivo) e ``stale`` pelo hash do trecho gravado contra o arquivo de hoje."""

import hashlib
import random
import sqlite3
import tempfile
import unittest
from contextlib import contextmanager
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401

from evaluations import relations as relations_eval
from knowledge import activity, graph, store
from knowledge import index as rag
from knowledge.chunking import is_test_path

PROJECT = "p-0123456789ab"


def _source(path: str, text: str) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}


@contextmanager
def _connect(root: str):
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
    finally:
        conn.close()


def _neighbor(root: str, path: str, other: str, direction: str, project: str | None = None) -> dict:
    found = [item for item in graph.neighbors(root, PROJECT, path, 100, root=project) if item["path"] == other and item["direction"] == direction]
    assert len(found) == 1, found
    return found[0]


class AmbiguousTests(unittest.TestCase):
    def _index(self, sources: list[tuple[str, str]]) -> tempfile.TemporaryDirectory:
        root = tempfile.TemporaryDirectory()
        rag.sync(root.name, PROJECT, [_source(path, text) for path, text in sources])
        return root

    def test_a_chave_que_leva_a_dois_arquivos_sai_ambiguous_com_os_candidatos(self) -> None:
        with self._index([
            ("src/a.ts", "import { x } from './x';\n"),
            ("src/x.ts", "export const x = 1;\n"),
            ("src/x.tsx", "export const x = 2;\n"),
        ]) as root:
            out = [item for item in graph.neighbors(root, PROJECT, "src/a.ts") if item["direction"] == "out"]
            self.assertEqual(["src/x.ts", "src/x.tsx"], [item["path"] for item in out])
            for item in out:
                self.assertEqual("ambiguous", item["confidence"])
                self.assertEqual(["src/x.ts", "src/x.tsx"], item["candidates"])
                self.assertEqual(2, item["candidatesTotal"])
            # Quem olha do outro lado vê a mesma dúvida: ele só é um dos candidatos.
            back = _neighbor(root, "src/x.ts", "src/a.ts", "in")
            self.assertEqual(("ambiguous", 2), (back["confidence"], back["candidatesTotal"]))

    def test_a_ligacao_continua_devolvendo_todos_os_candidatos_como_antes(self) -> None:
        with self._index([
            ("src/a.ts", "import { x } from './x';\n"),
            ("src/x.ts", "export const x = 1;\n"),
            ("src/x.tsx", "export const x = 2;\n"),
        ]) as root:
            self.assertEqual({"src/x.ts": "imports", "src/x.tsx": "imports"}, graph.related(root, PROJECT, ["src/a.ts"])["src/a.ts"])

    def test_um_so_candidato_mantem_a_classe_gravada_e_nunca_vira_resolved(self) -> None:
        with self._index([
            ("src/a.ts", "import { x } from './x';\n"),
            ("src/x.ts", "export const x = 1;\n"),
            ("Loja/Pedido.cs", "namespace Loja;\npublic class Pedido { }\n"),
            ("Loja/Fecha.cs", "namespace Loja;\npublic class Fecha { private Pedido _p; }\n"),
        ]) as root:
            ts = _neighbor(root, "src/a.ts", "src/x.ts", "out")
            self.assertEqual("extracted", ts["confidence"])
            self.assertNotIn("candidates", ts)
            cs = _neighbor(root, "Loja/Fecha.cs", "Loja/Pedido.cs", "out")
            self.assertEqual("inferred", cs["confidence"])
            every = [item["confidence"] for path in ("src/a.ts", "Loja/Fecha.cs") for item in graph.neighbors(root, PROJECT, path)]
            self.assertNotIn("resolved", every)

    def test_o_tipo_declarado_em_dois_arquivos_do_mesmo_namespace_e_ambiguo(self) -> None:
        with self._index([
            ("Loja/Pedido.cs", "namespace Loja;\npublic partial class Pedido { }\n"),
            ("Loja/Pedido.Itens.cs", "namespace Loja;\npublic partial class Pedido { }\n"),
            ("Loja/Fecha.cs", "namespace Loja;\npublic class Fecha { private Pedido _p; }\n"),
        ]) as root:
            out = {item["path"]: item for item in graph.neighbors(root, PROJECT, "Loja/Fecha.cs") if item["direction"] == "out"}
            self.assertEqual({"Loja/Pedido.cs", "Loja/Pedido.Itens.cs"}, set(out))
            self.assertEqual({"ambiguous"}, {item["confidence"] for item in out.values()})

    def test_uma_aresta_de_destino_unico_firma_o_arquivo_que_a_ambigua_tambem_alcanca(self) -> None:
        for full in (True, False):
            with self.subTest(full=full):
                resolved: dict = {}
                notes: dict = {}
                graph._link(resolved, notes, full, "s", ["a", "b"], "imports", "extracted", "path:x")
                self.assertEqual({"a": "imports", "b": "imports"}, resolved["s"])
                self.assertEqual({"a", "b"}, {path for path, note in notes["s"].items() if note.confidence == "ambiguous"})
                graph._link(resolved, notes, full, "s", ["a"], "uses", "inferred", "cs:A")
                # O tipo da primeira relação fica; a classe passa a ser a da aresta de destino único.
                self.assertEqual({"a": "imports", "b": "imports"}, resolved["s"])
                self.assertNotIn("a", {path for path, note in notes["s"].items() if note.confidence == "ambiguous"})
                self.assertEqual("ambiguous", notes["s"]["b"].confidence)
                if full:
                    self.assertEqual(("inferred", ()), (notes["s"]["a"].confidence, notes["s"]["a"].candidates))

    def test_a_aresta_firme_que_chega_antes_nao_vira_ambigua_depois(self) -> None:
        resolved: dict = {}
        notes: dict = {}
        graph._link(resolved, notes, True, "s", ["a"], "uses", "inferred", "cs:A")
        graph._link(resolved, notes, True, "s", ["a", "b"], "imports", "extracted", "path:x")
        self.assertEqual("inferred", notes["s"]["a"].confidence)
        self.assertEqual("ambiguous", notes["s"]["b"].confidence)
        self.assertEqual({"a": "uses", "b": "imports"}, resolved["s"])

    def test_os_candidatos_saem_limitados_e_com_o_total_verdadeiro(self) -> None:
        sources = [("src/a.ts", "import { x } from './x';\n")] + [(f"src/x.{ext}", "export const x = 1;\n") for ext in ("ts", "tsx", "js", "jsx")]
        with self._index(sources) as root, mock.patch.object(graph, "MAX_CANDIDATES", 3):
            item = [i for i in graph.neighbors(root, PROJECT, "src/a.ts") if i["direction"] == "out"][0]
            self.assertEqual(["src/x.js", "src/x.jsx", "src/x.ts"], item["candidates"])
            self.assertEqual(4, item["candidatesTotal"])

    def test_o_resumo_e_o_mapa_contam_as_relacoes_ambiguas(self) -> None:
        with self._index([
            ("src/a.ts", "import { x } from './x';\n"),
            ("src/x.ts", "export const x = 1;\n"),
            ("src/x.tsx", "export const x = 2;\n"),
            ("web/b.ts", "import { c } from './c';\n"),
            ("web/c.ts", "export const c = 1;\n"),
        ]) as root:
            self.assertEqual(2, graph.summary(root, PROJECT)["ambiguous"])
            self.assertEqual({"imports": 3, "uses": 0, "tests": 0}, graph.summary(root, PROJECT)["relations"])
            detail = {(link["source"], link["target"]): link for link in graph.snapshot(root, PROJECT, "src")["links"]}
            self.assertEqual({"ambiguous"}, {link["confidence"] for link in detail.values()})
            self.assertEqual(2, detail[("src/a.ts", "src/x.ts")]["candidatesTotal"])
            web = graph.snapshot(root, PROJECT, "web")["links"]
            self.assertEqual(["extracted"], [link["confidence"] for link in web])

    def test_a_visao_geral_conta_quantos_pares_entre_modulos_sao_ambiguos(self) -> None:
        with self._index([
            ("a/a.ts", "import { x } from '../b/x';\n"),
            ("b/x.ts", "export const x = 1;\n"),
            ("b/x.tsx", "export const x = 2;\n"),
            ("c/c.ts", "import { d } from '../b/d';\n"),
            ("b/d.ts", "export const d = 1;\n"),
        ]) as root:
            links = {(link["source"], link["target"]): link for link in graph.snapshot(root, PROJECT)["links"]}
            self.assertEqual((2, 2), (links[("a", "b")]["count"], links[("a", "b")]["ambiguous"]))
            self.assertEqual((1, 0), (links[("c", "b")]["count"], links[("c", "b")]["ambiguous"]))


class StaleTests(unittest.TestCase):
    A = "// topo\nimport { b } from './b';\nexport const a = 1;\n"
    B = "export const b = 1;\n"

    def setUp(self) -> None:
        self.index = tempfile.TemporaryDirectory()
        self.project = tempfile.TemporaryDirectory()
        self.addCleanup(self.index.cleanup)
        self.addCleanup(self.project.cleanup)
        rag.sync(self.index.name, PROJECT, [_source("src/a.ts", self.A), _source("src/b.ts", self.B)])
        self._write("src/a.ts", self.A)
        self._write("src/b.ts", self.B)

    def _write(self, path: str, text: str) -> None:
        target = Path(self.project.name) / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(text.encode("utf-8"))

    def _stale(self, path: str = "src/a.ts", other: str = "src/b.ts", direction: str = "out"):
        return _neighbor(self.index.name, path, other, direction, project=self.project.name).get("stale")

    def test_arquivo_igual_ao_indexado_nao_esta_velho(self) -> None:
        self.assertIs(False, self._stale())

    def test_mudar_o_arquivo_em_outro_ponto_nao_envelhece_a_aresta(self) -> None:
        self._write("src/a.ts", "// topo\nimport { b } from './b';\nexport const a = 2;\nexport const z = 3;\n")
        self.assertIs(False, self._stale())

    def test_mudar_a_linha_do_import_envelhece_a_aresta(self) -> None:
        self._write("src/a.ts", "// topo\nimport { b } from './c';\nexport const a = 1;\n")
        self.assertIs(True, self._stale())

    def test_o_trecho_que_andou_de_linha_conta_como_velho(self) -> None:
        self._write("src/a.ts", "// um\n// dois\nimport { b } from './b';\nexport const a = 1;\n")
        self.assertIs(True, self._stale())

    def test_o_arquivo_que_sumiu_deixa_a_aresta_velha(self) -> None:
        (Path(self.project.name) / "src/a.ts").unlink()
        self.assertIs(True, self._stale())

    def test_o_arquivo_que_encolheu_abaixo_das_linhas_citadas_deixa_a_aresta_velha(self) -> None:
        self._write("src/a.ts", "// topo\n")
        self.assertIs(True, self._stale())

    def test_o_dependente_tambem_e_conferido_pelo_arquivo_dele(self) -> None:
        self.assertIs(False, self._stale("src/b.ts", "src/a.ts", "in"))
        self._write("src/a.ts", "// topo\nimport { b } from './c';\nexport const a = 1;\n")
        self.assertIs(True, self._stale("src/b.ts", "src/a.ts", "in"))

    def test_fim_de_linha_do_windows_nao_muda_o_hash(self) -> None:
        self._write("src/a.ts", self.A.replace("\n", "\r\n"))
        self.assertIs(False, self._stale())

    def test_sem_a_pasta_do_projeto_nada_e_lido_e_nenhum_vizinho_traz_stale(self) -> None:
        self._write("src/a.ts", "// topo\nimport { b } from './c';\n")
        self.assertNotIn("stale", _neighbor(self.index.name, "src/a.ts", "src/b.ts", "out"))

    def test_aresta_sem_evidencia_e_pasta_inexistente_ficam_sem_o_campo(self) -> None:
        rag.sync(self.index.name, PROJECT, [_source("src/a.ts", self.A), _source("src/b.ts", self.B), _source("tests/a.test.ts", "import { a } from '../src/a';\n")])
        self.assertNotIn("stale", _neighbor(self.index.name, "tests/a.test.ts", "src/a.ts", "out", project=str(Path(self.project.name) / "nao-existe")))

    def test_caminho_que_foge_da_pasta_do_projeto_nao_e_lido(self) -> None:
        outside = tempfile.TemporaryDirectory()
        self.addCleanup(outside.cleanup)
        (Path(outside.name) / "a.ts").write_text("x", encoding="utf-8")
        base = Path(self.project.name).resolve()
        self.assertIsNone(graph._disk_lines(base, "../" + Path(outside.name).name + "/a.ts"))
        self.assertIs(False, graph._disk_lines(base, "src/nao-existe.ts"))


class ReadEquivalenceTests(unittest.TestCase):
    """A troca de ``edges`` para ``graph_edges`` não muda nenhuma contagem nem relação: as duas tabelas contam as mesmas arestas."""

    def _check(self, root: str, paths: list[str]) -> None:
        with _connect(root) as conn:
            old = sorted(conn.execute("SELECT source, kind, target FROM edges"))
            self.assertEqual(old, sorted(conn.execute("SELECT source, kind, target FROM edges_compat")))
            self.assertEqual(len(old), graph.stats(root, PROJECT)["edges"])
            by_kind = dict(conn.execute("SELECT kind, COUNT(*) FROM edges GROUP BY kind"))
        summary = graph.summary(root, PROJECT)
        self.assertEqual(by_kind.get("touches", 0), summary["touches"])
        self.assertEqual({kind: by_kind.get(kind, 0) for kind in rag.LINK_KINDS}, summary["links"])
        related = graph.related(root, PROJECT, paths)
        known = set(paths)
        for source, targets in related.items():
            self.assertTrue(set(targets) <= known)
            outgoing = {item["path"]: item["kind"] for item in graph.neighbors(root, PROJECT, source, 10_000) if item["direction"] == "out"}
            # ``neighbors`` mostra como ``tests`` o teste que depende de um arquivo de produção, ``related`` guarda o tipo da aresta.
            self.assertEqual({target: "tests" if is_test_path(source) and not is_test_path(target) else kind for target, kind in targets.items()}, outgoing)
        # O que um arquivo importa e o que o outro lado diz que recebe são a mesma relação.
        for source, targets in related.items():
            for target in list(targets)[:3]:
                incoming = {item["path"] for item in graph.neighbors(root, PROJECT, target, 10_000) if item["direction"] == "in"}
                self.assertIn(source, incoming)

    def test_o_corpus_de_relacoes_le_igual_pelas_duas_tabelas(self) -> None:
        sources = relations_eval.corpus_sources()
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            self._check(root, [item["path"] for item in sources])

    def test_um_projeto_gerado_ao_acaso_le_igual_pelas_duas_tabelas(self) -> None:
        generator = random.Random(2026)
        names = [f"pkg{n % 4}/mod{n}" for n in range(40)]
        sources = []
        for name in names:
            imports = "".join(f"import {{ v }} from '../{other}';\n" for other in generator.sample(names, 3) if other != name)
            sources.append(_source(f"{name}.ts", imports + "export const v = 1;\n"))
        for n in range(8):
            sources.append(_source(f"pkg0/dup{n % 3}.ts", "export const d = 1;\n"))
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            self._check(root, [item["path"] for item in sources])

    def test_os_commits_e_as_versoes_saem_do_mesmo_jeito(self) -> None:
        commit = {"path": "@activity/c1.md", "hash": "a" * 64, "text": "Data: 2026-01-02\nmudou a\n", "touches": ["src/a.ts", "src/a.ts"]}
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source("src/a.ts", "export const a = 1;\n")])
            rag.sync(root, PROJECT, [commit], scope="activity")
            self.assertEqual(["@activity/c1.md"], [hit["filePath"] for hit in activity.history(root, PROJECT, "src/a.ts")])
            self.assertEqual(2, graph.summary(root, PROJECT)["touches"])
            self.assertEqual(2, graph.stats(root, PROJECT)["edges"])


if __name__ == "__main__":
    unittest.main()
