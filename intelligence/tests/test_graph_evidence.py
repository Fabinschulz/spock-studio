"""Extrator, confiança e evidência de cada aresta do esquema 6: a posição vem do próprio extrator (nunca inventada), o hash é do trecho
que a aresta cita, e duas camadas que produzem a mesma aresta deixam as duas origens em ordem fixa."""

import hashlib
import re
import sqlite3
import tempfile
import unittest
from contextlib import contextmanager

import _paths  # noqa: F401
from support_graph import expanded_edges

from evaluations import relations as relations_eval
from knowledge import extract as layers
from knowledge import graph_rows, store, structure
from knowledge import index as rag
from knowledge.extract import LexicalExtractor
from knowledge.structure import Relations

PROJECT = "p-0123456789ab"
LEXICAL = f"lexical@{LexicalExtractor.version}"


def _source(path: str, text: str) -> dict:
    return {"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text}


@contextmanager
def _connect(root: str):
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
    finally:
        conn.close()


def _evidence(sources: list[dict], file: str) -> dict[tuple[str, str], tuple[int, int]]:
    """``{(tipo, chave): (linha inicial, linha final)}`` das arestas do arquivo que têm evidência."""
    with tempfile.TemporaryDirectory() as root:
        rag.sync(root, PROJECT, sources)
        with _connect(root) as conn:
            return {
                (kind, key): (start, end)
                for kind, key, start, end in conn.execute(
                    "SELECT g.kind, g.target_key, e.start_line, e.end_line FROM edge_evidence e "
                    "JOIN graph_edges g ON g.id = e.edge_id AND g.owner_file = e.file WHERE e.file = ?", (file,))
            }


class PositionByLanguage(unittest.TestCase):
    def test_typescript_conta_linhas_depois_de_comentario_de_bloco_e_de_template(self) -> None:
        text = "/* licença\n   de várias\n   linhas */\nconst t = `a\nb`;\nimport { b } from './b';\nexport * from \"../c\";\nconst d = require('./d');\n"
        found = _evidence([_source("src/a.ts", text)], "src/a.ts")
        self.assertEqual({("imports", "path:src/b"): (6, 6), ("imports", "path:c"): (7, 7), ("imports", "path:src/d"): (8, 8)}, found)

    def test_typescript_um_import_dentro_de_texto_nao_tem_aresta_nem_linha(self) -> None:
        text = "const s = \"import x from './fake'\";\nimport { b } from './b';\n"
        self.assertEqual({("imports", "path:src/b"): (2, 2)}, _evidence([_source("src/a.ts", text)], "src/a.ts"))

    def test_typescript_o_alias_e_o_pacote_tambem_citam_a_linha(self) -> None:
        text = "// topo\nimport { f } from '@/lib/format';\nimport React from 'react';\n"
        found = _evidence([_source("src/a.ts", text)], "src/a.ts")
        self.assertEqual((2, 2), found[("imports", f"{structure.ALIAS_PREFIX}@/lib/format")])
        self.assertEqual((3, 3), found[("imports", f"{structure.ALIAS_PREFIX}react")])

    def test_o_mesmo_import_duas_vezes_fica_na_linha_mais_acima(self) -> None:
        text = "import './b';\nimport { b } from './b';\n"
        self.assertEqual({("imports", "path:src/b"): (1, 1)}, _evidence([_source("src/a.ts", text)], "src/a.ts"))

    def test_python_usa_o_trecho_inteiro_do_import(self) -> None:
        text = "import os\nfrom .modelo import (\n    Pedido,\n    Item,\n)\nimport loja.dominio\n"
        found = _evidence([_source("loja/app.py", text)], "loja/app.py")
        self.assertEqual((2, 5), found[("imports", "path:loja/modelo")])
        self.assertEqual((2, 5), found[("imports", "path:loja/modelo/Pedido")])
        self.assertEqual((6, 6), found[("imports", "py:loja.dominio")])
        self.assertNotIn(("imports", "py:os"), found)

    def test_python_import_dentro_de_funcao_vale_a_linha_dele(self) -> None:
        text = "def f():\n    import loja.a\n\n\nimport loja.a\n"
        self.assertEqual({("imports", "py:loja.a"): (2, 2)}, _evidence([_source("loja/app.py", text)], "loja/app.py"))

    def test_csharp_usa_a_primeira_linha_em_que_o_tipo_aparece_solto(self) -> None:
        text = (
            "using Loja.Dominio;\n"                     # 1
            "namespace Loja.App;\n"                     # 2
            "/// <see cref=\"Pedido\"/> só um comentário\n"  # 3
            "public class Fecha\n"                      # 4
            "{\n"                                       # 5
            "    private string s = \"Cliente\";\n"      # 6
            "    private Pedido _pedido;\n"             # 7
            "    public Cliente c = Pedido.Novo();\n"    # 8
            "    public Item i = new Item();\n"          # 9
            "}\n"
        )
        found = _evidence([_source("src/Fecha.cs", text)], "src/Fecha.cs")
        self.assertEqual((7, 7), found[("uses", "cs:Pedido")])
        self.assertEqual((8, 8), found[("uses", "cs:Cliente")])
        self.assertEqual((9, 9), found[("uses", "cs:Item")])

    def test_csharp_conta_as_linhas_de_string_literal_e_de_comentario_de_varias_linhas(self) -> None:
        text = 'public class A\n{\n    string s = @"linha 1\nlinha 2\nPedido";\n    /* a\n       b */\n    Pedido p;\n}\n'
        self.assertEqual((8, 8), _evidence([_source("src/A.cs", text)], "src/A.cs")[("uses", "cs:Pedido")])

    def test_csharp_using_static_vale_a_linha_do_using(self) -> None:
        text = "namespace X;\nusing static Loja.Dominio.Regras;\npublic class A { }\n"
        self.assertEqual((2, 2), _evidence([_source("src/A.cs", text)], "src/A.cs")[("uses", "cs:Regras")])

    def test_csharp_tipo_so_depois_de_um_ponto_usa_o_primeiro_uso_qualificado(self) -> None:
        text = "namespace X;\npublic class A\n{\n    public int n = Dominio.Pedidos.Contar();\n}\n"
        self.assertEqual((4, 4), _evidence([_source("src/A.cs", text)], "src/A.cs")[("uses", "cs:Pedidos")])

    def test_jvm_import_na_linha_do_import(self) -> None:
        java = "package loja.app;\n\nimport loja.dominio.Pedido;\nimport static loja.util.Strings.slug;\n\nclass A {}\n"
        self.assertEqual(
            {("imports", "jvm:loja.dominio.Pedido"): (3, 3), ("imports", "jvm:loja.util.Strings.slug"): (4, 4)},
            _evidence([_source("src/A.java", java)], "src/A.java"),
        )

    def test_dart_usa_a_linha_da_uri_depois_de_comentario_de_bloco(self) -> None:
        text = "/* a\n b */\nimport 'util.dart';\nexport 'package:loja/modelo/pedido.dart' if (dart.library.io) 'io.dart';\npart 'a.g.dart';\n"
        found = _evidence([_source("lib/tela.dart", text)], "lib/tela.dart")
        self.assertEqual((3, 3), found[("imports", "path:lib/util")])
        self.assertEqual((4, 4), found[("imports", "dart:modelo/pedido")])
        self.assertEqual((5, 5), found[("imports", "path:lib/a.g")])

    def test_onde_nao_ha_posicao_nao_ha_evidencia_nem_linha_inventada(self) -> None:
        sources = [
            _source("test/PedidoTests.cs", "public class PedidoTests {}\n"),
            _source("lib/a.g.dart", "part of loja.modelo;\n"),
        ]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            with _connect(root) as conn:
                self.assertEqual(2, conn.execute("SELECT COUNT(*) FROM graph_edges WHERE kind IN ('tests', 'imports')").fetchone()[0])
                self.assertEqual(0, conn.execute("SELECT COUNT(*) FROM edge_evidence").fetchone()[0])


class SnippetHash(unittest.TestCase):
    TEXT = "import { a } from './a';\nconst x = 1;\nimport { b } from './b';\n"

    def _hash(self, text: str, file: str = "src/m.ts", key: str = "path:src/b") -> str:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source(file, text)])
            with _connect(root) as conn:
                return conn.execute(
                    "SELECT e.snippet_hash FROM edge_evidence e JOIN graph_edges g ON g.id = e.edge_id WHERE g.target_key = ?", (key,)
                ).fetchone()[0]

    def test_o_hash_e_o_das_linhas_citadas_e_quem_le_o_disco_chega_ao_mesmo(self) -> None:
        lines = graph_rows.text_lines(self.TEXT)
        self.assertEqual(graph_rows.snippet_hash(lines, 3, 3), self._hash(self.TEXT))

    def test_mudar_outra_linha_nao_muda_o_hash_e_mudar_a_citada_muda(self) -> None:
        same = self._hash(self.TEXT.replace("const x = 1;", "const x = 2;\n// nova linha"))
        self.assertEqual(self._hash(self.TEXT), same)
        self.assertNotEqual(self._hash(self.TEXT), self._hash(self.TEXT.replace("'./b'", "'./b' /* mudou */")))

    def test_o_fim_de_linha_do_windows_nao_muda_o_hash(self) -> None:
        self.assertEqual(self._hash(self.TEXT), self._hash(self.TEXT.replace("\n", "\r\n")))

    def test_o_trecho_nao_e_gravado(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [_source("src/m.ts", self.TEXT)])
            with _connect(root) as conn:
                dump = "".join(str(value) for row in conn.execute("SELECT * FROM edge_evidence") for value in row)
                self.assertNotIn("import", dump)
                self.assertTrue(re.fullmatch(r"[0-9a-f]{16}", conn.execute("SELECT snippet_hash FROM edge_evidence").fetchone()[0]))


class _Layer:
    def __init__(self, name: str, version: int, languages: set[str], found: Relations) -> None:
        self.name, self.version, self.languages, self._found = name, version, frozenset(languages), found

    def extract(self, path: str, text: str) -> Relations:
        return self._found


def _found(edges: list[tuple[str, str]], lines: dict | None = None) -> Relations:
    return Relations(edges=list(edges), lines=dict(lines or {}))


class MergingOrigins(unittest.TestCase):
    EDGE = (structure.IMPORTS, "path:src/b")

    def test_cada_aresta_sabe_de_que_camada_veio(self) -> None:
        merged = layers.extract("lib/a.dart", "import 'b.dart';\n")
        self.assertEqual({("imports", "path:lib/b"): ["dart@1"]}, merged.origins)
        self.assertEqual({("imports", "path:lib/b"): (1, 1)}, merged.lines)
        self.assertEqual([LEXICAL], layers.extract("src/a.ts", "import './b';\n").origins[("imports", "path:src/b")])

    def test_a_mesma_aresta_em_duas_camadas_guarda_as_duas_origens_em_ordem_alfabetica(self) -> None:
        late = _Layer("zeta", 3, {"typescript"}, _found([self.EDGE], {self.EDGE: (9, 9)}))
        early = _Layer("alfa", 2, {"typescript"}, _found([self.EDGE], {self.EDGE: (4, 5)}))
        for order in ((late, early), (early, late)):
            with self.subTest(order=[layer.name for layer in order]):
                merged = layers.extract("src/a.ts", "x\n", layers=order)
                self.assertEqual([self.EDGE], merged.edges)
                self.assertEqual({self.EDGE: ["alfa@2", "zeta@3"]}, merged.origins)
                # A posição mais acima, qualquer que seja a ordem das camadas.
                self.assertEqual({self.EDGE: (4, 5)}, merged.lines)

    def test_o_corte_de_arestas_tira_tambem_origem_e_posicao(self) -> None:
        many = [("uses", f"cs:T{i}") for i in range(structure.MAX_EDGES + 5)]
        layer = _Layer("extra", 1, {"csharp"}, _found(many, {edge: (1, 1) for edge in many}))
        merged = layers.extract("src/A.cs", "x\n", layers=(layer,))
        self.assertEqual(structure.MAX_EDGES, len(merged.origins))
        self.assertEqual(structure.MAX_EDGES, len(merged.lines))

    def test_o_indice_grava_as_duas_origens_na_coluna_e_a_evidencia_da_posicao_mais_acima(self) -> None:
        text = "x\ny\nz\nw\nv\n"
        late = _Layer("zeta", 3, {"typescript"}, _found([self.EDGE], {self.EDGE: (4, 4)}))
        early = _Layer("alfa", 2, {"typescript"}, _found([self.EDGE], {self.EDGE: (2, 3)}))
        conn = sqlite3.connect(":memory:")
        self.addCleanup(conn.close)
        store.ensure(conn)
        graph_rows.write(conn, "src/a.ts", "typescript", "src", layers.extract("src/a.ts", text, layers=(late, early)), [], text)
        self.assertEqual([("alfa@2+zeta@3", "extracted")], list(conn.execute("SELECT extractor, confidence FROM graph_edges")))
        self.assertEqual([(2, 3)], list(conn.execute("SELECT start_line, end_line FROM edge_evidence")))
        self.assertEqual([("src/a.ts", "imports", "path:src/b")], expanded_edges(conn))


class OverTheCorpus(unittest.TestCase):
    def test_toda_evidencia_confere_com_o_texto_e_cita_o_que_a_aresta_procura(self) -> None:
        sources = relations_eval.corpus_sources()
        by_path = {source["path"]: source["text"] for source in sources}
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            with _connect(root) as conn:
                rows = conn.execute(
                    "SELECT g.owner_file, g.kind, g.target_key, g.extractor, g.confidence, e.file, e.start_line, e.end_line, e.snippet_hash "
                    "FROM graph_edges g LEFT JOIN edge_evidence e ON e.edge_id = g.id AND e.file = g.owner_file"
                ).fetchall()
                total = conn.execute("SELECT COUNT(*) FROM graph_edges").fetchone()[0]
                self.assertEqual(total, len(rows), "a evidência é de uma linha por aresta no corpus")
        with_position = 0
        for owner, kind, key, extractor, confidence, file, start, end, digest in rows:
            with self.subTest(owner=owner, kind=kind, key=key):
                self.assertRegex(extractor, r"^[a-z\-]+@\d+(\+[a-z\-]+@\d+)*$")
                self.assertEqual(graph_rows.CONFIDENCE_BY_KIND[kind], confidence)
                if start is None:
                    continue
                with_position += 1
                lines = graph_rows.text_lines(by_path[owner])
                self.assertEqual(owner, file)
                self.assertTrue(1 <= start <= end <= len(lines))
                self.assertEqual(graph_rows.snippet_hash(lines, start, end), digest)
                tail = re.split(r"[/.:]", key)[-1]
                self.assertIn(tail, "\n".join(lines[start - 1 : end]), "a linha citada não menciona o que a aresta procura")
        self.assertGreater(with_position, 100)
        # Só convenção de nome e ``part of`` por nome ficam sem linha no corpus.
        without = {(row[1]) for row in rows if row[6] is None}
        self.assertLessEqual(without, {"tests", "imports"})

    def test_o_resultado_do_mapa_e_o_mesmo_com_ou_sem_posicao(self) -> None:
        for source in relations_eval.corpus_sources():
            if source["path"].endswith(".md"):
                continue
            with self.subTest(path=source["path"]):
                found = layers.extract(source["path"], source["text"])
                self.assertEqual(found, Relations(provides=found.provides, edges=found.edges, scopes=found.scopes))
                self.assertLessEqual(set(found.lines), set(found.edges))
                self.assertLessEqual(set(found.origins), set(found.edges))
                self.assertEqual(set(found.origins), set(found.edges))


if __name__ == "__main__":
    unittest.main()
