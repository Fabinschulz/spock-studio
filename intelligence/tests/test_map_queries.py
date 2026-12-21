import tempfile
import unittest
from pathlib import Path

import _paths  # noqa: F401

from contracts.messages import ContractError, parse_search, parse_sync
from knowledge import graph, lookup, store
from knowledge import index as rag

PROJECT = "p-bbbbbbbbbbbb"


def _source(path: str, text: str, digest: str = "a", **links: list[str]) -> dict:
    return {"path": path, "hash": digest * 64, "text": text, **links}


class _MapIndex(unittest.TestCase):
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


class MapQueryTests(_MapIndex):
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

    def test_definitions_diz_onde_o_nome_e_declarado_com_a_linha(self) -> None:
        found = self._ask("definitions", "Tabela", "fechamento", "NaoExiste")["definitions"]

        self.assertEqual(
            [("src/Loja/Frete/Tabela.cs", 3), ("src/Loja/Pedidos/Fechamento.cs", 5)],
            sorted((item["path"], item["line"]) for item in found),
        )
        self.assertTrue(all(item["indexedAt"] for item in found))

    def test_definitions_nao_acha_documentos_do_motor_nem_commits(self) -> None:
        rag.sync(self.root, PROJECT, [_source("@activity/abc.md", "# Commit abc: ajusta Tabela\nData: 2026-01-02\n", "c")], scope="activity")

        self.assertEqual(["src/Loja/Frete/Tabela.cs"], [item["path"] for item in self._ask("definitions", "Tabela")["definitions"]])

    def test_definitions_poe_o_teste_depois_do_codigo_de_producao(self) -> None:
        rag.sync(self.root, PROJECT, [*self.SOURCES, _source("tests/TabelaTests.cs", "namespace Loja.Tests;\n\npublic class Tabela\n{\n}\n", "d")])

        self.assertEqual(
            ["src/Loja/Frete/Tabela.cs", "tests/TabelaTests.cs"], [item["path"] for item in self._ask("definitions", "Tabela")["definitions"]]
        )

    def test_dependents_traz_so_quem_depende_com_o_tipo_e_o_corte(self) -> None:
        found = self._ask("dependents", "src/Loja/Pedidos/Fechamento.cs", "src/Loja/Frete/Tabela.cs", "scripts/limpa.sh")["dependents"]

        self.assertEqual(
            {"dependents": [{"path": "tests/Loja.Tests/FechamentoTests.cs", "kind": "tests"}], "cut": False},
            found["src/Loja/Pedidos/Fechamento.cs"],
        )
        self.assertEqual([{"path": "src/Loja/Pedidos/Fechamento.cs", "kind": "uses"}], found["src/Loja/Frete/Tabela.cs"]["dependents"])
        self.assertEqual({"dependents": [], "cut": False}, found["scripts/limpa.sh"])

    def test_dependents_diz_quando_o_indice_cortou_os_dependentes(self) -> None:
        many = [_source(f"web/src/p{n}.ts", "import { frete } from './servico/frete';\n") for n in range(graph.MAX_INCOMING + 5)]
        for n, item in enumerate(many):
            item["hash"] = f"{n:064x}"
        rag.sync(self.root, PROJECT, [*self.SOURCES, *many])

        found = self._ask("dependents", "web/src/servico/frete.ts")["dependents"]["web/src/servico/frete.ts"]

        self.assertTrue(found["cut"])
        self.assertLessEqual(len(found["dependents"]), graph.MAX_INCOMING)

    def test_of_files_diz_o_estado_de_cada_arquivo_e_o_que_o_mapa_registra(self) -> None:
        found = {item["file"]: item for item in graph.of_files(
            self.root, PROJECT,
            ["src/Loja/Pedidos/Fechamento.cs", "src/Loja/Frete/Tabela.cs", "legado/relatorio.go", "docs/leia.txt", "sumiu.cs"],
        )}

        fechamento = found["src/Loja/Pedidos/Fechamento.cs"]
        self.assertEqual("read", fechamento["state"])
        self.assertTrue(fechamento["indexedAt"])
        self.assertEqual({"total": 1, "items": [{"file": "src/Loja/Frete/Tabela.cs", "kind": "uses"}]}, fechamento["dependencies"])
        self.assertEqual({"total": 1, "cut": False, "items": [{"file": "tests/Loja.Tests/FechamentoTests.cs", "kind": "tests"}]}, fechamento["dependents"])
        self.assertEqual("unmapped", found["legado/relatorio.go"]["state"])
        self.assertEqual("noExtractor", found["docs/leia.txt"]["state"])
        self.assertEqual(("notIndexed", None), (found["sumiu.cs"]["state"], found["sumiu.cs"]["indexedAt"]))
        for name in ("legado/relatorio.go", "docs/leia.txt", "sumiu.cs"):
            self.assertEqual({"total": 0, "cut": False, "items": []}, found[name]["dependents"])
            self.assertEqual({"total": 0, "items": []}, found[name]["dependencies"])

    def test_of_files_le_arquivo_sem_relacao_como_lido_com_listas_vazias(self) -> None:
        entry = graph.of_files(self.root, PROJECT, ["web/src/pedido/tela.ts"])[0]

        self.assertEqual("read", entry["state"])
        self.assertEqual([], entry["dependents"]["items"])
        self.assertEqual("imports", entry["dependencies"]["items"][0]["kind"])

    def test_of_files_poe_testes_primeiro_e_corta_com_o_total_verdadeiro(self) -> None:
        many = [_source(f"web/src/p{n:02d}.ts", "import { frete } from './servico/frete';\n", "f") for n in range(30)]
        many.append(_source("web/src/servico/frete.test.ts", "import { frete } from './frete';\n", "e"))
        for n, item in enumerate(many):
            item["hash"] = f"{n + 100:064x}"
        rag.sync(self.root, PROJECT, [*self.SOURCES, *many])

        side = graph.of_files(self.root, PROJECT, ["web/src/servico/frete.ts"], limit=20)[0]["dependents"]

        self.assertEqual(32, side["total"])
        self.assertEqual(20, len(side["items"]))
        self.assertEqual({"file": "web/src/servico/frete.test.ts", "kind": "tests"}, side["items"][0])
        self.assertEqual(["imports"] * 19, [item["kind"] for item in side["items"][1:]])
        self.assertEqual(sorted(item["file"] for item in side["items"][1:]), [item["file"] for item in side["items"][1:]])
        self.assertFalse(side["cut"])

    def test_of_files_para_de_ler_quando_pedem_e_os_que_faltam_saem_nao_lidos(self) -> None:
        calls = iter([False, True, True])

        found = graph.of_files(self.root, PROJECT, ["src/Loja/Frete/Tabela.cs", "web/src/pedido/tela.ts", "docs/leia.txt"], stop=lambda: next(calls))

        self.assertEqual(["read", "notRead", "notRead"], [item["state"] for item in found])

    def test_of_files_sem_indice_diz_que_nada_esta_indexado(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            found = graph.of_files(empty, PROJECT, ["a.ts"])
        self.assertEqual(["notIndexed"], [item["state"] for item in found])

    def test_projeto_sem_indice_responde_vazio(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual(0, graph.summary(empty, PROJECT)["files"])
            self.assertEqual({}, graph.depends(empty, PROJECT, ["a.ts"]))
            self.assertEqual([], graph.definitions(empty, PROJECT, ["Tabela"]))
            self.assertEqual({}, graph.users(empty, PROJECT, ["a.ts"]))

    def test_o_pedido_ao_mapa_e_recusado_quando_mal_formado(self) -> None:
        base = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1}
        for graph_field in ({"op": "tudo"}, {"op": "neighbors"}, {"op": "neighbors", "paths": ["../fora"]},
                            {"op": "depends", "paths": ["a\\b"]}, {"op": "depends", "paths": [f"a{n}" for n in range(101)]}, "neighbors",
                            {"op": "definitions", "paths": ["Tabela; DROP"]}, {"op": "definitions", "paths": ["1Tabela"]},
                            {"op": "definitions", "paths": ["a/b"]}, {"op": "dependents"}):
            with self.assertRaises(ContractError, msg=str(graph_field)):
                parse_search({**base, "graph": graph_field})


class NeighborsRootTests(_MapIndex):
    """``graph.root`` é a pasta do projeto: só com ela a consulta de vizinhos confere o trecho gravado contra o arquivo de hoje."""

    def setUp(self) -> None:
        super().setUp()
        self.project = tempfile.TemporaryDirectory()
        self.addCleanup(self.project.cleanup)
        for source in self.SOURCES:
            target = Path(self.project.name) / source["path"]
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(source["text"].encode("utf-8"))

    def _neighbors(self, root: str | None) -> list[dict]:
        graph_field: dict = {"op": "neighbors", "paths": ["src/Loja/Pedidos/Fechamento.cs"]}
        if root is not None:
            graph_field["root"] = root
        request = parse_search({
            "schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1,
            "graph": graph_field,
        })
        found = lookup.lookup(request)["graph"]["neighbors"]["src/Loja/Pedidos/Fechamento.cs"]
        return [item for item in found if item["direction"] == "out"]

    def test_sem_a_pasta_do_projeto_o_vizinho_nao_traz_stale(self) -> None:
        self.assertTrue(all("stale" not in item for item in self._neighbors(None)))

    def test_com_a_pasta_do_projeto_o_arquivo_igual_ao_indexado_nao_esta_velho(self) -> None:
        out = self._neighbors(self.project.name)

        self.assertTrue(out)
        self.assertTrue(all(item["stale"] is False for item in out))

    def test_com_a_pasta_do_projeto_o_arquivo_que_mudou_deixa_a_relacao_velha(self) -> None:
        (Path(self.project.name) / "src/Loja/Pedidos/Fechamento.cs").write_text("namespace Loja.Pedidos;\n\npublic class Fechamento { }\n", encoding="utf-8")

        self.assertTrue(all(item["stale"] is True for item in self._neighbors(self.project.name)))

    def test_a_pasta_so_vale_para_vizinhos_e_nao_pode_ser_outra_coisa_que_texto(self) -> None:
        base = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1}
        for graph_field in ({"op": "summary", "root": "x"}, {"op": "neighbors", "paths": ["a.ts"], "root": 3},
                            {"op": "neighbors", "paths": ["a.ts"], "root": "x" * 1001}):
            with self.assertRaises(ContractError, msg=str(graph_field)):
                parse_search({**base, "graph": graph_field})
        self.assertEqual("", parse_search({**base, "graph": {"op": "neighbors", "paths": ["a.ts"]}}).graph_root)


class SnapshotTests(_MapIndex):
    """O mapa para a tela, em dois níveis, sobre os mesmos arquivos das consultas por caminho."""

    def _modules(self) -> dict[str, dict]:
        return {item["id"]: item for item in self._ask("snapshot")["modules"]}

    def test_a_visao_geral_traz_os_modulos_com_arquivos_linguagens_sem_extrator_e_relacoes_dentro(self) -> None:
        modules = self._modules()

        self.assertEqual({"src/Loja", "tests", "web/src", "legado", "scripts", "docs"}, set(modules))
        self.assertEqual((2, 1, 0), (modules["src/Loja"]["files"], modules["src/Loja"]["internal"], modules["src/Loja"]["unmapped"]))
        self.assertEqual((2, 1), (modules["web/src"]["files"], modules["web/src"]["internal"]))
        self.assertEqual((2, 2), (modules["legado"]["files"], modules["legado"]["unmapped"]))
        self.assertEqual((1, 1), (modules["scripts"]["files"], modules["scripts"]["unmapped"]))
        # Os módulos maiores primeiro, e o desempate pelo nome.
        self.assertEqual(["legado", "src/Loja", "web/src"], [item["id"] for item in self._ask("snapshot")["modules"]][:3])

    def test_a_relacao_entre_modulos_conta_os_pares_de_arquivos_e_deixa_a_interna_de_fora(self) -> None:
        graph_ = self._ask("snapshot")

        self.assertEqual([{"source": "tests", "target": "src/Loja", "kind": "tests", "count": 1, "ambiguous": 0}], graph_["links"])
        self.assertEqual(0, graph_["linksCut"])

    def test_a_visao_geral_conta_a_evidencia_por_modulo_sem_contar_documentos_do_motor_como_arquivo(self) -> None:
        rag.sync(self.root, PROJECT, [
            *self.SOURCES,
            _source("@activity/abc.md", "# Commit abc\nData: 2026-01-02\n", "c", touches=["src/Loja/Frete/Tabela.cs", "src/Loja/Pedidos/Fechamento.cs"]),
            _source("@analysis/visao-geral.md", "# Violacoes\n", "a", violates=["src/Loja/Pedidos/Fechamento.cs"]),
            _source("@run/ex-1.md", "# Execucao\n", "d", anchors=["web/src/servico/frete.ts"]),
            _source("@external/github/pr-7.md", "# PR 7\n", "b", changes=["web/src/servico/frete.ts"]),
        ])
        rag.sync(self.root, PROJECT, [_source("@activity/abc.md", "# Commit abc\nData: 2026-01-02\n", "c",
                                              touches=["src/Loja/Frete/Tabela.cs", "src/Loja/Pedidos/Fechamento.cs"])], scope="activity")

        modules = self._modules()

        self.assertEqual((1, 1, 0, 0), tuple(modules["src/Loja"][name] for name in ("commits", "violations", "anchored", "pullRequests")))
        self.assertEqual((0, 0, 1, 1), tuple(modules["web/src"][name] for name in ("commits", "violations", "anchored", "pullRequests")))
        self.assertNotIn("@analysis", modules)
        self.assertEqual(9, sum(item["files"] for item in modules.values()))

    def test_o_modulo_traz_os_arquivos_por_grau_as_relacoes_dentro_e_o_que_chega_de_fora(self) -> None:
        detail = self._ask("snapshot", "src/Loja")

        self.assertEqual(("src/Loja", 2, False), (detail["module"], detail["members"], detail["truncated"]))
        self.assertEqual(["src/Loja/Pedidos/Fechamento.cs", "src/Loja/Frete/Tabela.cs"], [item["path"] for item in detail["files"]])
        self.assertEqual([2, 1], [item["degree"] for item in detail["files"]])
        self.assertEqual(
            [{"source": "src/Loja/Pedidos/Fechamento.cs", "target": "src/Loja/Frete/Tabela.cs", "kind": "uses", "confidence": "inferred"}], detail["links"]
        )
        self.assertEqual(
            [{"file": "src/Loja/Pedidos/Fechamento.cs", "module": "tests", "kind": "tests", "direction": "in", "count": 1}],
            detail["external"],
        )
        self.assertFalse(any(item["test"] or item["unmapped"] for item in detail["files"]))

    def test_o_modulo_diz_para_onde_os_arquivos_dele_apontam_fora_dele(self) -> None:
        detail = self._ask("snapshot", "tests")

        self.assertEqual(
            [{"file": "tests/Loja.Tests/FechamentoTests.cs", "module": "src/Loja", "kind": "tests", "direction": "out", "count": 1}],
            detail["external"],
        )
        self.assertTrue(detail["files"][0]["test"])

    def test_o_arquivo_traz_a_propria_evidencia_e_a_marca_de_sem_extrator(self) -> None:
        rag.sync(self.root, PROJECT, [
            *self.SOURCES,
            _source("@analysis/visao-geral.md", "# Violacoes\n", "a", violates=["legado/util.go"]),
        ])

        files = {item["path"]: item for item in self._ask("snapshot", "legado")["files"]}

        self.assertEqual((1, True), (files["legado/util.go"]["violations"], files["legado/util.go"]["unmapped"]))
        self.assertEqual((0, True), (files["legado/relatorio.go"]["violations"], files["legado/relatorio.go"]["unmapped"]))

    def test_os_arquivos_da_raiz_tem_nome_proprio_e_modulo_desconhecido_volta_vazio(self) -> None:
        rag.sync(self.root, PROJECT, [*self.SOURCES, _source("setup.py", "x = 1\n", "f")])

        self.assertIn(".", self._modules())
        self.assertEqual(["setup.py"], [item["path"] for item in self._ask("snapshot", ".")["files"]])
        empty = self._ask("snapshot", "nao/existe")
        self.assertEqual((0, [], []), (empty["members"], empty["files"], empty["external"]))

    def test_o_modulo_grande_entrega_so_os_de_maior_grau_e_diz_quantos_tem(self) -> None:
        many = [_source(f"big/f{n:03}.py", "x = 1\n", f"{n:x}") for n in range(graph.MAX_SNAPSHOT_FILES + 5)]
        for n, item in enumerate(many):
            item["hash"] = f"{n:064x}"
        hub = _source("big/hub.py", "from f001 import x\n", "9")
        rag.sync(self.root, PROJECT, [*self.SOURCES, *many, hub])

        detail = self._ask("snapshot", "big")

        self.assertEqual((graph.MAX_SNAPSHOT_FILES + 6, True, graph.MAX_SNAPSHOT_FILES), (detail["members"], detail["truncated"], len(detail["files"])))
        shown = {item["path"] for item in detail["files"]}
        self.assertTrue({"big/hub.py", "big/f001.py"} <= shown)
        self.assertTrue(all(link["source"] in shown and link["target"] in shown for link in detail["links"]))

    def test_projeto_sem_indice_nao_tem_mapa_nem_cria_arquivo(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual({"module": None, "modules": [], "links": [], "linksCut": 0}, graph.snapshot(empty, PROJECT))
            self.assertEqual(0, graph.snapshot(empty, PROJECT, "src")["members"])
            self.assertFalse(store.index_file(empty, PROJECT).exists())

    def test_o_pedido_do_mapa_aceita_zero_ou_um_modulo_e_recusa_mais_que_isso(self) -> None:
        base = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1}
        self.assertEqual(("snapshot", ()), (parse_search({**base, "graph": {"op": "snapshot"}}).graph_op, parse_search({**base, "graph": {"op": "snapshot"}}).graph_paths))
        self.assertEqual(("src/Loja",), parse_search({**base, "graph": {"op": "snapshot", "paths": ["src/Loja"]}}).graph_paths)
        for paths in (["a", "b"], ["../fora"], ["a\\b"]):
            with self.assertRaises(ContractError, msg=str(paths)):
                parse_search({**base, "graph": {"op": "snapshot", "paths": paths}})


class LinkEdgesTests(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name

    def _edges(self, source: str) -> set[tuple[str, str]]:
        file = store.index_file(self.root, PROJECT)
        with store.session(file) as conn:
            return set(conn.execute("SELECT kind, target_key FROM graph_edges WHERE owner_file = ?", (source,)))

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


class SeriesTests(_MapIndex):
    """Commits por mês, no projeto e em cada módulo, lidos do índice: só contagem."""

    def _commit(self, name: str, day: str | None, *touches: str) -> dict:
        header = f"# Commit {name}: ajusta\n" + (f"Data: {day}\n" if day else "")
        return _source(f"@activity/{name}.md", header + "Registro do historico.\n", name[0] * 1, touches=list(touches))

    def _sync(self, *commits: dict) -> None:
        for n, item in enumerate(commits):
            item["hash"] = f"{n + 1:064x}"
        rag.sync(self.root, PROJECT, list(commits), scope="activity")

    def test_conta_por_mes_no_projeto_e_por_modulo(self) -> None:
        self._sync(
            self._commit("c1", "2026-01-05", "src/Loja/Frete/Tabela.cs"),
            self._commit("c2", "2026-01-20T10:00:00Z", "src/Loja/Frete/Tabela.cs", "web/src/servico/frete.ts"),
            self._commit("c3", "2026-03-02", "web/src/pedido/tela.ts"),
        )

        found = self._ask("series")

        self.assertEqual(("2026-01", "2026-03", 3, 0, 3), (found["from"], found["to"], found["commits"], found["undated"], found["documents"]))
        self.assertEqual([{"month": "2026-01", "commits": 2}, {"month": "2026-03", "commits": 1}], found["project"])
        modules = {item["id"]: item for item in found["modules"]}
        self.assertEqual([{"month": "2026-01", "commits": 2}], modules["src/Loja"]["months"])
        self.assertEqual(
            [{"month": "2026-01", "commits": 1}, {"month": "2026-03", "commits": 1}], modules["web/src"]["months"]
        )
        self.assertEqual(["src/Loja", "web/src"], sorted(modules))
        self.assertEqual((2, 2), (modules["src/Loja"]["total"], modules["web/src"]["total"]))

    def test_commit_em_dois_modulos_conta_nos_dois_e_uma_vez_no_projeto(self) -> None:
        self._sync(self._commit("c1", "2026-02-10", "src/Loja/Frete/Tabela.cs", "src/Loja/Pedidos/Fechamento.cs", "legado/util.go"))

        found = self._ask("series")

        self.assertEqual([{"month": "2026-02", "commits": 1}], found["project"])
        self.assertEqual({("src/Loja", 1), ("legado", 1)}, {(item["id"], item["total"]) for item in found["modules"]})

    def test_arquivo_apagado_depois_nao_conta_no_modulo_mas_o_commit_conta_no_projeto(self) -> None:
        self._sync(self._commit("c1", "2026-02-10", "src/Loja/Frete/Tabela.cs", "src/Loja/Antigo.cs"))

        found = self._ask("series")

        # O arquivo antigo nunca esteve na lista de arquivos do indice: a aresta nao tem destino e nao soma modulo.
        self.assertEqual(1, found["commits"])
        self.assertEqual([("src/Loja", 1)], [(item["id"], item["total"]) for item in found["modules"]])

    def test_commit_sem_data_fica_fora_da_serie_e_entra_em_undated(self) -> None:
        self._sync(self._commit("c1", "2026-02-10", "src/Loja/Frete/Tabela.cs"), self._commit("c2", None, "src/Loja/Frete/Tabela.cs"))

        found = self._ask("series")

        self.assertEqual((1, 1, 2), (found["commits"], found["undated"], found["documents"]))
        self.assertEqual(1, found["modules"][0]["total"])

    def test_arquivos_da_raiz_saem_como_ponto(self) -> None:
        rag.sync(self.root, PROJECT, [*self.SOURCES, _source("setup.py", "x = 1\n", "b")])
        self._sync(self._commit("c1", "2026-02-10", "setup.py"))

        self.assertEqual(["."], [item["id"] for item in self._ask("series")["modules"]])

    def test_sem_commits_ou_sem_indice_volta_vazio(self) -> None:
        found = self._ask("series")
        self.assertEqual((None, None, 0, 0, [], []), (found["from"], found["to"], found["commits"], found["undated"], found["project"], found["modules"]))
        with tempfile.TemporaryDirectory() as empty:
            self.assertEqual(0, graph.series(empty, PROJECT)["documents"])

    def test_so_os_quarenta_modulos_mais_ativos_entram_e_o_resto_e_contado(self) -> None:
        many = [_source(f"m{n:02}/a.py", "x = 1\n", "d") for n in range(graph.MAX_SERIES_MODULES + 3)]
        for n, item in enumerate(many):
            item["hash"] = f"{n + 100:064x}"
        rag.sync(self.root, PROJECT, [*self.SOURCES, *many])
        self._sync(*[self._commit(f"k{n:02}", "2026-02-10", f"m{n:02}/a.py") for n in range(graph.MAX_SERIES_MODULES + 3)])

        found = self._ask("series")

        self.assertEqual((graph.MAX_SERIES_MODULES, 3), (len(found["modules"]), found["modulesCut"]))
        self.assertEqual(graph.MAX_SERIES_MODULES + 3, found["commits"])

    def test_a_resposta_nao_traz_sha_mensagem_nem_caminho(self) -> None:
        self._sync(self._commit("segredo123", "2026-02-10", "src/Loja/Frete/Tabela.cs"))

        text = repr(self._ask("series"))

        for forbidden in ("segredo123", "ajusta", "Tabela.cs", "@activity"):
            self.assertNotIn(forbidden, text)

    def test_series_nao_aceita_caminhos(self) -> None:
        base = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": self.root, "limit": 1}
        with self.assertRaises(ContractError):
            parse_search({**base, "graph": {"op": "series", "paths": ["src"]}})
        self.assertEqual(("series", ()), (parse_search({**base, "graph": {"op": "series"}}).graph_op, parse_search({**base, "graph": {"op": "series"}}).graph_paths))


if __name__ == "__main__":
    unittest.main()
