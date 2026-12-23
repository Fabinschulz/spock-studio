"""Os pontos de entrada no índice: a camada lê um arquivo por vez, grava o nó ``entry_point`` e a aresta ``exposes``, e a operação
``entryPoints`` resolve os caminhos na consulta, com o envelope das análises (evidência, corte, pontos cegos e ``stale``)."""

import dataclasses
import json
import sqlite3
import unittest
from contextlib import contextmanager
from pathlib import Path
from unittest import mock

import _paths  # noqa: F401
import support_schema
from support_analysis import dump, source
from support_files import TemporaryDirectory

from contracts.messages import ENTRY_POINTS_MAX_LIMIT, ContractError, parse_search
from evaluations import entry_points as gauge
from evaluations.relations import corpus_sources
from knowledge import extract, store, surface, surface_rows
from knowledge import index as rag
from knowledge.analysis import blind_spots, entry_points
from knowledge.extract import entry_points as layer
from knowledge.lookup import lookup

PROJECT = "p-0123456789ab"
CONTRACTS = Path(__file__).resolve().parents[2] / "contracts"
ORIGIN = f"{layer.EntryPointExtractor.name}@{layer.EntryPointExtractor.version}"

PATHS = 'export const paths = {\n  orders: "/pedidos",\n} as const;\n'
ROUTES = (
    'import { createBrowserRouter } from "react-router-dom";\n'
    'import { OrdersPage } from "../pages/OrdersPage";\n'
    'import { paths } from "../routing/paths";\n'
    "\n"
    "export const router = createBrowserRouter([\n"
    "  { path: paths.orders, element: <OrdersPage /> },\n"
    '  { path: "/sobre", element: <OrdersPage /> },\n'
    "  { path: tenantPath(tenant), element: <OrdersPage /> },\n"
    "]);\n"
)
PAGE = "export function OrdersPage() {\n  return null;\n}\n"
PROGRAM = 'var app = builder.Build();\napp.MapGet("/health", () => Results.Ok());\napp.Run();\n'


def _project() -> list[dict]:
    return [
        source("web/src/routing/paths.ts", PATHS),
        source("web/src/app/routes.tsx", ROUTES),
        source("web/src/pages/OrdersPage.tsx", PAGE),
        source("api/Program.cs", PROGRAM),
    ]


@contextmanager
def _connect(root: str):
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
    finally:
        conn.close()


def _by_path(answer: dict) -> dict:
    return {item["path"] or item["expression"]: item for item in answer["entryPoints"]}


def _kinds(answer: dict) -> set[str]:
    return {spot["kind"] for spot in answer["blindSpots"]}


class Layer(unittest.TestCase):
    def test_um_arquivo_sozinho_declara_o_no_e_a_aresta_de_cada_rota(self) -> None:
        found = extract.extract("web/src/app/routes.tsx", ROUTES)
        keys = [node.key for node in found.nodes]
        self.assertEqual(["ep:page {paths.orders}", "ep:page /sobre", "ep:page {tenantPath(tenant)}"], keys)
        self.assertEqual({layer.ENTRY_POINT}, {node.kind for node in found.nodes})
        self.assertEqual([6, 7, 8], [node.line for node in found.nodes])
        for key in keys:
            self.assertIn((layer.EXPOSES, key), found.edges)
            self.assertEqual([ORIGIN], found.origins[layer.EXPOSES, key])
        self.assertEqual((7, 7), found.lines[layer.EXPOSES, "ep:page /sobre"])

    def test_a_camada_faz_parte_da_revisao_dos_extratores(self) -> None:
        self.assertIn(layer.EntryPointExtractor.name, [item["name"] for item in extract.describe()])
        self.assertEqual(extract.REVISION, extract.fingerprint())

    def test_arquivo_sem_rota_nem_constante_nao_ganha_no(self) -> None:
        found = extract.extract("web/src/pages/OrdersPage.tsx", PAGE)
        self.assertEqual([], found.nodes)
        self.assertIsNone(found.surface)

    def test_a_linha_gravada_devolve_o_que_o_leitor_tirou_do_arquivo(self) -> None:
        for item in corpus_sources(gauge._CORPUS):
            read = surface.read(item["path"], item["text"])
            if read is None or not (read.declarations or read.constants):
                continue
            # O trecho da evidência não é gravado: a posição fica em ``edge_evidence``.
            expected = dataclasses.replace(read, declarations=[dataclasses.replace(found, evidence="") for found in read.declarations])
            self.assertEqual(expected, surface_rows.decode(item["path"], surface_rows.encode(read)), item["path"])

    def test_linha_de_formato_desconhecido_fica_de_fora(self) -> None:
        self.assertIsNone(surface_rows.decode("a.ts", '{"v": 99}'))
        self.assertIsNone(surface_rows.decode("a.ts", "nao e json"))


class Stored(unittest.TestCase):
    def test_grava_o_no_a_aresta_com_destino_e_a_evidencia(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            with _connect(root) as conn:
                nodes = conn.execute("SELECT id, qualified_name, file, start_line, end_line, language FROM nodes WHERE kind = 'entry_point' ORDER BY start_line, file").fetchall()
                edges = conn.execute(
                    "SELECT g.target_key, g.target_id, g.confidence, g.extractor, v.start_line FROM graph_edges g "
                    "LEFT JOIN edge_evidence v ON v.edge_id = g.id WHERE g.kind = 'exposes' AND g.owner_file = 'web/src/app/routes.tsx' ORDER BY v.start_line"
                ).fetchall()
        self.assertIn(("entry_point:api/Program.cs#ep:GET /health", "GET /health", "api/Program.cs", 2, 2, "csharp"), nodes)
        self.assertEqual(4, len(nodes))
        self.assertEqual(
            [
                ("ep:page {paths.orders}", "entry_point:web/src/app/routes.tsx#ep:page {paths.orders}", "extracted", ORIGIN, 6),
                ("ep:page /sobre", "entry_point:web/src/app/routes.tsx#ep:page /sobre", "extracted", ORIGIN, 7),
                ("ep:page {tenantPath(tenant)}", "entry_point:web/src/app/routes.tsx#ep:page {tenantPath(tenant)}", "extracted", ORIGIN, 8),
            ],
            edges,
        )

    def test_a_aresta_exposes_nao_vira_dependencia_de_arquivo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            request = parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": root, "limit": 1,
                                    "graph": {"op": "depends", "paths": ["web/src/app/routes.tsx"]}})
            depends = lookup(request)["graph"]["depends"]["web/src/app/routes.tsx"]
        self.assertEqual({"web/src/pages/OrdersPage.tsx", "web/src/routing/paths.ts"}, {item["path"] for item in depends})

    def test_mover_a_rota_de_linha_nao_e_aresta_nova_e_acrescentar_uma_e(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            moved = [source("web/src/app/routes.tsx", "\n" + ROUTES) if item["path"].endswith("routes.tsx") else item for item in _project()]
            rag.sync(root, PROJECT, moved)
            with _connect(root) as conn:
                after_move = conn.execute("SELECT COUNT(*) FROM edge_events WHERE kind = 'exposes' AND revision > 1").fetchone()[0]
            grown = "\n" + ROUTES.replace("]);", '  { path: "/nova", element: <OrdersPage /> },\n]);')
            rag.sync(root, PROJECT, [source("web/src/app/routes.tsx", grown) if item["path"].endswith("routes.tsx") else item for item in _project()])
            with _connect(root) as conn:
                events = conn.execute("SELECT event, target_key FROM edge_events WHERE kind = 'exposes' AND revision > 1").fetchall()
            self.assertEqual(7, _by_path(entry_points.entry_points(root, PROJECT))["/sobre"]["line"] - 1)
        self.assertEqual(0, after_move)
        self.assertEqual([("added", "ep:page /nova")], events)

    def test_tirar_o_arquivo_apaga_o_no_a_aresta_e_a_linha_dele(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            rag.sync(root, PROJECT, [item for item in _project() if not item["path"].endswith("routes.tsx")])
            with _connect(root) as conn:
                left = (
                    conn.execute("SELECT COUNT(*) FROM nodes WHERE kind = 'entry_point' AND file LIKE 'web/%'").fetchone()[0],
                    conn.execute("SELECT COUNT(*) FROM graph_edges WHERE kind = 'exposes' AND owner_file LIKE 'web/%'").fetchone()[0],
                    conn.execute("SELECT COUNT(*) FROM index_meta WHERE key = ?", (surface_rows.key("web/src/app/routes.tsx"),)).fetchone()[0],
                )
            answer = entry_points.entry_points(root, PROJECT)
        self.assertEqual((0, 0, 0), left)
        self.assertEqual(["/health"], [item["path"] for item in answer["entryPoints"]])


class Operation(unittest.TestCase):
    def test_resolve_a_constante_de_outro_arquivo_e_deixa_a_expressao_dinamica_como_foi_escrita(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            answer = entry_points.entry_points(root, PROJECT)
        found = _by_path(answer)
        self.assertEqual({"/pedidos", "/sobre", "/health", "tenantPath(tenant)"}, set(found))
        orders = found["/pedidos"]
        self.assertEqual(("page", "react-router", None, True, None), (orders["kind"], orders["framework"], orders["method"], orders["resolved"], orders["expression"]))
        self.assertEqual(("OrdersPage", "web/src/pages/OrdersPage.tsx"), (orders["component"], orders["module"]))
        self.assertEqual([{"file": "web/src/app/routes.tsx", "startLine": 6, "endLine": 6}], orders["evidence"])
        self.assertEqual("extracted", orders["confidence"])
        dynamic = found["tenantPath(tenant)"]
        self.assertEqual((None, False), (dynamic["path"], dynamic["resolved"]))
        self.assertEqual(("GET", "aspnet-minimal", "endpoint"), (found["/health"]["method"], found["/health"]["framework"], found["/health"]["kind"]))
        self.assertEqual({"total": 4, "unresolved": 1, "partial": 0, "files": 2, "byKind": {"endpoint": 1, "page": 3},
                          "byFramework": {"aspnet-minimal": 1, "react-router": 3}}, answer["counts"])
        self.assertIn(entry_points.UNRESOLVED_PATHS, _kinds(answer))

    def test_cada_item_e_um_no_do_grafo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            answer = entry_points.entry_points(root, PROJECT)
            with _connect(root) as conn:
                nodes = {identifier for (identifier,) in conn.execute("SELECT id FROM nodes WHERE kind = 'entry_point'")}
        self.assertEqual(nodes, {item["id"] for item in answer["entryPoints"]})

    def test_mudar_so_a_constante_muda_o_caminho_sem_reler_o_arquivo_das_rotas(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            changed = [source(item["path"], PATHS.replace("/pedidos", "/compras")) if item["path"].endswith("paths.ts") else item for item in _project()]
            result = rag.sync(root, PROJECT, changed)
            answer = entry_points.entry_points(root, PROJECT)
        self.assertEqual((1, 3), (result["updated"], result["unchanged"]))
        self.assertIn("/compras", _by_path(answer))
        self.assertNotIn("/pedidos", _by_path(answer))

    def test_sem_indice_diz_que_nada_foi_lido_e_nao_cria_o_indice(self) -> None:
        with TemporaryDirectory() as root:
            answer = entry_points.entry_points(root, PROJECT)
            self.assertFalse(store.index_file(root, PROJECT).exists())
        self.assertEqual([], answer["entryPoints"])
        self.assertIsNone(answer["graphRevision"])
        self.assertEqual(blind_spots.NOT_INDEXED, answer["blindSpots"][0]["kind"])
        self.assertLessEqual({entry_points.READERS_ONLY, entry_points.FILE_ROUTES, entry_points.CONVENTION_ROUTES, entry_points.BACKGROUND_ENTRIES}, _kinds(answer))

    def test_framework_e_linguagem_sem_leitor_viram_ponto_cego_e_nunca_lista_vazia_sem_aviso(self) -> None:
        sources = [
            source("site/next.config.mjs", "export default {};\n"),
            source("site/app/pedidos/page.tsx", "export default function Page() {\n  return null;\n}\n"),
            source("servico/manage.py", "import sys\n"),
            source("servico/views.py", "def pedidos(request):\n    return None\n"),
            source("worker/main.go", "package main\n"),
            source("site/app/tema.scss", "a { color: red; }\n"),
        ]
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, sources)
            answer = entry_points.entry_points(root, PROJECT)
        self.assertEqual([], answer["entryPoints"])
        spots = {(spot["kind"], spot["where"]) for spot in answer["blindSpots"]}
        self.assertIn((entry_points.FRAMEWORK_WITHOUT_READER, "site/next.config.mjs"), spots)
        self.assertIn((entry_points.FRAMEWORK_WITHOUT_READER, "servico/manage.py"), spots)
        self.assertIn((entry_points.LANGUAGE_WITHOUT_READER, "python"), spots)
        self.assertIn((entry_points.LANGUAGE_WITHOUT_READER, "go"), spots)
        self.assertNotIn((entry_points.LANGUAGE_WITHOUT_READER, "scss"), spots)
        self.assertIn((entry_points.READERS_ONLY, None), spots)
        self.assertIn((entry_points.FILE_ROUTES, None), spots)
        python = next(spot for spot in answer["blindSpots"] if spot["where"] == "python")
        self.assertTrue(python["detail"].startswith("2 arquivo(s)"))

    def test_paths_escolhe_quem_declara_e_limit_corta_dizendo_quanto(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            api = entry_points.entry_points(root, PROJECT, ("api",))
            file = entry_points.entry_points(root, PROJECT, ("web/src/app/routes.tsx",))
            cut = entry_points.entry_points(root, PROJECT, (), 1)
        self.assertEqual(["api/Program.cs"], [item["file"] for item in api["entryPoints"]])
        self.assertEqual(3, file["counts"]["total"])
        # A constante continua vindo do projeto inteiro, mesmo com a lista restrita a um arquivo.
        self.assertIn("/pedidos", _by_path(file))
        self.assertEqual((1, {"omitted": 3, "limit": 1}, 4), (len(cut["entryPoints"]), cut["cut"], cut["counts"]["total"]))

    def test_stale_marca_o_arquivo_cuja_declaracao_mudou_no_disco(self) -> None:
        with TemporaryDirectory() as root, TemporaryDirectory() as disk:
            for item in _project():
                target = Path(disk) / item["path"]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text(item["text"], encoding="utf-8", newline="")
            rag.sync(root, PROJECT, _project())
            same = entry_points.entry_points(root, PROJECT, root=disk)
            (Path(disk) / "api/Program.cs").write_text(PROGRAM.replace("/health", "/saude"), encoding="utf-8", newline="")
            changed = entry_points.entry_points(root, PROJECT, root=disk)
            unchecked = entry_points.entry_points(root, PROJECT)
        self.assertEqual({"checked": True, "files": []}, same["stale"])
        self.assertEqual({"checked": True, "files": ["api/Program.cs"]}, changed["stale"])
        self.assertIn((blind_spots.STALE_MAP, "api/Program.cs"), {(spot["kind"], spot["where"]) for spot in changed["blindSpots"]})
        self.assertEqual({"checked": False, "files": []}, unchecked["stale"])
        self.assertIn(blind_spots.STALE_UNCHECKED, _kinds(unchecked))

    def test_o_teto_por_arquivo_e_dito(self) -> None:
        with TemporaryDirectory() as root, mock.patch.object(layer, "MAX_DECLARATIONS", 2):
            result = rag.sync(root, PROJECT, _project())
            answer = entry_points.entry_points(root, PROJECT, ("web",))
        self.assertEqual(1, result["edgesCut"])
        self.assertEqual(2, answer["counts"]["total"])
        self.assertIn((entry_points.DECLARATIONS_CUT, "web/src/app/routes.tsx"), {(spot["kind"], spot["where"]) for spot in answer["blindSpots"]})

    def test_arquivo_ainda_nao_relido_pela_camada_e_dito(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            with _connect(root) as conn:
                conn.execute("UPDATE documents SET extractor_fp = 'antigo' WHERE path = 'web/src/app/routes.tsx'")
                conn.commit()
            answer = entry_points.entry_points(root, PROJECT)
        pending = [spot for spot in answer["blindSpots"] if spot["kind"] == entry_points.PENDING_EXTRACTION]
        self.assertEqual(1, len(pending))
        self.assertTrue(pending[0]["detail"].startswith("1 arquivo(s)"))

    def test_a_consulta_nao_grava_nada_no_indice(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            before = dump(store.index_file(root, PROJECT), ignore=())
            entry_points.entry_points(root, PROJECT)
            self.assertEqual(before, dump(store.index_file(root, PROJECT), ignore=()))


class Contract(unittest.TestCase):
    def _request(self, root: str, graph: dict) -> dict:
        return {"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "pontos de entrada", "knowledgeRoot": root, "limit": 1, "graph": graph}

    def test_a_operacao_responde_pela_busca_com_o_schema_dela(self) -> None:
        schema = json.loads((CONTRACTS / "schemas" / "intelligence" / "ai.knowledge.entrypoints.v1.schema.json").read_text(encoding="utf-8"))
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            reply = lookup(parse_search(self._request(root, {"op": "entryPoints", "paths": ["web"], "entryPoints": {"limit": 2}})))
            empty = lookup(parse_search(self._request(root + "-vazio", {"op": "entryPoints"})))
        answer = reply["graph"]["entryPoints"]
        self.assertEqual([], support_schema.errors(schema, answer))
        self.assertEqual([], support_schema.errors(schema, empty["graph"]["entryPoints"]))
        self.assertEqual((2, 1), (len(answer["entryPoints"]), answer["cut"]["omitted"]))
        self.assertEqual(entry_points.SCHEMA, answer["schema"])

    def test_a_fixture_valida_e_o_que_a_operacao_escreve_para_o_corpus(self) -> None:
        schema = json.loads((CONTRACTS / "schemas" / "intelligence" / "ai.knowledge.entrypoints.v1.schema.json").read_text(encoding="utf-8"))
        fixture = json.loads((CONTRACTS / "fixtures" / "intelligence" / "valid" / "ai.knowledge.entrypoints.v1--react-e-aspnet.json").read_text(encoding="utf-8"))
        # Diferença aqui quer dizer que o leitor mudou: regrave com ``python intelligence/evaluations/entry_points.py --fixture``.
        self.assertEqual(fixture, gauge.answer_for(corpus_sources(gauge._CORPUS)))
        self.assertEqual([], support_schema.errors(schema, fixture))

    def test_fixtures_invalidas_saem_do_schema(self) -> None:
        schema = json.loads((CONTRACTS / "schemas" / "intelligence" / "ai.knowledge.entrypoints.v1.schema.json").read_text(encoding="utf-8"))
        found = sorted((CONTRACTS / "fixtures" / "intelligence" / "invalid").glob("ai.knowledge.entrypoints.v1--*.json"))
        self.assertGreaterEqual(len(found), 1)
        for path in found:
            self.assertNotEqual([], support_schema.errors(schema, json.loads(path.read_text(encoding="utf-8"))), path.name)

    def test_recusa_o_pedido_fora_do_contrato(self) -> None:
        for graph in (
            {"op": "summary", "entryPoints": {"limit": 10}},
            {"op": "entryPoints", "entryPoints": {"limit": ENTRY_POINTS_MAX_LIMIT + 1}},
            {"op": "entryPoints", "entryPoints": {"limit": 0}},
            {"op": "entryPoints", "entryPoints": {"depth": 2}},
            {"op": "entryPoints", "paths": ["../fora"]},
        ):
            with self.subTest(graph=graph), self.assertRaises(ContractError):
                parse_search(self._request("C:/dados", graph))
        accepted = parse_search(self._request("C:/dados", {"op": "entryPoints", "root": "C:/projeto"}))
        self.assertEqual(("entryPoints", "C:/projeto", ()), (accepted.graph_op, accepted.graph_root, accepted.graph_paths))

    def test_toda_fixture_de_pedido_da_operacao_passa_ou_cai_no_parser_como_no_schema(self) -> None:
        fixtures = CONTRACTS / "fixtures" / "intelligence"
        for path in sorted((fixtures / "valid").glob("ai.knowledge.search.v1--grafo-pontos-de-entrada*.json")):
            self.assertEqual("entryPoints", parse_search(json.loads(path.read_text(encoding="utf-8"))).graph_op, path.name)
        for path in sorted((fixtures / "invalid").glob("ai.knowledge.search.v1--pontos-de-entrada-*.json")):
            with self.assertRaises(ContractError, msg=path.name):
                parse_search(json.loads(path.read_text(encoding="utf-8")))


if __name__ == "__main__":
    unittest.main()
