"""Os extratores em camadas: a camada léxica devolve exatamente o que ``structure.extract`` sempre devolveu, e uma camada nova
entra por ``LAYERS`` sem mudar o índice."""

import tempfile
import unittest

import _paths  # noqa: F401

from evaluations import relations as relations_eval
from knowledge import extract as layers
from knowledge import graph, structure
from knowledge import index as rag
from knowledge.chunking import language_of
from knowledge.extract import tsconfig
from knowledge.structure import Relations


class _Layer:
    def __init__(self, name: str, version: int, languages: set[str], found: Relations) -> None:
        self.name, self.version, self.languages, self._found = name, version, frozenset(languages), found

    def extract(self, path: str, text: str) -> Relations:
        return self._found


class SameResultsAsBefore(unittest.TestCase):
    def test_o_corpus_inteiro_sai_igual(self) -> None:
        sources = relations_eval.corpus_sources()
        self.assertGreater(len(sources), 80)
        for source in sources:
            if language_of(source["path"]) not in structure.LEXICAL_LANGUAGES or tsconfig.is_config(source["path"]):
                continue
            with self.subTest(path=source["path"]):
                self.assertEqual(structure.extract(source["path"], source["text"]), layers.extract(source["path"], source["text"]))

    def test_arquivo_de_linguagem_sem_extrator_nao_tem_linhas(self) -> None:
        self.assertEqual(Relations(), layers.extract("docs/guia.md", "import x from './y'\n"))
        self.assertEqual(Relations(), layers.extract("cmd/main.go", 'import "a"\n'))

    def test_o_corte_de_arestas_continua_valendo(self) -> None:
        many = "".join(f"using N{i};\nclass C{i} {{ A{i} a; }}\n" for i in range(600))
        self.assertEqual(structure.MAX_EDGES, len(layers.extract("src/Gerado.cs", many).edges))

    def test_toda_linguagem_mapeada_tem_extrator(self) -> None:
        for language in structure.MAPPED_LANGUAGES:
            self.assertTrue(any(language in layer.languages for layer in layers.LAYERS), language)

    def test_o_indice_grava_o_mesmo_mapa(self) -> None:
        text = "using Loja.Dominio;\nnamespace Loja.App;\npublic class Fecha { Pedido p; }\n"
        domain = "namespace Loja.Dominio;\npublic class Pedido {}\n"
        sources = [{"path": "src/Fecha.cs", "hash": "a" * 64, "text": text}, {"path": "src/Pedido.cs", "hash": "b" * 64, "text": domain}]
        with tempfile.TemporaryDirectory() as root:
            rag.sync(root, "p-0123456789ab", sources)
            self.assertIn("src/Pedido.cs", graph.related(root, "p-0123456789ab", ["src/Fecha.cs"])["src/Fecha.cs"])


class MergingLayers(unittest.TestCase):
    def test_a_uniao_nao_repete_e_respeita_a_linguagem(self) -> None:
        extra = _Layer("extra", 1, {"csharp"}, Relations(edges=[(structure.USES, "cs:Novo"), (structure.USES, "cs:Novo")]))
        other = _Layer("outra", 1, {"python"}, Relations(edges=[(structure.USES, "cs:NaoDeveriaEntrar")]))
        merged = layers.extract("src/A.cs", "class A {}\n", layers=(*layers.LAYERS, extra, other))
        self.assertEqual(1, merged.edges.count((structure.USES, "cs:Novo")))
        self.assertNotIn((structure.USES, "cs:NaoDeveriaEntrar"), merged.edges)
        self.assertIn(("cs:A", ""), merged.provides)

    def test_o_corte_vale_para_o_conjunto_das_camadas(self) -> None:
        extra = _Layer("extra", 1, {"csharp"}, Relations(edges=[(structure.USES, f"cs:T{i}") for i in range(structure.MAX_EDGES + 50)]))
        merged = layers.extract("src/A.cs", "class A {}\n", layers=(extra,))
        self.assertEqual(structure.MAX_EDGES, len(merged.edges))


class Describe(unittest.TestCase):
    def test_descreve_nome_versao_e_linguagens_em_ordem_estavel(self) -> None:
        first = _Layer("b", 2, {"python", "csharp"}, Relations())
        second = _Layer("a", 1, {"typescript"}, Relations())
        self.assertEqual(
            [{"name": "a", "version": 1, "languages": ["typescript"]}, {"name": "b", "version": 2, "languages": ["csharp", "python"]}],
            layers.describe((first, second)),
        )

    def test_a_impressao_muda_com_a_versao_e_so_da_linguagem_pedida(self) -> None:
        base = (_Layer("a", 1, {"csharp"}, Relations()), _Layer("b", 1, {"python"}, Relations()))
        bumped = (_Layer("a", 2, {"csharp"}, Relations()), base[1])
        self.assertNotEqual(layers.fingerprint(layers=base), layers.fingerprint(layers=bumped))
        self.assertNotEqual(layers.fingerprint("csharp", base), layers.fingerprint("csharp", bumped))
        self.assertEqual(layers.fingerprint("python", base), layers.fingerprint("python", bumped))
        self.assertEqual(layers.fingerprint(layers=base), layers.fingerprint(layers=tuple(reversed(base))))


if __name__ == "__main__":
    unittest.main()
