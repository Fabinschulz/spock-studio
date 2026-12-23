"""Os pontos de entrada que alcançam um arquivo: o fecho lido ao contrário, o resumo do núcleo comum, o corte, o que fica dito e o contrato da operação."""

import json
import re
import unittest
from collections.abc import Iterator
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
import support_schema
from support_analysis import dump
from support_files import TemporaryDirectory

from contracts.messages import (
    CAPABILITIES_MAX_FILES,
    ENTRY_REACH_DEFAULT_LIMIT,
    ENTRY_REACH_MAX_LIMIT,
    GRAPH_OPS,
    GRAPH_WHOLE_PROJECT_OPS,
    CapabilitiesOptions,
    ContractError,
    EntryReachOptions,
    parse_search,
)
from evaluations import closures
from evaluations import entry_reach as gauge
from evaluations.relations import corpus_sources
from knowledge import index as rag
from knowledge import lookup as graph_lookup
from knowledge import store
from knowledge.analysis import blind_spots, capabilities, closure, entry_reach, reach
from knowledge.lookup import lookup

PROJECT = "p-0123456789ab"
CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"

ROUTES = "web/src/app/routes.tsx"
REPORTS = "web/src/pages/ReportsPage.tsx"
ORDERS = "web/src/pages/OrdersPage.tsx"
ORDERS_INDEX = "web/src/features/orders/index.ts"
BUTTON = "web/src/shared/ui/Button.tsx"
BUTTON_TEST = "web/src/shared/ui/Button.test.tsx"
MISSING = "web/src/nao-existe.ts"
# Nome de campo que afirmaria chance, nota ou quanto da migração está feito: nenhuma resposta pode trazer um.
_FORBIDDEN = re.compile(r"probabil|likel|percent|pct|score|ratio|migrat|progress|coverage", re.IGNORECASE)


def _corpus() -> list[dict]:
    return corpus_sources(closures._CORPUS)


def _files(answer: dict) -> dict:
    return {found["file"]: found for found in answer["files"]}


def _kinds(answer: dict) -> set[str]:
    return {spot["kind"] for spot in answer["blindSpots"]}


def _paths_of(answer: dict, file: str) -> list[str]:
    """Os caminhos das rotas que alcançam ``file``, na ordem da resposta."""
    cited = {item["id"]: item["entryPoint"]["path"] for item in answer["capabilities"]}
    return [cited[found["capability"]] for found in _files(answer)[file]["entryPoints"]]


def _walk(node: object, at: str = "$") -> Iterator[tuple[str, str, object]]:
    if isinstance(node, dict):
        for name, value in node.items():
            yield f"{at}.{name}", name, value
            yield from _walk(value, f"{at}.{name}")
    elif isinstance(node, list):
        for position, value in enumerate(node):
            yield from _walk(value, f"{at}[{position}]")


def _claims(answer: dict) -> list[str]:
    """O que numa resposta afirmaria probabilidade ou percentual: nome de campo proibido ou número que não é contagem inteira."""
    return [path for path, name, value in _walk(answer) if _FORBIDDEN.search(name) or isinstance(value, float)]


def _schema(name: str) -> dict:
    return json.loads((SCHEMAS / f"{name}.schema.json").read_text(encoding="utf-8"))


def _fixture(kind: str, name: str) -> dict:
    return json.loads((FIXTURES / kind / name).read_text(encoding="utf-8"))


class Inverse(unittest.TestCase):
    def test_o_arquivo_da_tela_e_alcancado_so_pelo_ponto_de_entrada_dela_a_distancia_zero(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
        found = _files(answer)[REPORTS]
        self.assertEqual((1, "exclusive", False, {"omitted": 0, "limit": ENTRY_REACH_DEFAULT_LIMIT}), (found["reachedBy"], found["band"], found["summarized"], found["cut"]))
        self.assertEqual([{"distance": 0, "strength": "strong"}], [{name: item[name] for name in ("distance", "strength")} for item in found["entryPoints"]])
        self.assertEqual(["/relatorios"], _paths_of(answer, REPORTS))
        self.assertEqual((5, 5), (answer["population"], answer["coreAt"]))

    def test_cada_ponto_de_entrada_listado_e_exatamente_um_fecho_que_contem_o_arquivo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)["capabilities"]
            members = {}
            for item in listed:
                detail = capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(entry_point=item["entryPoint"]["id"], max_files=CAPABILITIES_MAX_FILES))
                members[item["id"]] = {member["file"]: member for member in detail["capabilities"][0]["detail"]["members"]}
            every = sorted({file for found in members.values() for file in found})
            answer = entry_reach.entry_reach(root, PROJECT, every, ENTRY_REACH_MAX_LIMIT)
        for file, found in _files(answer).items():
            expected = {capability: (held[file]["distance"], held[file]["strength"]) for capability, held in members.items() if file in held}
            self.assertEqual(expected, {item["capability"]: (item["distance"], item["strength"]) for item in found["entryPoints"]}, file)
            self.assertEqual(len(expected), found["reachedBy"], file)
            # A faixa é a mesma que o detalhe da capacidade dá ao arquivo.
            self.assertEqual({held[file]["band"] for held in members.values() if file in held}, {found["band"]}, file)

    def test_o_mais_perto_vem_primeiro_e_o_teto_corta_os_mais_distantes_dizendo_quantos(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            whole = entry_reach.entry_reach(root, PROJECT, (ORDERS_INDEX,))
            short = entry_reach.entry_reach(root, PROJECT, (ORDERS_INDEX,), 2)
        found = _files(whole)[ORDERS_INDEX]
        self.assertEqual((3, "shared", {"omitted": 0, "limit": ENTRY_REACH_DEFAULT_LIMIT}), (found["reachedBy"], found["band"], found["cut"]))
        self.assertEqual(sorted(item["distance"] for item in found["entryPoints"]), [item["distance"] for item in found["entryPoints"]])
        cut = _files(short)[ORDERS_INDEX]
        self.assertEqual((3, False, {"omitted": 1, "limit": 2}), (cut["reachedBy"], cut["summarized"], cut["cut"]))
        self.assertEqual(found["entryPoints"][:2], cut["entryPoints"])
        self.assertEqual(({"omitted": 1, "limit": 2}, 1, 0), (short["cut"], short["counts"]["listsCut"], short["counts"]["summarized"]))
        # Só as capacidades citadas vêm inteiras.
        self.assertEqual(sorted(item["capability"] for item in cut["entryPoints"]), sorted(item["id"] for item in short["capabilities"]))

    def test_duas_rotas_para_a_mesma_tela_alcancam_os_mesmos_arquivos_com_o_mesmo_salto(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (ORDERS,))
        found = _files(answer)[ORDERS]
        self.assertEqual((2, "shared"), (found["reachedBy"], found["band"]))
        self.assertEqual(["/compras", "/pedidos"], sorted(_paths_of(answer, ORDERS)))
        self.assertEqual([0, 0], [item["distance"] for item in found["entryPoints"]])

    def test_o_arquivo_que_declara_as_rotas_nao_esta_no_fecho_delas_e_diz_quantas_declara(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (ROUTES, REPORTS))
        self.assertEqual((5, 0, None, []), tuple(_files(answer)[ROUTES][name] for name in ("declares", "reachedBy", "band", "entryPoints")))
        self.assertEqual(0, _files(answer)[REPORTS]["declares"])

    def test_a_resposta_segue_a_ordem_do_pedido_sem_repetir_arquivo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (REPORTS, BUTTON, REPORTS, ORDERS))
        self.assertEqual([REPORTS, BUTTON, ORDERS], [found["file"] for found in answer["files"]])
        self.assertEqual(3, answer["counts"]["asked"])


class Honest(unittest.TestCase):
    """O fecho por arquivo não separa o núcleo comum: a resposta resume, conta e diz, em vez de despejar a lista."""

    def test_nucleo_comum_acima_do_teto_sai_resumido_com_a_contagem_e_sem_lista(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (BUTTON, REPORTS), 2)
        found = _files(answer)[BUTTON]
        self.assertEqual((5, "core", True, [], {"omitted": 5, "limit": 2}), (found["reachedBy"], found["band"], found["summarized"], found["entryPoints"], found["cut"]))
        self.assertEqual((1, 0, 5), (answer["counts"]["summarized"], answer["counts"]["listsCut"], answer["cut"]["omitted"]))
        # As capacidades de um arquivo resumido não são citadas: só a da tela de relatórios vem.
        self.assertEqual(["/relatorios"], [item["entryPoint"]["path"] for item in answer["capabilities"]])
        spot = next(spot for spot in answer["blindSpots"] if spot["kind"] == entry_reach.COMMON_CORE)
        self.assertIn("5 ou mais dos 5", spot["detail"])
        self.assertIn("não separa", spot["detail"])

    def test_nucleo_comum_que_cabe_no_teto_vem_listado_e_continua_dito_como_nucleo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (BUTTON,))
        found = _files(answer)[BUTTON]
        self.assertEqual((5, "core", False, 5, 0), (found["reachedBy"], found["band"], found["summarized"], len(found["entryPoints"]), found["cut"]["omitted"]))
        self.assertIn(entry_reach.COMMON_CORE, _kinds(answer))

    def test_o_fecho_por_arquivo_e_o_indice_de_pasta_sao_ditos_em_toda_resposta(self) -> None:
        with TemporaryDirectory() as root:
            empty = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
            rag.sync(root, PROJECT, _corpus())
            own = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
            core = entry_reach.entry_reach(root, PROJECT, (BUTTON,), 1)
        for answer in (own, core):
            self.assertLessEqual({capabilities.FILE_CLOSURE, entry_reach.REEXPORT_INFLATION}, _kinds(answer))
        self.assertIn(entry_reach.REEXPORT_INFLATION, _kinds(empty))
        # Sem arquivo do núcleo no pedido, a frase do núcleo não aparece: ela conta arquivos que a resposta tem.
        self.assertNotIn(entry_reach.COMMON_CORE, _kinds(own))
        inflation = next(spot for spot in own["blindSpots"] if spot["kind"] == entry_reach.REEXPORT_INFLATION)
        self.assertIn("índice de pasta", inflation["detail"])

    def test_arquivo_fora_de_todo_fecho_nao_e_dito_como_arquivo_que_ninguem_usa(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (BUTTON_TEST, MISSING, REPORTS))
        self.assertEqual(("read", 0, None), tuple(_files(answer)[BUTTON_TEST][name] for name in ("state", "reachedBy", "band")))
        self.assertEqual(("notIndexed", 0, None), tuple(_files(answer)[MISSING][name] for name in ("state", "reachedBy", "band")))
        self.assertEqual((1, 2), (answer["counts"]["reached"], answer["counts"]["unreached"]))
        unreached = next(spot for spot in answer["blindSpots"] if spot["kind"] == entry_reach.UNREACHED)
        self.assertIn("não prova", unreached["detail"])
        self.assertIn((blind_spots.NOT_INDEXED, MISSING), {(spot["kind"], spot["where"]) for spot in answer["blindSpots"]})

    def test_os_pontos_cegos_do_levantamento_vem_junto(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
            survey = capabilities.capabilities(root, PROJECT)
        fixed = {spot["kind"] for spot in survey["blindSpots"]} - {blind_spots.STALE_UNCHECKED}
        self.assertLessEqual(fixed, _kinds(answer))

    def test_sem_indice_diz_que_nada_foi_lido_e_nao_cria_o_indice(self) -> None:
        with TemporaryDirectory() as root:
            answer = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
            self.assertFalse(store.index_file(root, PROJECT).exists())
        self.assertEqual((None, 0, []), (answer["graphRevision"], answer["population"], answer["capabilities"]))
        self.assertEqual(blind_spots.NOT_INDEXED, answer["blindSpots"][0]["kind"])
        self.assertEqual(("notIndexed", 0), (answer["files"][0]["state"], answer["files"][0]["reachedBy"]))

    def test_o_fecho_cortado_pelo_teto_continua_dito(self) -> None:
        with TemporaryDirectory() as root, mock.patch.object(closure, "MAX_FILES", 3):
            rag.sync(root, PROJECT, _corpus())
            answer = entry_reach.entry_reach(root, PROJECT, (BUTTON,))
        self.assertIn(capabilities.CLOSURE_CUT, _kinds(answer))


class Stored(unittest.TestCase):
    def test_nao_ha_travessia_nova_a_resposta_sai_do_levantamento_guardado(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            capabilities.capabilities(root, PROJECT)
            with mock.patch.object(capabilities, "_survey", side_effect=AssertionError("refez o levantamento")), mock.patch.object(closure, "of", side_effect=AssertionError("atravessou de novo")):
                answer = entry_reach.entry_reach(root, PROJECT, (BUTTON, REPORTS, ORDERS_INDEX))
        self.assertEqual(3, answer["counts"]["reached"])

    def test_sem_o_levantamento_guardado_a_pergunta_o_faz_e_guarda_para_as_capacidades(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            first = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
            with mock.patch.object(capabilities, "_survey", side_effect=AssertionError("refez o levantamento")):
                listed = capabilities.capabilities(root, PROJECT)
        self.assertEqual(first["graphRevision"], listed["graphRevision"])

    def test_a_consulta_so_grava_o_resultado_guardado(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            before = dump(store.index_file(root, PROJECT))
            entry_reach.entry_reach(root, PROJECT, (BUTTON, REPORTS))
            self.assertEqual(before, dump(store.index_file(root, PROJECT)))

    def test_stale_marca_a_declaracao_do_ponto_de_entrada_listado_que_mudou_no_disco(self) -> None:
        with TemporaryDirectory() as root, TemporaryDirectory() as disk:
            for item in _corpus():
                target = Path(disk) / item["path"]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text(item["text"], encoding="utf-8", newline="")
            rag.sync(root, PROJECT, _corpus())
            same = entry_reach.entry_reach(root, PROJECT, (REPORTS,), root=disk)
            unchecked = entry_reach.entry_reach(root, PROJECT, (REPORTS,))
            routes = Path(disk) / ROUTES
            routes.write_text(routes.read_text(encoding="utf-8").replace("paths.reports", "paths.other"), encoding="utf-8", newline="")
            moved = entry_reach.entry_reach(root, PROJECT, (REPORTS,), root=disk)
        self.assertEqual({"checked": True, "files": []}, same["stale"])
        self.assertEqual({"checked": False, "files": []}, unchecked["stale"])
        self.assertIn(blind_spots.STALE_UNCHECKED, _kinds(unchecked))
        self.assertEqual({"checked": True, "files": [ROUTES]}, moved["stale"])


class NoProbability(unittest.TestCase):
    """Nenhuma resposta afirma chance nem quanto da migração está feito: só contagens inteiras e classes de vocabulário fechado."""

    def test_nenhuma_resposta_traz_campo_de_probabilidade_nem_percentual(self) -> None:
        with TemporaryDirectory() as root:
            empty = entry_reach.entry_reach(root, PROJECT, gauge.FIXTURE_FILES)
            rag.sync(root, PROJECT, _corpus())
            cut = entry_reach.entry_reach(root, PROJECT, gauge.FIXTURE_FILES, gauge.FIXTURE_LIMIT)
            whole = entry_reach.entry_reach(root, PROJECT, gauge.FIXTURE_FILES, ENTRY_REACH_MAX_LIMIT)
        for name, answer in (("sem índice", empty), ("com corte", cut), ("inteira", whole)):
            self.assertEqual([], _claims(answer), name)

    def test_as_fixtures_validas_tambem_nao_trazem(self) -> None:
        found = sorted((FIXTURES / "valid").glob("ai.knowledge.entryreach.v1--*.json"))
        self.assertGreaterEqual(len(found), 3)
        for path in found:
            self.assertEqual([], _claims(json.loads(path.read_text(encoding="utf-8"))), path.name)

    def test_o_schema_nao_tem_onde_por_um(self) -> None:
        fields = list(_walk(_schema("ai.knowledge.entryreach.v1")))
        declared = [name for path, name, _ in fields if path.rsplit(".", 2)[-2] == "properties"]
        self.assertGreater(len(declared), 40)
        self.assertEqual([], [name for name in declared if _FORBIDDEN.search(name)])
        # Todo número do contrato é contagem: não existe campo de tipo ``number``, que aceitaria fração.
        self.assertEqual([], [path for path, name, value in fields if name == "type" and (value == "number" or (isinstance(value, list) and "number" in value))])

    def test_o_teste_pega_o_campo_e_o_numero_fracionado(self) -> None:
        self.assertEqual(["$.files[0].reachProbability"], _claims({"files": [{"reachProbability": 1}]}))
        self.assertEqual(["$.files[0].share"], _claims({"files": [{"share": 0.95}]}))
        self.assertEqual(["$.migrationPercent"], _claims({"migrationPercent": 40}))


class ReachLimitations(unittest.TestCase):
    def test_o_reach_diz_de_onde_vem_os_pontos_de_entrada_em_vez_de_dizer_que_nao_existem(self) -> None:
        text = " ".join(reach.LIMITATIONS)
        self.assertIn("entryReach", text)
        self.assertNotIn("não são calculados nesta versão", text)
        self.assertIn("Testes por histórico não são calculados", text)
        # A operação que o texto nomeia existe.
        self.assertIn("entryReach", graph_lookup._GRAPH_OPERATIONS)


class Contract(unittest.TestCase):
    def _request(self, root: str, graph: dict) -> dict:
        return {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "alcance", "knowledgeRoot": root, "limit": 1, "graph": graph}

    def test_a_operacao_responde_pela_busca_com_o_schema_dela(self) -> None:
        schema = _schema("ai.knowledge.entryreach.v1")
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            reply = lookup(parse_search(self._request(root, {"op": "entryReach", "paths": list(gauge.FIXTURE_FILES), "entryReach": {"limit": 2}})))
            plain = lookup(parse_search(self._request(root, {"op": "entryReach", "paths": [BUTTON]})))
            empty = lookup(parse_search(self._request(root + "-vazio", {"op": "entryReach", "paths": [BUTTON]})))
        answer = reply["graph"]["entryReach"]
        for found in (answer, plain["graph"]["entryReach"], empty["graph"]["entryReach"]):
            self.assertEqual([], support_schema.errors(schema, found))
        self.assertEqual((entry_reach.SCHEMA, 6, 2), (answer["schema"], len(answer["files"]), answer["cut"]["limit"]))
        self.assertEqual(ENTRY_REACH_DEFAULT_LIMIT, plain["graph"]["entryReach"]["cut"]["limit"])

    def test_as_fixtures_validas_sao_o_que_a_operacao_escreve_para_o_corpus(self) -> None:
        schema = _schema("ai.knowledge.entryreach.v1")
        # Diferença aqui quer dizer que a operação mudou: regrave com ``python intelligence/evaluations/entry_reach.py --fixture`` (e ``--fixture-core``).
        cut = _fixture("valid", "ai.knowledge.entryreach.v1--nucleo-proprio-e-partilhado.json")
        core = _fixture("valid", "ai.knowledge.entryreach.v1--nucleo-dentro-do-teto.json")
        empty = _fixture("valid", "ai.knowledge.entryreach.v1--sem-indice.json")
        self.assertEqual(cut, gauge.answer_for(_corpus(), gauge.FIXTURE_FILES, gauge.FIXTURE_LIMIT))
        self.assertEqual(core, gauge.answer_for(_corpus(), (gauge.CORE_FILE,)))
        with TemporaryDirectory() as root:
            self.assertEqual(empty, entry_reach.entry_reach(root, PROJECT, (gauge.CORE_FILE,)))
        for fixture in (cut, core, empty):
            self.assertEqual([], support_schema.errors(schema, fixture))

    def test_fixtures_invalidas_saem_do_schema(self) -> None:
        schema = _schema("ai.knowledge.entryreach.v1")
        found = sorted((FIXTURES / "invalid").glob("ai.knowledge.entryreach.v1--*.json"))
        self.assertGreaterEqual(len(found), 6)
        for path in found:
            self.assertNotEqual([], support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8"))), path.name)

    def test_recusa_o_pedido_fora_do_contrato(self) -> None:
        for graph in (
            {"op": "entryReach"},
            {"op": "entryReach", "paths": []},
            {"op": "summary", "entryReach": {"limit": 5}},
            {"op": "entryReach", "paths": [BUTTON], "entryReach": {"limit": ENTRY_REACH_MAX_LIMIT + 1}},
            {"op": "entryReach", "paths": [BUTTON], "entryReach": {"limit": 0}},
            {"op": "entryReach", "paths": [BUTTON], "entryReach": {"depth": 2}},
            {"op": "entryReach", "paths": ["../fora"]},
        ):
            with self.subTest(graph=graph), self.assertRaises(ContractError):
                parse_search(self._request("C:/dados", graph))
        accepted = parse_search(self._request("C:/dados", {"op": "entryReach", "paths": [BUTTON], "root": "C:/projeto"}))
        self.assertEqual(("entryReach", "C:/projeto", (BUTTON,)), (accepted.graph_op, accepted.graph_root, accepted.graph_paths))
        self.assertEqual(EntryReachOptions(), accepted.graph_entry_reach)

    def test_toda_fixture_de_pedido_da_operacao_passa_ou_cai_no_parser_como_no_schema(self) -> None:
        schema = _schema("ai.knowledge.search.v1")
        valid = sorted((FIXTURES / "valid").glob("ai.knowledge.search.v1--grafo-alcance-por-ponto-de-entrada*.json"))
        invalid = sorted((FIXTURES / "invalid").glob("ai.knowledge.search.v1--alcance-de-entrada-*.json"))
        self.assertGreaterEqual(min(len(valid), len(invalid)), 2)
        for path in valid:
            request = json.loads(path.read_text(encoding="utf-8"))
            self.assertEqual([], support_schema.errors(schema, request), path.name)
            self.assertEqual("entryReach", parse_search(request).graph_op, path.name)
        for path in invalid:
            request = json.loads(path.read_text(encoding="utf-8"))
            self.assertNotEqual([], support_schema.errors(schema, request), path.name)
            with self.assertRaises(ContractError, msg=path.name):
                parse_search(request)

    def test_a_operacao_esta_no_vocabulario_no_schema_e_na_tabela_e_os_tetos_sao_um_so(self) -> None:
        graph = _schema("ai.knowledge.search.v1")["properties"]["graph"]["properties"]
        self.assertIn("entryReach", GRAPH_OPS)
        self.assertNotIn("entryReach", GRAPH_WHOLE_PROJECT_OPS)
        self.assertIn("entryReach", graph["op"]["enum"])
        self.assertIn("entryReach", graph_lookup._GRAPH_OPERATIONS)
        self.assertEqual(ENTRY_REACH_MAX_LIMIT, graph["entryReach"]["properties"]["limit"]["maximum"])
        reached = _schema("ai.knowledge.entryreach.v1")["$defs"]["reached"]["properties"]
        self.assertEqual((ENTRY_REACH_MAX_LIMIT, ENTRY_REACH_MAX_LIMIT), (reached["entryPoints"]["maxItems"], _schema("ai.knowledge.entryreach.v1")["$defs"]["listCut"]["properties"]["limit"]["maximum"]))


if __name__ == "__main__":
    unittest.main()
