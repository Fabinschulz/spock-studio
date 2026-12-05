import tempfile
import unittest

import _paths  # noqa: F401

from contracts.messages import ContractError, parse_search, parse_sync
from knowledge import graph, lookup
from knowledge import index as rag

PROJECT = "p-bbbbbbbbbbbb"


def _source(path: str, text: str, digest: str = "a", **links: list[str]) -> dict:
    return {"path": path, "hash": digest * 64, "text": text, **links}


class MapQueryTests(unittest.TestCase):
    SOURCES = [
        _source("src/Loja/Frete/Tabela.cs", "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n", "1"),
        _source("src/Loja/Pedidos/Fechamento.cs",
                "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao;\n}\n", "2"),
        _source("tests/Loja.Tests/FechamentoTests.cs",
                "using Loja.Pedidos;\n\nnamespace Loja.Tests;\n\npublic class FechamentoTests\n{\n    public void Fecha() { new Fechamento().Total(); }\n}\n", "3"),
        _source("web/src/servico/frete.ts", "export const frete = 1;\n", "4"),
        _source("web/src/pedido/tela.ts", "import { frete } from '../servico/frete';\nexport const tela = frete;\n", "5"),
        _source("legado/relatorio.go", "package main\n\nfunc Relatorio() {}\n", "6"),
        _source("legado/util.go", "package main\n\nfunc Util() {}\n", "7"),
        _source("scripts/limpa.sh", "echo ok\n", "8"),
        _source("docs/leia.txt", "texto\n", "9"),
    ]

    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        rag.sync(self.root, PROJECT, self.SOURCES)

    def _ask(self, op: str, *paths: str) -> dict:
        request = parse_search({
            "schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1,
            "graph": {"op": op, "paths": list(paths)},
        })
        reply = lookup.lookup(request)
        self.assertEqual([], reply["hits"])
        self.assertTrue(reply["indexed"])
        return reply["graph"]

    def test_o_resumo_conta_arquivos_relacoes_por_tipo_e_linguagens_sem_extrator(self) -> None:
        summary = self._ask("summary")

        self.assertEqual(9, summary["files"])
        self.assertEqual({"imports": 1, "uses": 1, "tests": 1}, summary["relations"])
        # .txt nao e codigo; .go e .sh sao codigo que nenhum extrator le.
        self.assertEqual([{"language": "go", "files": 2}, {"language": "shell", "files": 1}], summary["unmapped"])
        self.assertEqual((0, 0, 0), (summary["dependentsCut"], summary["commits"], summary["touches"]))

    def test_o_resumo_nao_conta_documentos_do_motor_como_arquivos_e_separa_os_commits(self) -> None:
        rag.sync(self.root, PROJECT, [_source("@activity/abc.md", "# Commit abc: ajusta frete\nData: 2026-01-02\n", "c",
                                              touches=["src/Loja/Frete/Tabela.cs", "web/src/servico/frete.ts"])], scope="activity")

        summary = self._ask("summary")

        self.assertEqual((9, 1, 2), (summary["files"], summary["commits"], summary["touches"]))
        self.assertEqual({"imports": 1, "uses": 1, "tests": 1}, summary["relations"])

    def test_o_resumo_conta_as_arestas_e_os_documentos_do_motor(self) -> None:
        rag.sync(self.root, PROJECT, [
            *self.SOURCES,
            _source("@analysis/visao-geral.md", "# Violacoes\n", "a", violates=["src/Loja/Pedidos/Fechamento.cs"]),
            _source("@external/github/pr-7.md", "# PR 7\n", "b", changes=["src/Loja/Frete/Tabela.cs", "web/src/servico/frete.ts"]),
            _source("@run/ex-1.md", "# Execucao\n", "c", anchors=["web/src/servico/frete.ts"]),
            _source("@review/rev-1.md", "# Revisao\n", "d", anchors=["web/src/servico/frete.ts"]),
            _source("@release/v1.md", "# v1\n", "e", includes=["@activity/abc.md"]),
        ])

        summary = self._ask("summary")

        self.assertEqual({"violates": 1, "changes": 2, "anchors": 2, "includes": 1}, summary["links"])
        self.assertEqual((1, 1, 1), (summary["runs"], summary["reviews"], summary["releases"]))
        # Os documentos do motor nunca contam como arquivo nem mudam as relacoes entre arquivos.
        self.assertEqual(9, summary["files"])
        self.assertEqual({"imports": 1, "uses": 1, "tests": 1}, summary["relations"])

    def test_dependentes_acima_do_corte_sao_contados(self) -> None:
        many = [_source(f"web/src/p{n}.ts", "import { frete } from './servico/frete';\n", f"{n % 10}") for n in range(graph.MAX_INCOMING + 5)]
        # Hash distinto por arquivo para o indice aceitar todos.
        for n, item in enumerate(many):
            item["hash"] = f"{n:064x}"
        rag.sync(self.root, PROJECT, [*self.SOURCES, *many])

        self.assertEqual(1, self._ask("summary")["dependentsCut"])

    def test_vizinhos_saem_por_arquivo_com_tipo_e_direcao(self) -> None:
        found = self._ask("neighbors", "src/Loja/Pedidos/Fechamento.cs", "scripts/limpa.sh")["neighbors"]

        self.assertEqual(
            {("src/Loja/Frete/Tabela.cs", "uses", "out"), ("tests/Loja.Tests/FechamentoTests.cs", "tests", "in")},
            {(item["path"], item["kind"], item["direction"]) for item in found["src/Loja/Pedidos/Fechamento.cs"]},
        )
        self.assertEqual([], found["scripts/limpa.sh"])

    def test_depends_traz_o_hash_indexado_de_cada_dependencia(self) -> None:
        found = self._ask("depends", "web/src/pedido/tela.ts", "scripts/limpa.sh")["depends"]

        self.assertEqual({"web/src/pedido/tela.ts": [{"path": "web/src/servico/frete.ts", "kind": "imports", "hash": "4" * 64}]}, found)

    def test_projeto_sem_indice_responde_vazio(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual(0, graph.summary(empty, PROJECT)["files"])
            self.assertEqual({}, graph.depends(empty, PROJECT, ["a.ts"]))

    def test_o_pedido_ao_mapa_e_recusado_quando_mal_formado(self) -> None:
        base = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1}
        for graph_field in ({"op": "tudo"}, {"op": "neighbors"}, {"op": "neighbors", "paths": ["../fora"]},
                            {"op": "depends", "paths": ["a\\b"]}, {"op": "depends", "paths": [f"a{n}" for n in range(101)]}, "neighbors"):
            with self.assertRaises(ContractError, msg=str(graph_field)):
                parse_search({**base, "graph": graph_field})


class LinkEdgesTests(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name

    def _edges(self, source: str) -> set[tuple[str, str]]:
        file = rag._index_file(self.root, PROJECT)
        with rag._session(file) as conn:
            return set(conn.execute("SELECT kind, target FROM edges WHERE source = ?", (source,)))

    def test_cada_tipo_de_aresta_do_motor_fica_na_tabela_e_sai_com_o_documento(self) -> None:
        rag.sync(self.root, PROJECT, [
            _source("src/a.py", "x = 1\n", "1"),
            _source("@analysis/visao-geral.md", "# Violacoes\n- src/a.py\n", "2", violates=["src/a.py"]),
            _source("@external/github/pr-7.md", "# PR 7\n", "3", changes=["src/a.py"]),
            _source("@run/ex-1.md", "# Execucao\n", "4", anchors=["src/a.py"]),
            _source("@release/v1.md", "# v1\n", "5", includes=["@activity/abc.md"]),
        ])

        self.assertEqual({("violates", "src/a.py")}, self._edges("@analysis/visao-geral.md"))
        self.assertEqual({("changes", "src/a.py")}, self._edges("@external/github/pr-7.md"))
        self.assertEqual({("anchors", "src/a.py")}, self._edges("@run/ex-1.md"))
        self.assertEqual({("includes", "@activity/abc.md")}, self._edges("@release/v1.md"))
        # Nenhuma delas e dependencia entre arquivos: o mapa estrutural continua o mesmo.
        self.assertEqual([], graph.neighbors(self.root, PROJECT, "src/a.py"))
        self.assertEqual({"files": 1, "imports": 0}, {"files": graph.summary(self.root, PROJECT)["files"], "imports": graph.summary(self.root, PROJECT)["relations"]["imports"]})

        rag.sync(self.root, PROJECT, [_source("src/a.py", "x = 1\n", "1")])
        self.assertEqual(set(), self._edges("@analysis/visao-geral.md"))

    def test_o_sync_recusa_lista_de_alvos_mal_formada(self) -> None:
        base = {"schema": "ai.knowledge.sync.v1", "projectId": PROJECT, "knowledgeRoot": self.root}
        bad = {"path": "@run/x.md", "hash": "a" * 64, "anchors": "src/a.py"}
        with self.assertRaises(ContractError):
            parse_sync({**base, "sources": [bad]})
        with self.assertRaises(ContractError):
            parse_sync({**base, "sources": [{**bad, "anchors": [f"f{n}" for n in range(201)]}]})
        parse_sync({**base, "sources": [{**bad, "anchors": ["src/a.py"]}]})


if __name__ == "__main__":
    unittest.main()
