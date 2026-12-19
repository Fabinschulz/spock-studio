"""O filtro por área vale dentro do índice, antes do corte dos melhores, e a contagem por área diz de onde vem: uma área dominada por outra
ainda recebe os melhores dela, e o número que sai é o que a janela de candidatos viu."""

import tempfile
import unittest

import _paths  # noqa: F401

from contracts.messages import ContractError, parse_search
from knowledge import index, retrieval
from knowledge.lookup import lookup

PROJECT = "p-aaaaaaaaaaaa"
AREAS = {
    "decision": ["@decision/"],
    "reference": ["@reference/"],
    "activity": ["@activity/"],
    "work": ["@run/", "@review/", "@release/"],
}


def _hash(seed: int) -> str:
    return f"{seed:x}".rjust(64, "0")


def _doc(path: str, text: str, seed: int) -> dict:
    return {"path": path, "hash": _hash(seed), "text": text}


def _request(query: str, scope: dict | None = None, limit: int = 10, **extra) -> dict:
    body = {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": query, "limit": limit, **extra}
    if scope is not None:
        body["scope"] = scope
    return body


class AreaScopeTests(unittest.TestCase):
    """Sessenta arquivos que falam muito de estorno e poucos documentos de outras áreas que falam pouco: sem restrição, o topo é só arquivo."""

    def setUp(self) -> None:
        self._temp = tempfile.TemporaryDirectory()
        self.root = self._temp.name
        self.addCleanup(self._temp.cleanup)
        files = [_doc(f"docs/estorno{n:02d}.md", f"# Estorno {n}\n\nEstorno do boleto vencido: o estorno do boleto sai em {n} dias.", n) for n in range(60)]
        # Uma sincronização só: a lista de fontes é a do projeto inteiro, e o que não vier nela sai do índice.
        index.sync(self.root, PROJECT, [
            *files,
            _doc("@decision/dec-000000000001.md", "# Decisão registrada: prazo\n\n" + "Contexto da decisão sobre prazos de pagamento. " * 14 + "Um estorno entra no prazo.", 101),
            _doc("@decision/dec-000000000002.md", "# Decisão registrada: limite\n\n" + "Contexto da decisão sobre limites de crédito. " * 14 + "O estorno tem limite.", 102),
            _doc("@reference/seguranca/estorno.md", "# Estorno seguro\n\n" + "Referência de segurança para operações financeiras. " * 12 + "Todo estorno pede dupla conferência.", 103),
        ])
        index.sync(self.root, PROJECT, [
            {**_doc("@activity/aaa1111111.md", "# Commit aaa1111111: Corrige o estorno\nData: 2026-12-01\nCorpo.", 201), "touches": ["docs/estorno00.md"]},
        ], "activity")

    def _search(self, query: str = "estorno do boleto", scope: dict | None = None, **extra) -> dict:
        return lookup(parse_search(_request(query, scope, **extra, knowledgeRoot=self.root)))

    @staticmethod
    def _paths(found: dict) -> list[str]:
        return [hit["filePath"] for hit in found["hits"]]

    def test_sem_restricao_o_topo_do_indice_inteiro_e_so_arquivo_e_a_area_dominada_nao_aparece(self) -> None:
        found = self._search()
        self.assertEqual(10, len(found["hits"]))
        self.assertFalse([path for path in self._paths(found) if path.startswith("@")])

    def test_a_area_pedida_recebe_os_melhores_dela_e_nao_o_que_sobrou_do_topo_geral(self) -> None:
        found = self._search(scope={"areas": AREAS, "only": ["decision"]})
        self.assertEqual({"@decision/dec-000000000001.md", "@decision/dec-000000000002.md"}, set(self._paths(found)))

        found = self._search(scope={"areas": AREAS, "only": ["reference"]})
        self.assertEqual(["@reference/seguranca/estorno.md"], self._paths(found))

    def test_varias_areas_juntas_somam_os_candidatos_delas_e_file_exclui_so_as_que_ficaram_de_fora(self) -> None:
        both = self._search(scope={"areas": AREAS, "only": ["decision", "reference"]})
        self.assertEqual(3, len(both["hits"]))
        self.assertTrue(all(path.startswith("@") for path in self._paths(both)))

        files = self._search(scope={"areas": AREAS, "only": ["file"]})
        self.assertEqual(10, len(files["hits"]))
        self.assertFalse([path for path in self._paths(files) if path.startswith("@")])

    def test_arquivo_e_decisao_pedidos_juntos_deixam_de_fora_o_resto(self) -> None:
        found = self._search(scope={"areas": AREAS, "only": ["file", "decision"]}, limit=10)
        self.assertFalse([path for path in self._paths(found) if path.startswith(("@reference/", "@activity/"))])

    def test_commit_so_aparece_quando_a_area_de_atividade_e_pedida(self) -> None:
        self.assertEqual(["@activity/aaa1111111.md"], self._paths(self._search(scope={"areas": AREAS, "only": ["activity"]})))
        everything = self._search(scope={"areas": AREAS, "only": ["file", "activity"]}, limit=10)
        self.assertEqual(10, len(everything["hits"]))
        default = self._search(scope={"areas": AREAS})
        self.assertFalse([path for path in self._paths(default) if path.startswith("@activity/")])

    def test_a_contagem_e_exata_abaixo_da_janela_e_diz_pelo_menos_quando_ela_encheu(self) -> None:
        counts = self._search(scope={"areas": AREAS})["areaCounts"]
        self.assertEqual(retrieval.COUNT_WINDOW, counts["window"])
        self.assertEqual({"count": 50, "atLeast": True}, counts["areas"]["file"])
        self.assertEqual({"count": 2, "atLeast": False}, counts["areas"]["decision"])
        self.assertEqual({"count": 1, "atLeast": False}, counts["areas"]["reference"])
        self.assertEqual({"count": 1, "atLeast": False}, counts["areas"]["activity"])
        self.assertEqual({"count": 0, "atLeast": False}, counts["areas"]["work"])
        self.assertEqual(["file", "decision", "reference", "activity", "work"], list(counts["areas"]))

    def test_a_contagem_nao_muda_com_a_area_escolhida_e_a_pergunta_sem_resultado_conta_zero(self) -> None:
        free = self._search(scope={"areas": AREAS})["areaCounts"]
        chosen = self._search(scope={"areas": AREAS, "only": ["decision"]})["areaCounts"]
        self.assertEqual(free, chosen)

        nothing = self._search("zzzinexistente", scope={"areas": AREAS})
        self.assertEqual([], nothing["hits"])
        self.assertTrue(all(item == {"count": 0, "atLeast": False} for item in nothing["areaCounts"]["areas"].values()))

    def test_sem_escopo_a_resposta_e_a_de_antes_sem_contagem(self) -> None:
        found = self._search()
        self.assertNotIn("areaCounts", found)
        self.assertEqual(self._paths(found), [hit["filePath"] for hit in retrieval.search_traced(self.root, PROJECT, "estorno do boleto", 10)[0]])

    def test_o_escopo_vazio_de_areas_pedidas_busca_como_antes_mas_conta(self) -> None:
        free = self._search(scope={"areas": AREAS})
        self.assertEqual(self._paths(self._search()), self._paths(free))
        self.assertIn("areaCounts", free)

    def test_sem_indice_nao_ha_contagem(self) -> None:
        with tempfile.TemporaryDirectory() as empty:
            found = lookup(parse_search(_request("estorno", {"areas": AREAS}, knowledgeRoot=empty)))
        self.assertFalse(found["indexed"])
        self.assertNotIn("areaCounts", found)

    def test_a_contagem_respeita_a_stack_do_projeto_como_a_busca(self) -> None:
        with tempfile.TemporaryDirectory() as root:
            index.sync(root, PROJECT, [
                _doc("@reference/catalogo/angular.md", "---\ntechnologies: angular\n---\n# Angular\n\nSignals guardam o estado da tela.\n", 1),
                _doc("@reference/catalogo/react.md", "---\ntechnologies: react\n---\n# React\n\nO estado da tela fica no servidor.\n", 2),
                _doc("@reference/catalogo/geral.md", "# Princípios\n\nO estado da tela fica perto de quem o usa.\n", 3),
                _doc("docs/estado.md", "# Estado\n\nO estado da tela deste projeto fica no hook useCart.\n", 4),
            ])
            free = retrieval.area_counts(root, PROJECT, "estado da tela", AREAS_TUPLES)
            react = retrieval.area_counts(root, PROJECT, "estado da tela", AREAS_TUPLES, ["react"])
            body = {**_request("estado da tela", {"areas": AREAS, "only": ["reference"]}), "knowledgeRoot": root, "filters": {"technologies": ["react"]}}
            found = lookup(parse_search(body))
        self.assertEqual({"count": 3, "atLeast": False}, free["reference"])
        self.assertEqual({"count": 2, "atLeast": False}, react["reference"])
        self.assertEqual({"count": 1, "atLeast": False}, react["file"])
        self.assertEqual(react, found["areaCounts"]["areas"])
        self.assertEqual({"@reference/catalogo/react.md", "@reference/catalogo/geral.md"}, {hit["filePath"] for hit in found["hits"]})

    def test_a_contagem_e_o_que_a_busca_de_texto_casa_por_area_e_para_na_janela(self) -> None:
        for area in AREAS_TUPLES:
            pool = retrieval.pool_for(AREAS_TUPLES, (area,))
            assert pool is not None
            matched = index.lexical_scored(self.root, PROJECT, "estorno do boleto", 1000, pool.include, pool.exclude)
            expected = min(len(matched), retrieval.COUNT_WINDOW)
            counted = retrieval.area_counts(self.root, PROJECT, "estorno do boleto", AREAS_TUPLES, expand_query=False)[area]
            self.assertEqual(expected, counted["count"], area)
            self.assertEqual(len(matched) >= retrieval.COUNT_WINDOW, counted["atLeast"], area)

    def test_o_vizinho_pelo_mapa_nao_entra_numa_area_sem_arquivos(self) -> None:
        _, trace = retrieval.search_traced(self.root, PROJECT, "estorno", 3, pool=retrieval.pool_for(AREAS_TUPLES, ("decision",)))
        self.assertFalse(trace["strategy"]["relations"])
        _, open_trace = retrieval.search_traced(self.root, PROJECT, "estorno", 3, pool=retrieval.pool_for(AREAS_TUPLES, ("file",)))
        self.assertTrue(open_trace["strategy"]["relations"])


AREAS_TUPLES = {name: tuple(prefixes) for name, prefixes in AREAS.items()}


class ScopeContractTests(unittest.TestCase):
    def _parse(self, scope: object):
        return parse_search({**_request("estorno"), "knowledgeRoot": "C:/dados", "scope": scope})

    def test_aceita_as_areas_e_as_escolhidas(self) -> None:
        request = self._parse({"areas": AREAS, "only": ["file", "decision", "decision"]})
        self.assertEqual(("file", "decision"), request.scope.only)
        self.assertEqual(("@run/", "@review/", "@release/"), request.scope.areas["work"])
        self.assertIsNone(parse_search({**_request("estorno"), "knowledgeRoot": "C:/dados"}).scope)

    def test_recusa_o_que_nao_e_do_contrato(self) -> None:
        bad = [
            "decision",
            {},
            {"areas": {}},
            {"areas": {"file": ["@decision/"]}},
            {"areas": {"Decision": ["@decision/"]}},
            {"areas": {"decision": []}},
            {"areas": {"decision": ["decision/"]}},
            {"areas": {"decision": ["@decision/"]}, "only": ["inventada"]},
            {"areas": {"decision": ["@decision/"]}, "only": "decision"},
            {"areas": {"decision": ["@decision/"]}, "caminho": "src"},
        ]
        for scope in bad:
            with self.subTest(scope=scope), self.assertRaises(ContractError):
                self._parse(scope)


if __name__ == "__main__":
    unittest.main()
