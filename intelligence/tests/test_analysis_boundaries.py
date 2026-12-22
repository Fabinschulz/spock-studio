"""As fronteiras pelo índice de verdade: ``index.sync`` de um projeto com módulos, features, ciclo e relação ambígua, ``lookup`` com ``graph.op = boundaries`` e a validação do pedido."""

import json
import tempfile
import unittest

import _paths  # noqa: F401
from support_analysis import dump, source

from contracts import messages
from contracts.messages import BoundariesOptions, ContractError, parse_search
from knowledge import index as rag
from knowledge import lookup, store
from knowledge.analysis import boundaries

PROJECT = "p-eeeeeeeeeeee"

SOURCES = [
    # Módulos de .NET: Loja.Domain não depende de ninguém, Loja.Application usa o domínio, e o domínio usa a infraestrutura (a violação que a análise reconhece).
    ("src/Domain/Loja.Domain.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>\n"),
    ("src/Domain/Pedido.cs", "using Loja.Infra;\nnamespace Loja.Domain;\npublic class Pedido { public Repositorio R; }\n"),
    ("src/Application/Loja.Application.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>\n"),
    ("src/Application/Servico.cs", "using Loja.Domain;\nnamespace Loja.Application;\npublic class Servico { public Pedido P; }\n"),
    ("src/Infra/Loja.Infra.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\"></Project>\n"),
    ("src/Infra/Repositorio.cs", "using Loja.Domain;\nnamespace Loja.Infra;\npublic class Repositorio { public Pedido P; }\n"),
    # Frontend: duas features que se importam (ciclo), uma delas pelo interior, e shared importando feature.
    ("web/package.json", json.dumps({"name": "web", "dependencies": {"react": "1"}}) + "\n"),
    ("web/src/features/vagas/index.ts", "import { candidatar } from '../candidaturas/form/campos';\nexport const vagas = candidatar;\n"),
    ("web/src/features/candidaturas/index.ts", "import { vagas } from '../vagas';\nexport const candidaturas = vagas;\n"),
    ("web/src/features/candidaturas/form/campos.ts", "export const candidatar = 1;\n"),
    ("web/src/features/vagas/vagas.test.ts", "import { vagas } from './index';\nit('v', () => vagas);\n"),
    ("web/src/shared/ui.ts", "import { vagas } from '../features/vagas';\nexport const ui = vagas;\n"),
    ("web/src/shared/nada.ts", "export const nada = 1;\n"),
]


def _request(root: str, **options) -> messages.SearchRequest:
    body: dict = {"op": "boundaries"}
    if options:
        body["boundaries"] = options
    return parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "fronteiras", "knowledgeRoot": root, "limit": 1, "graph": body})


class _Index(unittest.TestCase):
    def setUp(self) -> None:
        self._root = tempfile.TemporaryDirectory()
        self.addCleanup(self._root.cleanup)
        self.root = self._root.name
        rag.sync(self.root, PROJECT, [source(path, text) for path, text in SOURCES])

    def _boundaries(self, **options) -> dict:
        reply = lookup.lookup(_request(self.root, **options))
        self.assertTrue(reply["indexed"])
        self.assertEqual([], reply["hits"])
        return reply["graph"]["boundaries"]

    @staticmethod
    def _link(found: dict, source_unit: str, target_unit: str) -> dict:
        return next(link for link in found["links"] if (link["source"], link["target"]) == (source_unit, target_unit))


class ModuleTests(_Index):
    def test_as_unidades_sao_os_modulos_com_o_manifesto_que_os_nomeia(self) -> None:
        found = self._boundaries()

        self.assertEqual(boundaries.MODULES, found["mode"])
        manifests = {unit["id"]: unit["manifest"] for unit in found["units"]}
        self.assertEqual("src/Domain/Loja.Domain.csproj", manifests["Loja.Domain"])
        self.assertEqual("src/Infra/Loja.Infra.csproj", manifests["Loja.Infra"])
        self.assertEqual("web/package.json", manifests["web"])

    def test_a_ligacao_traz_a_classe_a_aresta_de_exemplo_e_o_trecho_onde_o_extrator_a_viu(self) -> None:
        found = self._boundaries()

        link = self._link(found, "Loja.Domain", "Loja.Infra")
        self.assertGreaterEqual(link["total"], 1)
        self.assertEqual(link["total"], sum(link["byConfidence"].values()))
        edge = link["edges"][0]
        self.assertEqual("src/Domain/Pedido.cs", edge["source"])
        self.assertEqual("src/Infra/Repositorio.cs", edge["target"])
        self.assertIn(edge["confidence"], ("extracted", "inferred", "ambiguous"))
        self.assertIsNotNone(edge["evidence"])
        self.assertGreaterEqual(edge["evidence"]["startLine"], 1)

    def test_o_ciclo_entre_modulos_vem_do_motor(self) -> None:
        found = self._boundaries()

        nodes = [component["nodes"] for component in found["cycles"]["components"]]
        self.assertIn(["Loja.Domain", "Loja.Infra"], nodes)
        self.assertNotIn("Loja.Application", [node for group in nodes for node in group])

    def test_pontos_cegos_e_limites_em_toda_resposta_e_nenhum_campo_de_probabilidade(self) -> None:
        found = self._boundaries()

        self.assertNotEqual([], found["blindSpots"])
        self.assertNotEqual([], found["limitations"])
        for forbidden in ("probability", "probabilidade", "score", "likelihood"):
            self.assertNotIn(forbidden, json.dumps(found).lower())


class FolderTests(_Index):
    def _features(self, **options) -> dict:
        return self._boundaries(under="web/src/features", also=["web/src/shared"], **options)

    def test_as_unidades_sao_as_features_e_as_pastas_extras(self) -> None:
        found = self._features()

        self.assertEqual(boundaries.FOLDERS, found["mode"])
        files = {unit["id"]: (unit["files"], unit["testFiles"]) for unit in found["units"]}
        self.assertEqual({"candidaturas": (2, 0), "vagas": (2, 1), "web/src/shared": (2, 0)}, files)
        self.assertTrue(all(unit["manifest"] is None for unit in found["units"]))

    def test_a_ligacao_entre_features_mostra_o_arquivo_de_destino_para_dizer_se_e_interior(self) -> None:
        found = self._features()

        link = self._link(found, "vagas", "candidaturas")
        self.assertEqual(["web/src/features/candidaturas/form/campos.ts"], [edge["target"] for edge in link["edges"]])
        self.assertEqual("web/src/features/vagas/index.ts", link["edges"][0]["source"])

    def test_shared_importando_feature_e_uma_ligacao_da_pasta_extra(self) -> None:
        found = self._features()

        self.assertEqual("web/src/features/vagas/index.ts", self._link(found, "web/src/shared", "vagas")["edges"][0]["target"])

    def test_teste_nao_e_origem_de_ligacao_e_o_ciclo_entre_as_features_e_achado(self) -> None:
        found = self._features()

        self.assertFalse([link for link in found["links"] if any(edge["source"].endswith(".test.ts") for edge in link["edges"])])
        self.assertIn(["candidaturas", "vagas"], [component["nodes"] for component in found["cycles"]["components"]])

    def test_pasta_sem_arquivo_vira_ponto_cego(self) -> None:
        found = self._boundaries(under="web/src/nada")

        self.assertEqual([], found["units"])
        self.assertIn(boundaries.EMPTY_FOLDERS, [spot["kind"] for spot in found["blindSpots"]])

    def test_o_teto_de_ligacoes_e_de_exemplos_corta_e_diz(self) -> None:
        found = self._features(maxLinks=1, maxPerLink=1)

        self.assertEqual(1, len(found["links"]))
        self.assertGreaterEqual(found["cut"]["links"], 1)
        self.assertIn(boundaries.LINKS_CUT, [spot["kind"] for spot in found["blindSpots"]])


class ContractTests(_Index):
    def test_sem_indice_a_resposta_tem_a_mesma_forma_e_o_ponto_cego(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            found = lookup.lookup(_request(empty))["graph"]["boundaries"]

        self.assertEqual([], found["units"])
        self.assertIsNone(found["graphRevision"])
        self.assertEqual(["not_indexed"], [spot["kind"] for spot in found["blindSpots"]])

    def test_consultar_nao_grava_nada_alem_do_cache(self) -> None:
        file = store.index_file(self.root, PROJECT)
        before = dump(file)

        self._boundaries()
        self._boundaries(under="web/src/features")

        self.assertEqual(before, dump(file))

    def test_a_segunda_pergunta_sai_do_cache_igual_a_primeira(self) -> None:
        self.assertEqual(self._boundaries(), self._boundaries())

    def test_pedido_invalido_e_recusado_com_a_causa(self) -> None:
        for options, name in [
            ({"under": "/web"}, "graph.boundaries.under"),
            ({"under": "web/"}, "graph.boundaries.under"),
            ({"under": "../web"}, "graph.boundaries.under"),
            ({"also": ["web/src/shared"]}, "graph.boundaries.also"),
            ({"under": "web", "also": ["a"] * 9}, "graph.boundaries.also"),
            ({"maxPerLink": 0}, "graph.boundaries.maxPerLink"),
            ({"maxLinks": 5000}, "graph.boundaries.maxLinks"),
            ({"depth": 3}, "graph.boundaries"),
        ]:
            with self.subTest(options), self.assertRaises(ContractError) as raised:
                _request(self.root, **options)
            self.assertIn(name, str(raised.exception))

    def test_as_opcoes_so_valem_na_operacao_dela_e_sem_caminhos(self) -> None:
        for body in [{"op": "summary", "boundaries": {}}, {"op": "boundaries", "paths": ["src/a.ts"]}]:
            with self.subTest(body), self.assertRaises(ContractError):
                parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "x", "knowledgeRoot": self.root, "limit": 1, "graph": body})

    def test_os_padroes_do_contrato(self) -> None:
        options = BoundariesOptions()

        self.assertEqual((messages.BOUNDARIES_DEFAULT_PER_LINK, messages.BOUNDARIES_DEFAULT_LINKS), (options.max_per_link, options.max_links))


if __name__ == "__main__":
    unittest.main()
