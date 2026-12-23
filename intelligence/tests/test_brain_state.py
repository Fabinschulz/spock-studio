"""A composição por módulo e o estado do índice, pelo índice de verdade: ``index.sync`` seguido de ``lookup`` com ``graph.op`` ``composition`` e
``revision``."""

import tempfile
import unittest

import _paths  # noqa: F401
from support_analysis import dump, source

from contracts.messages import parse_search
from knowledge import index as rag
from knowledge import lookup, store
from knowledge.analysis import blind_spots

PROJECT = "p-dddddddddddd"
EMPTY = "p-eeeeeeeeeeee"

# web/a -> web/b é interna ao módulo web; api/c -> web/b atravessa. O .go é código que nenhum extrator lê; o .md não é código.
SOURCES = [
    ("web/a.ts", "import { b } from './b';\nexport const a = b;\n"),
    ("web/b.ts", "export const b = 1;\n"),
    ("web/a.test.ts", "import { a } from './a';\ntest('a', () => a);\n"),
    ("api/c.ts", "import { b } from '../web/b';\nexport const c = b;\n"),
    ("tools/gerar.go", "package main\n"),
    ("docs/leia.md", "# Leia\n"),
]


class _Index(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        self._sync(SOURCES)

    def _sync(self, sources: list[tuple[str, str]]) -> None:
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in sources])

    def _ask(self, op: str, project: str = PROJECT, **options) -> dict:
        body: dict = {"op": op}
        if options:
            body[op] = options
        request = parse_search({"schema": "ai.knowledge.search.v1", "projectId": project, "query": "q", "knowledgeRoot": self.root, "limit": 1, "graph": body})
        return lookup.lookup(request)["graph"][op]

    def _spots(self, reply: dict) -> set[str]:
        return {spot["kind"] for spot in reply["blindSpots"]}


class CompositionTests(_Index):
    def test_cada_modulo_diz_as_linguagens_os_testes_e_as_relacoes_internas(self) -> None:
        found = self._ask("composition")

        modules = {module["id"]: module for module in found["modules"]}
        self.assertEqual({"web", "api", "tools"}, set(modules))
        self.assertEqual((3, 1), (modules["web"]["files"], modules["web"]["testFiles"]))
        self.assertEqual([{"language": "typescript", "files": 3, "mapped": True}], modules["web"]["languages"])
        self.assertEqual([{"language": "go", "files": 1, "mapped": False}], modules["tools"]["languages"])
        # A relação de api para web não é interna a nenhum dos dois; a do teste não conta.
        self.assertEqual(1, sum(modules["web"]["relations"].values()))
        self.assertEqual({}, modules["api"]["relations"])
        self.assertEqual(2, sum(found["relations"].values()))
        self.assertIn(blind_spots.UNMAPPED_LANGUAGES, self._spots(found))
        self.assertTrue(found["limitations"])

    def test_sem_indice_a_forma_vem_vazia_com_o_ponto_cego(self) -> None:
        found = self._ask("composition", project=EMPTY)

        self.assertIsNone(found["graphRevision"])
        self.assertEqual([], found["modules"])
        self.assertEqual({blind_spots.NOT_INDEXED}, self._spots(found))


class RevisionTests(_Index):
    def test_sem_since_diz_o_estado_e_nao_a_diferenca(self) -> None:
        found = self._ask("revision")

        self.assertEqual(1, found["current"]["revision"])
        self.assertEqual(1, found["graphRevision"])
        self.assertEqual(len(SOURCES), found["documents"])
        self.assertEqual(0, found["outdated"])
        self.assertTrue(found["layers"])
        self.assertIsNone(found["changes"])
        self.assertIn("timeline_scope", self._spots(found))

    def test_com_since_traz_o_que_entrou_e_saiu(self) -> None:
        self._sync([(path, "export const a = 1;\n" if path == "web/a.ts" else text) for path, text in SOURCES] + [("web/d.ts", "import { b } from './b';\n")])

        changes = self._ask("revision", since=1)["changes"]

        self.assertTrue(changes["complete"])
        self.assertIn("web/d.ts", {item["source"] for item in changes["added"]})
        self.assertIn("web/a.ts", {item["source"] for item in changes["removed"]})
        self.assertEqual(changes["addedCount"], len(changes["added"]))

    def test_o_limite_corta_a_lista_e_mantem_a_contagem(self) -> None:
        self._sync(SOURCES + [(f"web/n{index}.ts", "import { b } from './b';\n") for index in range(3)])

        changes = self._ask("revision", since=1, limit=1)["changes"]

        self.assertEqual(1, len(changes["added"]))
        self.assertGreaterEqual(changes["addedCount"], 3)
        self.assertTrue(changes["truncated"])

    def test_revisao_que_nao_existe_vira_ponto_cego(self) -> None:
        found = self._ask("revision", since=99)

        self.assertIsNone(found["changes"])
        self.assertIn("unknown_revision", self._spots(found))

    def test_arquivo_lido_por_extrator_antigo_conta_como_desatualizado(self) -> None:
        with store.session(store.index_file(self.root, PROJECT)) as conn:
            conn.execute("UPDATE documents SET extractor_fp = 'antigo' WHERE path = 'web/a.ts'")

        found = self._ask("revision")

        self.assertEqual(1, found["outdated"])
        self.assertIn("outdated_extractors", self._spots(found))
        self.assertEqual(1, max(layer["outdated"] for layer in found["layers"]))

    def test_sem_indice_nao_ha_revisao(self) -> None:
        found = self._ask("revision", project=EMPTY, since=1)

        self.assertIsNone(found["current"])
        self.assertIsNone(found["changes"])
        self.assertEqual({blind_spots.NOT_INDEXED}, self._spots(found))

    def test_consultar_nao_grava(self) -> None:
        file = store.index_file(self.root, PROJECT)
        before = dump(file)

        self._ask("revision", since=0)
        self._ask("composition")

        self.assertEqual(before, dump(file))


if __name__ == "__main__":
    unittest.main()
