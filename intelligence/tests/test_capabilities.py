"""A capacidade candidata: de onde o fecho parte, as faixas, os testes que o tocam, o que fica guardado no índice e o contrato da operação."""

import json
import re
import sqlite3
import unittest
from collections.abc import Iterator
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
import support_schema
from support_analysis import dump, source
from support_files import TemporaryDirectory

from contracts.messages import CAPABILITIES_MAX_FILES, CAPABILITIES_MAX_LIMIT, GRAPH_OPS, CapabilitiesOptions, ContractError, parse_search
from evaluations import closures as gauge
from evaluations.relations import corpus_sources
from knowledge import index as rag
from knowledge import lookup as graph_lookup
from knowledge import store
from knowledge.analysis import blind_spots, capabilities, closure, entry_points, external_calls
from knowledge.lookup import lookup

PROJECT = "p-0123456789ab"
CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
SCHEMAS = CONTRACTS / "schemas" / "intelligence"
FIXTURES = CONTRACTS / "fixtures" / "intelligence"

ROUTES = "web/src/app/routes.tsx"
REPORTS = "web/src/pages/ReportsPage.tsx"
PROGRAM = 'var app = builder.Build();\napp.MapGet("/health", () => Results.Ok());\napp.MapGet("/ready", () => Results.Ok());\napp.Run();\n'
# Nome de campo que afirmaria chance, nota ou quanto da migração está feito: nenhuma resposta pode trazer um.
_FORBIDDEN = re.compile(r"probabil|likel|percent|pct|score|ratio|migrat|progress|coverage", re.IGNORECASE)


def _corpus() -> list[dict]:
    return corpus_sources(gauge._CORPUS)


def _by_path(answer: dict) -> dict:
    return {item["entryPoint"]["path"]: item for item in answer["capabilities"]}


def _kinds(answer: dict) -> set[str]:
    return {spot["kind"] for spot in answer["blindSpots"]}


def _detail(root: str, path: str, **options) -> dict:
    wanted = _by_path(capabilities.capabilities(root, PROJECT))[path]["entryPoint"]["id"]
    return capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(entry_point=wanted, **options))


def _stored(root: str) -> list[tuple]:
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        return conn.execute("SELECT kind, revision FROM analysis_results").fetchall()
    finally:
        conn.close()


def _walk(node: object, at: str = "$") -> Iterator[tuple[str, str, object]]:
    """Cada campo de uma resposta, com o caminho até ele: ``(caminho, nome, valor)``."""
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


class Derived(unittest.TestCase):
    def test_o_fecho_parte_do_arquivo_da_tela_e_nao_do_arquivo_das_rotas(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            detail = _detail(root, "/relatorios", max_files=CAPABILITIES_MAX_FILES)["capabilities"][0]
        self.assertEqual({"module": 5}, listed["counts"]["byBasis"])
        for item in listed["capabilities"]:
            self.assertEqual((item["entryPoint"]["module"], capabilities.MODULE), (item["origin"]["file"], item["origin"]["basis"]))
            self.assertEqual(ROUTES, item["entryPoint"]["file"])
        members = [member["file"] for member in detail["detail"]["members"]]
        self.assertEqual(REPORTS, members[0])
        # Um arquivo de rotas declara todas as telas: partir dele daria o mesmo fecho para todas.
        self.assertNotIn(ROUTES, members)
        self.assertNotIn("web/src/pages/HomePage.tsx", members)

    def test_sem_arquivo_da_tela_o_fecho_parte_de_quem_declara_e_isso_e_dito(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source("api/Program.cs", PROGRAM)])
            answer = capabilities.capabilities(root, PROJECT)
        self.assertEqual({"declaring-file": 2}, answer["counts"]["byBasis"])
        self.assertEqual((2, 1), (answer["counts"]["candidates"], answer["counts"]["origins"]))
        for item in answer["capabilities"]:
            self.assertEqual(({"file": "api/Program.cs", "basis": capabilities.DECLARING_FILE}, 1), (item["origin"], item["sharedOrigin"]))
            # Os dois endpoints dividem o arquivo: ele não é exclusivo de nenhum.
            self.assertEqual((1, 0), (item["closure"]["files"], item["closure"]["exclusive"]))
        self.assertLessEqual({capabilities.DECLARING_FILE_ORIGIN, capabilities.SHARED_ORIGIN}, _kinds(answer))

    def test_redirecionamento_nao_vira_capacidade(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            declared = entry_points.entry_points(root, PROJECT)["entryPoints"]
            redirect = next(item for item in declared if item["kind"] == "redirect")
            listed = capabilities.capabilities(root, PROJECT)
            asked = capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(entry_point=redirect["id"]))
        self.assertEqual((6, 5, 1), (listed["counts"]["entryPoints"], listed["counts"]["candidates"], listed["counts"]["skipped"]))
        self.assertNotIn(redirect["path"], _by_path(listed))
        self.assertIn(capabilities.REDIRECTS_SKIPPED, _kinds(listed))
        self.assertEqual([], asked["capabilities"])
        self.assertIn((capabilities.ENTRY_POINT_NOT_FOUND, redirect["id"]), {(spot["kind"], spot["where"]) for spot in asked["blindSpots"]})

    def test_toda_capacidade_e_candidata_e_o_que_o_leitor_de_bordas_nao_le_vem_sempre(self) -> None:
        with TemporaryDirectory() as root:
            empty = capabilities.capabilities(root, PROJECT)
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            detail = _detail(root, "/")
        for answer in (listed, detail):
            for item in answer["capabilities"]:
                self.assertEqual(capabilities.CANDIDATE, item["state"])
                self.assertEqual("capability:" + item["entryPoint"]["id"], item["id"])
        for answer in (empty, listed, detail):
            self.assertLessEqual(
                {capabilities.FILE_CLOSURE, capabilities.BOUNDARIES_BY_FILE, external_calls.BOUNDARY_READERS, external_calls.BOUNDARY_CLIENT_SIGN, external_calls.BOUNDARY_SERVER},
                _kinds(answer),
            )

    def test_as_bordas_sao_as_chamadas_dos_arquivos_do_fecho_com_a_faixa_de_quem_as_escreve(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            reports = _detail(root, "/relatorios")["capabilities"][0]
        found = _by_path(listed)
        self.assertEqual({"total": 3, "exclusive": 1, "shared": 2, "core": 0, "unresolved": 1}, found["/relatorios"]["boundaries"])
        self.assertEqual({"total": 2, "exclusive": 1, "shared": 1, "core": 0, "unresolved": 1}, found["/"]["boundaries"])
        self.assertEqual({"total": 0, "exclusive": 0, "shared": 0, "core": 0, "unresolved": 0}, found["/pedidos/:id"]["boundaries"])
        self.assertEqual(found["/pedidos"]["boundaries"], found["/compras"]["boundaries"])
        self.assertEqual((4, 4), (listed["counts"]["boundaries"], listed["counts"]["boundariesReached"]))
        self.assertEqual(found["/relatorios"]["boundaries"], reports["boundaries"])
        # A tela dos relatórios não lista pedidos: a chamada vem junto porque o fecho por arquivo traz a pasta inteira, e a faixa diz que não é dela.
        self.assertEqual(
            [("POST", "/relatorios/exportar", "exclusive", 1), ("GET", "/pedidos", "shared", 2), ("GET", None, "shared", 3)],
            [(call["method"], call["path"], call["band"], call["distance"]) for call in reports["detail"]["boundaries"]],
        )
        self.assertEqual({"omitted": 0, "limit": capabilities.MAX_BOUNDARIES}, reports["detail"]["boundariesCut"])
        first = reports["detail"]["boundaries"][0]
        self.assertEqual(("http", "inferred", [{"file": "web/src/features/reports/ReportTable.tsx", "startLine": 4, "endLine": 4}]), (first["kind"], first["confidence"], first["evidence"]))
        self.assertEqual(("path", False), (reports["detail"]["boundaries"][2]["expression"], reports["detail"]["boundaries"][2]["resolved"]))

    def test_a_chamada_fora_de_todo_fecho_e_contada_e_dita(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [*_corpus(), source("web/src/jobs/sync.ts", 'import axios from "axios";\nexport const sync = () => axios.post("/sincronizar");\n')])
            answer = capabilities.capabilities(root, PROJECT)
        self.assertEqual((5, 4), (answer["counts"]["boundaries"], answer["counts"]["boundariesReached"]))
        self.assertIn(capabilities.BOUNDARIES_UNREACHED, _kinds(answer))

    def test_o_detalhe_corta_as_bordas_dizendo_quanto(self) -> None:
        with TemporaryDirectory() as root, mock.patch.object(capabilities, "MAX_BOUNDARIES", 2):
            rag.sync(root, PROJECT, _corpus())
            reports = _detail(root, "/relatorios")["capabilities"][0]
        self.assertEqual((2, {"omitted": 1, "limit": 2}), (len(reports["detail"]["boundaries"]), reports["detail"]["boundariesCut"]))
        self.assertEqual(3, reports["boundaries"]["total"])

    def test_as_faixas_contam_em_quantos_pontos_de_entrada_o_arquivo_aparece(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            detail = _detail(root, "/relatorios", max_files=CAPABILITIES_MAX_FILES)["capabilities"][0]["detail"]
        self.assertEqual(
            {"population": 5, "coreAt": 5, "files": 11, "exclusive": 4, "shared": 6, "core": 1, "coreSample": ["web/src/shared/ui/Button.tsx"]}, listed["overlap"]
        )
        found = _by_path(listed)["/relatorios"]["closure"]
        self.assertEqual((8, 2, 5, 1, 3), (found["files"], found["exclusive"], found["shared"], found["core"], found["depth"]))
        owners = {member["file"]: (member["band"], member["owners"]) for member in detail["members"]}
        self.assertEqual(("exclusive", 1), owners[REPORTS])
        self.assertEqual(("shared", 3), owners["web/src/features/orders/index.ts"])
        self.assertEqual(("core", 5), owners["web/src/shared/ui/Button.tsx"])

    def test_duas_rotas_para_a_mesma_tela_tem_o_mesmo_fecho_e_nada_exclusivo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
        orders, purchases = _by_path(listed)["/pedidos"], _by_path(listed)["/compras"]
        self.assertEqual(orders["origin"], purchases["origin"])
        self.assertEqual(orders["closure"], purchases["closure"])
        self.assertEqual((1, 0), (orders["sharedOrigin"], orders["closure"]["exclusive"]))
        self.assertEqual((5, 4), (listed["counts"]["candidates"], listed["counts"]["origins"]))
        self.assertIn(capabilities.SHARED_ORIGIN, _kinds(listed))

    def test_com_um_so_ponto_de_entrada_o_fecho_inteiro_e_dele(self) -> None:
        sources = [
            source("web/src/app/routes.tsx", 'import { createBrowserRouter } from "react-router-dom";\nimport { HomePage } from "../pages/HomePage";\n\n'
                                             'export const router = createBrowserRouter([\n  { path: "/", element: <HomePage /> },\n]);\n'),
            source("web/src/pages/HomePage.tsx", 'import { title } from "../shared/title";\n\nexport function HomePage() {\n  return title;\n}\n'),
            source("web/src/shared/title.ts", 'export const title = "Início";\n'),
        ]
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            answer = capabilities.capabilities(root, PROJECT)
        found = answer["capabilities"][0]["closure"]
        self.assertEqual((2, 2, 0, 0), (found["files"], found["exclusive"], found["shared"], found["core"]))

    def test_os_testes_sao_os_que_dependem_de_um_arquivo_do_fecho(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            detail = _detail(root, "/relatorios")["capabilities"][0]
        self.assertEqual({"total": 3, "exclusive": 1, "shared": 1, "core": 1}, detail["tests"])
        self.assertEqual(
            [
                {"file": "web/src/features/reports/ReportTable.test.tsx", "touches": 1, "band": "exclusive"},
                {"file": "web/src/features/orders/OrderList.test.tsx", "touches": 1, "band": "shared"},
                {"file": "web/src/shared/ui/Button.test.tsx", "touches": 1, "band": "core"},
            ],
            detail["detail"]["tests"],
        )
        self.assertEqual({"omitted": 0, "limit": capabilities.MAX_TESTS}, detail["detail"]["testsCut"])
        # O teste da tabela de relatórios não toca nada da tela inicial.
        self.assertEqual({"total": 1, "exclusive": 0, "shared": 0, "core": 1}, _by_path(listed)["/"]["tests"])

    def test_o_detalhe_lista_o_fecho_em_ordem_de_salto_com_o_caminho_e_corta_dizendo_quanto(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            whole = _detail(root, "/relatorios", max_files=CAPABILITIES_MAX_FILES)["capabilities"][0]
            short = _detail(root, "/relatorios", max_files=2)["capabilities"][0]
        self.assertTrue(all(item["detail"] is None for item in listed["capabilities"]))
        members = whole["detail"]["members"]
        self.assertEqual({"file": REPORTS, "distance": 0, "strength": "strong", "band": "exclusive", "owners": 1, "via": None, "evidence": []}, members[0])
        self.assertEqual(sorted(member["distance"] for member in members), [member["distance"] for member in members])
        by_file = {member["file"]: member for member in members}
        for member in members[1:]:
            self.assertEqual(by_file[member["via"]]["distance"] + 1, member["distance"], member["file"])
            self.assertEqual([member["via"]], [span["file"] for span in member["evidence"]], member["file"])
        self.assertEqual(({"omitted": 0, "limit": CAPABILITIES_MAX_FILES}, 8), (whole["detail"]["membersCut"], len(members)))
        self.assertEqual(({"omitted": 6, "limit": 2}, 2), (short["detail"]["membersCut"], len(short["detail"]["members"])))
        # O corte é só da lista: as contagens do fecho continuam inteiras.
        self.assertEqual(whole["closure"], short["closure"])

    def test_ponto_de_entrada_que_o_indice_nao_tem_e_dito_e_nao_inventa_capacidade(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            answer = capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(entry_point="entry_point:web/src/app/routes.tsx#ep:page /nao-existe"))
        self.assertEqual(([], 0), (answer["capabilities"], answer["counts"]["selected"]))
        self.assertIn(capabilities.ENTRY_POINT_NOT_FOUND, _kinds(answer))
        self.assertEqual(5, answer["counts"]["candidates"])

    def test_paths_escolhe_por_quem_declara_ou_pela_origem_e_limit_corta_dizendo_quanto(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            declaring = capabilities.capabilities(root, PROJECT, ("web/src/app",))
            origin = capabilities.capabilities(root, PROJECT, ("web/src/pages/OrdersPage.tsx",))
            nothing = capabilities.capabilities(root, PROJECT, ("web/src/shared",))
            cut = capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(limit=2))
        self.assertEqual((5, 5), (len(declaring["capabilities"]), declaring["counts"]["selected"]))
        self.assertEqual(["/compras", "/pedidos"], sorted(_by_path(origin)))
        self.assertEqual(([], 0, 5), (nothing["capabilities"], nothing["counts"]["selected"], nothing["counts"]["candidates"]))
        self.assertEqual((2, {"omitted": 3, "limit": 2}), (len(cut["capabilities"]), cut["cut"]))
        # As faixas são do projeto inteiro, qualquer que seja o recorte da lista.
        self.assertEqual(declaring["overlap"], origin["overlap"])
        self.assertEqual(declaring["overlap"], cut["overlap"])

    def test_sem_indice_diz_que_nada_foi_lido_e_nao_cria_o_indice(self) -> None:
        with TemporaryDirectory() as root:
            answer = capabilities.capabilities(root, PROJECT)
            self.assertFalse(store.index_file(root, PROJECT).exists())
        self.assertEqual(([], None), (answer["capabilities"], answer["graphRevision"]))
        self.assertEqual(blind_spots.NOT_INDEXED, answer["blindSpots"][0]["kind"])

    def test_o_teto_do_fecho_e_dito_na_capacidade_e_nos_pontos_cegos(self) -> None:
        with TemporaryDirectory() as root, mock.patch.object(closure, "MAX_FILES", 3):
            rag.sync(root, PROJECT, _corpus())
            answer = capabilities.capabilities(root, PROJECT)
        found = _by_path(answer)["/relatorios"]["closure"]
        self.assertEqual((3, 3), (found["files"], found["cut"]["limit"]))
        self.assertGreater(found["cut"]["omitted"], 0)
        self.assertGreaterEqual(answer["counts"]["closuresCut"], 1)
        self.assertIn((capabilities.CLOSURE_CUT, REPORTS), {(spot["kind"], spot["where"]) for spot in answer["blindSpots"]})

    def test_o_teto_de_saltos_e_dito_para_a_origem_em_que_a_travessia_parou(self) -> None:
        with TemporaryDirectory() as root, mock.patch.object(closure, "MAX_DEPTH", 1):
            rag.sync(root, PROJECT, _corpus())
            answer = capabilities.capabilities(root, PROJECT)
        self.assertEqual(1, _by_path(answer)["/relatorios"]["closure"]["depth"])
        self.assertIn((capabilities.DEPTH_LIMIT, REPORTS), {(spot["kind"], spot["where"]) for spot in answer["blindSpots"]})

    def test_ponto_de_entrada_alem_do_teto_do_levantamento_fica_sem_capacidade_e_isso_e_dito(self) -> None:
        with TemporaryDirectory() as root, mock.patch.object(capabilities, "MAX_POPULATION", 2):
            rag.sync(root, PROJECT, _corpus())
            answer = capabilities.capabilities(root, PROJECT)
        self.assertEqual((6, 2, 3, 1), tuple(answer["counts"][name] for name in ("entryPoints", "candidates", "beyondCeiling", "skipped")))
        self.assertEqual((2, 2), (len(answer["capabilities"]), answer["overlap"]["population"]))
        self.assertIn(capabilities.POPULATION_CUT, _kinds(answer))


class Stored(unittest.TestCase):
    def test_o_levantamento_fica_guardado_para_a_revisao_e_a_segunda_pergunta_nao_refaz(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            first = capabilities.capabilities(root, PROJECT)
            stored = _stored(root)
            with mock.patch.object(capabilities, "_survey", side_effect=AssertionError("refez o levantamento")):
                again = capabilities.capabilities(root, PROJECT)
                detail = _detail(root, "/relatorios")
        self.assertEqual([(capabilities.KIND, first["graphRevision"])], stored)
        self.assertEqual(first, again)
        self.assertEqual(1, len(detail["capabilities"]))

    def test_mudar_o_grafo_apaga_o_guardado_e_a_resposta_acompanha(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            before = capabilities.capabilities(root, PROJECT)
            changed = [
                source(item["path"], item["text"].replace('import { ReportTable } from "../features/reports/ReportTable";\n', "")) if item["path"] == REPORTS else item
                for item in _corpus()
            ]
            rag.sync(root, PROJECT, changed)
            emptied = _stored(root)
            after = capabilities.capabilities(root, PROJECT)
        self.assertEqual([], emptied)
        self.assertGreater(after["graphRevision"], before["graphRevision"])
        self.assertEqual((8, 7), (_by_path(before)["/relatorios"]["closure"]["files"], _by_path(after)["/relatorios"]["closure"]["files"]))

    def test_a_consulta_so_grava_o_resultado_guardado(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            before = dump(store.index_file(root, PROJECT))
            capabilities.capabilities(root, PROJECT)
            _detail(root, "/relatorios")
            self.assertEqual(before, dump(store.index_file(root, PROJECT)))

    def test_stale_marca_a_declaracao_e_no_detalhe_a_relacao_que_mudaram_no_disco(self) -> None:
        with TemporaryDirectory() as root, TemporaryDirectory() as disk:
            for item in _corpus():
                target = Path(disk) / item["path"]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text(item["text"], encoding="utf-8", newline="")
            rag.sync(root, PROJECT, _corpus())
            same = capabilities.capabilities(root, PROJECT, root=disk)
            unchecked = capabilities.capabilities(root, PROJECT)
            wanted = _by_path(same)["/relatorios"]["entryPoint"]["id"]
            page = Path(disk) / REPORTS
            page.write_text(page.read_text(encoding="utf-8").replace("ReportTable", "OtherTable"), encoding="utf-8", newline="")
            listed = capabilities.capabilities(root, PROJECT, root=disk)
            detail = capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(entry_point=wanted), root=disk)
            routes = Path(disk) / ROUTES
            routes.write_text(routes.read_text(encoding="utf-8").replace("paths.reports", "paths.other"), encoding="utf-8", newline="")
            moved = capabilities.capabilities(root, PROJECT, root=disk)
        self.assertEqual({"checked": True, "files": []}, same["stale"])
        self.assertEqual({"checked": False, "files": []}, unchecked["stale"])
        self.assertIn(blind_spots.STALE_UNCHECKED, _kinds(unchecked))
        # A lista só confere as declarações; a relação da tela com o que ela importa é conferida no detalhe.
        self.assertEqual([], listed["stale"]["files"])
        self.assertEqual({"checked": True, "files": [REPORTS]}, detail["stale"])
        self.assertIn((blind_spots.STALE_MAP, REPORTS), {(spot["kind"], spot["where"]) for spot in detail["blindSpots"]})
        self.assertEqual([ROUTES], moved["stale"]["files"])

    def test_stale_marca_no_detalhe_a_borda_cujo_trecho_mudou_no_disco(self) -> None:
        table = "web/src/features/reports/ReportTable.tsx"
        with TemporaryDirectory() as root, TemporaryDirectory() as disk:
            for item in _corpus():
                target = Path(disk) / item["path"]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text(item["text"], encoding="utf-8", newline="")
            rag.sync(root, PROJECT, _corpus())
            wanted = _by_path(capabilities.capabilities(root, PROJECT))["/relatorios"]["entryPoint"]["id"]
            file = Path(disk) / table
            file.write_text(file.read_text(encoding="utf-8").replace("/relatorios/exportar", "/relatorios/enviar"), encoding="utf-8", newline="")
            listed = capabilities.capabilities(root, PROJECT, root=disk)
            detail = capabilities.capabilities(root, PROJECT, (), CapabilitiesOptions(entry_point=wanted), root=disk)
        self.assertEqual([], listed["stale"]["files"])
        self.assertEqual({"checked": True, "files": [table]}, detail["stale"])


class NoProbability(unittest.TestCase):
    """Nenhuma resposta afirma chance nem quanto da migração está feito: só contagens inteiras e classes de vocabulário fechado."""

    def test_nenhuma_resposta_traz_campo_de_probabilidade_nem_percentual(self) -> None:
        with TemporaryDirectory() as root:
            empty = capabilities.capabilities(root, PROJECT)
            rag.sync(root, PROJECT, _corpus())
            listed = capabilities.capabilities(root, PROJECT)
            detail = _detail(root, "/relatorios", max_files=CAPABILITIES_MAX_FILES)
        for name, answer in (("sem índice", empty), ("lista", listed), ("detalhe", detail)):
            self.assertEqual([], _claims(answer), name)

    def test_as_fixtures_validas_tambem_nao_trazem(self) -> None:
        found = sorted((FIXTURES / "valid").glob("ai.knowledge.capabilities.v1--*.json"))
        self.assertGreaterEqual(len(found), 3)
        for path in found:
            self.assertEqual([], _claims(json.loads(path.read_text(encoding="utf-8"))), path.name)

    def test_o_schema_nao_tem_onde_por_um(self) -> None:
        fields = list(_walk(_schema("ai.knowledge.capabilities.v1")))
        declared = [name for path, name, _ in fields if path.rsplit(".", 2)[-2] == "properties"]
        self.assertGreater(len(declared), 40)
        self.assertEqual([], [name for name in declared if _FORBIDDEN.search(name)])
        # Todo número do contrato é contagem: não existe campo de tipo ``number``, que aceitaria fração.
        self.assertEqual([], [path for path, name, value in fields if name == "type" and (value == "number" or (isinstance(value, list) and "number" in value))])

    def test_o_teste_pega_o_campo_e_o_numero_fracionado(self) -> None:
        self.assertEqual(["$.capabilities[0].migrationPercent"], _claims({"capabilities": [{"migrationPercent": 40}]}))
        self.assertEqual(["$.closure.share"], _claims({"closure": {"share": 0.4}}))
        self.assertEqual(["$.probability"], _claims({"probability": 1}))


class Contract(unittest.TestCase):
    def _request(self, root: str, graph: dict) -> dict:
        return {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "capacidades", "knowledgeRoot": root, "limit": 1, "graph": graph}

    def test_a_operacao_responde_pela_busca_com_o_schema_dela(self) -> None:
        schema = _schema("ai.knowledge.capabilities.v1")
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _corpus())
            reply = lookup(parse_search(self._request(root, {"op": "capabilities", "paths": ["web"], "capabilities": {"limit": 2}})))
            wanted = reply["graph"]["capabilities"]["capabilities"][0]["entryPoint"]["id"]
            one = lookup(parse_search(self._request(root, {"op": "capabilities", "capabilities": {"entryPoint": wanted, "maxFiles": 3}})))
            empty = lookup(parse_search(self._request(root + "-vazio", {"op": "capabilities"})))
        answer = reply["graph"]["capabilities"]
        for found in (answer, one["graph"]["capabilities"], empty["graph"]["capabilities"]):
            self.assertEqual([], support_schema.errors(schema, found))
        self.assertEqual((capabilities.SCHEMA, 2, 3), (answer["schema"], len(answer["capabilities"]), answer["cut"]["omitted"]))
        self.assertEqual(3, one["graph"]["capabilities"]["capabilities"][0]["detail"]["membersCut"]["limit"])

    def test_as_fixtures_validas_sao_o_que_a_operacao_escreve_para_o_corpus(self) -> None:
        schema = _schema("ai.knowledge.capabilities.v1")
        # Diferença aqui quer dizer que a operação mudou: regrave com ``python intelligence/evaluations/closures.py --fixture`` (e ``--fixture-detail``).
        listed = _fixture("valid", "ai.knowledge.capabilities.v1--lista.json")
        detail = _fixture("valid", "ai.knowledge.capabilities.v1--detalhe.json")
        empty = _fixture("valid", "ai.knowledge.capabilities.v1--sem-indice.json")
        self.assertEqual(listed, gauge.answer_for(_corpus()))
        self.assertEqual(detail, gauge.detail_for(_corpus(), "/relatorios"))
        with TemporaryDirectory() as root:
            self.assertEqual(empty, capabilities.capabilities(root, PROJECT))
        for fixture in (listed, detail, empty):
            self.assertEqual([], support_schema.errors(schema, fixture))

    def test_fixtures_invalidas_saem_do_schema(self) -> None:
        schema = _schema("ai.knowledge.capabilities.v1")
        found = sorted((FIXTURES / "invalid").glob("ai.knowledge.capabilities.v1--*.json"))
        self.assertGreaterEqual(len(found), 5)
        for path in found:
            self.assertNotEqual([], support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8"))), path.name)

    def test_recusa_o_pedido_fora_do_contrato(self) -> None:
        for graph in (
            {"op": "summary", "capabilities": {"limit": 10}},
            {"op": "capabilities", "capabilities": {"limit": CAPABILITIES_MAX_LIMIT + 1}},
            {"op": "capabilities", "capabilities": {"limit": 0}},
            {"op": "capabilities", "capabilities": {"maxFiles": CAPABILITIES_MAX_FILES + 1}},
            {"op": "capabilities", "capabilities": {"entryPoint": "web/src/pages/OrdersPage.tsx"}},
            {"op": "capabilities", "capabilities": {"depth": 2}},
            {"op": "capabilities", "paths": ["../fora"]},
        ):
            with self.subTest(graph=graph), self.assertRaises(ContractError):
                parse_search(self._request("C:/dados", graph))
        accepted = parse_search(self._request("C:/dados", {"op": "capabilities", "root": "C:/projeto"}))
        self.assertEqual(("capabilities", "C:/projeto", ()), (accepted.graph_op, accepted.graph_root, accepted.graph_paths))
        self.assertEqual(CapabilitiesOptions(), accepted.graph_capabilities)

    def test_toda_fixture_de_pedido_da_operacao_passa_ou_cai_no_parser_como_no_schema(self) -> None:
        schema = _schema("ai.knowledge.search.v1")
        valid = sorted((FIXTURES / "valid").glob("ai.knowledge.search.v1--grafo-capacidade*.json"))
        invalid = sorted((FIXTURES / "invalid").glob("ai.knowledge.search.v1--capacidades-*.json"))
        self.assertGreaterEqual(min(len(valid), len(invalid)), 2)
        for path in valid:
            request = json.loads(path.read_text(encoding="utf-8"))
            self.assertEqual([], support_schema.errors(schema, request), path.name)
            self.assertEqual("capabilities", parse_search(request).graph_op, path.name)
        for path in invalid:
            request = json.loads(path.read_text(encoding="utf-8"))
            self.assertNotEqual([], support_schema.errors(schema, request), path.name)
            with self.assertRaises(ContractError, msg=path.name):
                parse_search(request)

    def test_a_operacao_esta_no_vocabulario_no_schema_e_na_tabela_e_os_tetos_sao_um_so(self) -> None:
        operations = _schema("ai.knowledge.search.v1")["properties"]["graph"]["properties"]["op"]["enum"]
        self.assertIn("capabilities", GRAPH_OPS)
        self.assertIn("capabilities", operations)
        self.assertIn("capabilities", graph_lookup._GRAPH_OPERATIONS)
        # O teto que o pedido aceita para a lista de arquivos é o do próprio fecho: pedir o teto traz o fecho inteiro.
        self.assertEqual(closure.MAX_FILES, CAPABILITIES_MAX_FILES)
        self.assertEqual(closure.MAX_FILES, _schema("ai.knowledge.search.v1")["properties"]["graph"]["properties"]["capabilities"]["properties"]["maxFiles"]["maximum"])


if __name__ == "__main__":
    unittest.main()
