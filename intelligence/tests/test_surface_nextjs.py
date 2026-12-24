"""A rota por arquivo do Next.js: sai do caminho do arquivo, só debaixo de uma pasta com ``next.config``, pelos dois caminhos da leitura
(os arquivos juntos e o índice). O que um arquivo sozinho não sabe (se a pasta é de rotas) não vira nó no grafo."""

import sqlite3
import unittest

import _paths  # noqa: F401
from support_analysis import source
from support_files import TemporaryDirectory

from knowledge import extract, store, surface, surface_rows
from knowledge import index as rag
from knowledge.analysis import entry_points
from knowledge.extract import entry_points as layer

PROJECT = "p-0123456789ab"
PAGE = "export default function Page() {\n  return null;\n}\n"
CONFIG = "export default {};\n"
HANDLER = (
    "// export function PATCH() ficou para depois.\n"
    "export async function GET() {\n  return Response.json([]);\n}\n"
    "\n"
    "const texto = 'export function PUT() {}';\n"
    "async function gravar() {\n  return new Response(texto);\n}\n"
    "\n"
    "export { gravar as POST };\n"
    "export const dynamic = 'force-dynamic';\n"
)


def _read(files: dict[str, str]) -> list[tuple[str, str, str | None, str | None, str]]:
    found = surface.extract([{"path": path, "text": text} for path, text in files.items()])
    return sorted((item.framework, item.kind, item.method, item.path, item.file) for item in found.items)


def _paths_of(files: dict[str, str]) -> list[str]:
    return [f"{method or kind} {path}" for _, kind, method, path, _ in _read(files)]


class AppRouter(unittest.TestCase):
    def test_page_layout_e_route_viram_tela_layout_e_endpoint_com_o_caminho_da_pasta(self) -> None:
        found = _read({
            "next.config.js": CONFIG,
            "app/layout.tsx": PAGE,
            "app/page.tsx": PAGE,
            "app/pedidos/page.tsx": PAGE,
            "app/api/pedidos/route.ts": HANDLER,
        })
        self.assertEqual(
            [
                (surface.NEXT_APP, "endpoint", "GET", "/api/pedidos", "app/api/pedidos/route.ts"),
                (surface.NEXT_APP, "endpoint", "POST", "/api/pedidos", "app/api/pedidos/route.ts"),
                (surface.NEXT_APP, "layout", None, "/", "app/layout.tsx"),
                (surface.NEXT_APP, "page", None, "/", "app/page.tsx"),
                (surface.NEXT_APP, "page", None, "/pedidos", "app/pedidos/page.tsx"),
            ],
            found,
        )

    def test_grupo_sai_do_caminho_e_segmento_dinamico_fica_como_foi_escrito(self) -> None:
        self.assertEqual(
            ["layout /", "page /ajuda/[[...topico]]", "page /docs/[...slug]", "page /produtos", "page /produtos/[id]"],
            sorted(_paths_of({
                "next.config.ts": CONFIG,
                "app/(loja)/layout.tsx": PAGE,
                "app/(loja)/produtos/page.tsx": PAGE,
                "app/(loja)/produtos/[id]/page.tsx": PAGE,
                "app/docs/[...slug]/page.tsx": PAGE,
                "app/ajuda/[[...topico]]/page.tsx": PAGE,
            })),
        )

    def test_o_que_esta_em_app_e_nao_e_arquivo_de_rota_nao_entra(self) -> None:
        self.assertEqual(
            ["page /painel"],
            _paths_of({
                "next.config.mjs": CONFIG,
                "app/painel/page.tsx": PAGE,
                "app/painel/Grafico.tsx": PAGE,
                "app/painel/loading.tsx": PAGE,
                "app/painel/error.tsx": PAGE,
                "app/painel/page.module.css.ts": PAGE,
                "app/painel/page.test.tsx": PAGE,
                "app/painel/page.d.ts": PAGE,
                "app/painel/_privado/page.tsx": PAGE,
                "components/app/page.tsx": PAGE,
            }),
        )

    def test_route_sem_verbo_lido_sai_como_endpoint_sem_verbo(self) -> None:
        found = _read({"next.config.js": CONFIG, "app/api/eco/route.ts": "export * from './handlers';\n"})
        self.assertEqual([(surface.NEXT_APP, "endpoint", None, "/api/eco", "app/api/eco/route.ts")], found)

    def test_rota_paralela_e_interceptada_nao_viram_tela_e_ficam_contadas(self) -> None:
        files = {
            "next.config.js": CONFIG,
            "app/fotos/[id]/page.tsx": PAGE,
            "app/@modal/(.)fotos/[id]/page.tsx": PAGE,
            "app/painel/@resumo/page.tsx": PAGE,
            "app/loja/(..)carrinho/page.tsx": PAGE,
        }
        self.assertEqual(["page /fotos/[id]"], _paths_of(files))
        self.assertEqual(
            ["app/@modal/(.)fotos/[id]/page.tsx", "app/loja/(..)carrinho/page.tsx", "app/painel/@resumo/page.tsx"], sorted(surface.nextjs.unread(set(files)))
        )


class PagesRouter(unittest.TestCase):
    def test_cada_arquivo_e_uma_tela_index_e_a_pasta_e_api_e_endpoint_sem_verbo(self) -> None:
        found = _read({
            "next.config.js": CONFIG,
            "pages/_app.tsx": PAGE,
            "pages/_document.tsx": PAGE,
            "pages/index.tsx": PAGE,
            "pages/sobre.jsx": PAGE,
            "pages/blog/index.tsx": PAGE,
            "pages/blog/[slug].tsx": PAGE,
            "pages/api/contato.ts": PAGE,
            "pages/api/pedidos/[id].ts": PAGE,
            "pages/sobre.test.tsx": PAGE,
            "pages/tipos.d.ts": PAGE,
            "pages/estilo.css": "a {}\n",
        })
        self.assertEqual(
            [
                (surface.NEXT_PAGES, "endpoint", None, "/api/contato", "pages/api/contato.ts"),
                (surface.NEXT_PAGES, "endpoint", None, "/api/pedidos/[id]", "pages/api/pedidos/[id].ts"),
                (surface.NEXT_PAGES, "page", None, "/", "pages/index.tsx"),
                (surface.NEXT_PAGES, "page", None, "/blog", "pages/blog/index.tsx"),
                (surface.NEXT_PAGES, "page", None, "/blog/[slug]", "pages/blog/[slug].tsx"),
                (surface.NEXT_PAGES, "page", None, "/sobre", "pages/sobre.jsx"),
            ],
            found,
        )


class Project(unittest.TestCase):
    def test_sem_next_config_nenhuma_pasta_app_ou_pages_e_rota(self) -> None:
        files = {"web/app/pedidos/page.tsx": PAGE, "web/app/api/pedidos/route.ts": HANDLER, "web/src/pages/Pedidos.tsx": PAGE, "web/pages/index.tsx": PAGE}
        self.assertEqual([], _read(files))
        # O que tem nome de rota do App Router fica dito; a pasta pages de qualquer projeto de React, não.
        self.assertEqual(["web/app/api/pedidos/route.ts", "web/app/pedidos/page.tsx"], surface.nextjs.lookalikes(set(files)))

    def test_a_raiz_e_a_pasta_do_next_config_e_cada_projeto_do_repositorio_tem_a_sua(self) -> None:
        self.assertEqual(
            [
                (surface.NEXT_APP, "page", None, "/", "apps/site/app/page.tsx"),
                (surface.NEXT_PAGES, "page", None, "/", "apps/portal/src/pages/index.tsx"),
            ],
            _read({
                "apps/site/next.config.js": CONFIG,
                "apps/site/app/page.tsx": PAGE,
                "apps/portal/next.config.mjs": CONFIG,
                "apps/portal/src/pages/index.tsx": PAGE,
                "apps/painel/app/page.tsx": PAGE,
                "app/page.tsx": PAGE,
            }),
        )

    def test_src_e_ignorada_quando_a_pasta_existe_na_raiz_como_o_next_faz(self) -> None:
        self.assertEqual(
            ["page /novo"],
            _paths_of({"next.config.js": CONFIG, "app/novo/page.tsx": PAGE, "src/app/antigo/page.tsx": PAGE}),
        )
        self.assertEqual(["page /antigo"], _paths_of({"next.config.js": CONFIG, "src/app/antigo/page.tsx": PAGE}))

    def test_react_router_e_next_no_mesmo_repositorio_nao_se_misturam(self) -> None:
        routes = 'import { createBrowserRouter } from "react-router-dom";\nexport const router = createBrowserRouter([{ path: "/pedidos", element: <Pedidos /> }]);\n'
        found = _read({"site/next.config.js": CONFIG, "site/app/page.tsx": PAGE, "web/src/app/routes.tsx": routes, "web/src/pages/Pedidos.tsx": PAGE})
        self.assertEqual(
            [(surface.NEXT_APP, "page", None, "/", "site/app/page.tsx"), (surface.REACT_ROUTER, "page", None, "/pedidos", "web/src/app/routes.tsx")], found
        )


class Indexed(unittest.TestCase):
    SOURCES = (
        ("site/next.config.mjs", CONFIG),
        ("site/app/pedidos/page.tsx", PAGE),
        ("site/app/api/pedidos/route.ts", HANDLER),
        ("site/app/painel/@resumo/page.tsx", PAGE),
        ("outro/app/vendas/page.tsx", PAGE),
    )

    def _sources(self, *without: str) -> list[dict]:
        return [source(path, text) for path, text in self.SOURCES if path not in without]

    def test_a_operacao_lista_a_rota_com_a_classe_inferred_e_o_arquivo_como_evidencia(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, self._sources())
            answer = entry_points.entry_points(root, PROJECT)
        found = {(item["method"] or item["kind"], item["path"]): item for item in answer["entryPoints"]}
        self.assertEqual({("page", "/pedidos"), ("GET", "/api/pedidos"), ("POST", "/api/pedidos")}, set(found))
        page = found["page", "/pedidos"]
        self.assertEqual((surface.NEXT_APP, True, False, "inferred"), (page["framework"], page["resolved"], page["partial"], page["confidence"]))
        self.assertEqual("entry_point:site/app/pedidos/page.tsx#ep:page /pedidos", page["id"])
        self.assertEqual([{"file": "site/app/pedidos/page.tsx", "startLine": 1, "endLine": 1}], page["evidence"])
        self.assertEqual([{"file": "site/app/api/pedidos/route.ts", "startLine": 2, "endLine": 2}], found["GET", "/api/pedidos"]["evidence"])
        self.assertEqual({"nextjs-app": 3}, answer["counts"]["byFramework"])
        self.assertLessEqual({surface.NEXT_APP, surface.NEXT_PAGES}, set(answer["readers"]))
        spots = {(spot["kind"], spot["where"]) for spot in answer["blindSpots"]}
        self.assertIn((entry_points.UNREAD_FILE_ROUTES, "site/app/painel/@resumo/page.tsx"), spots)
        self.assertIn((entry_points.UNCONFIRMED_FILE_ROUTES, "outro/app/vendas/page.tsx"), spots)
        self.assertIn((entry_points.FILE_ROUTES, None), spots)
        self.assertNotIn(entry_points.FRAMEWORK_WITHOUT_READER, {kind for kind, _ in spots})

    def test_a_rota_por_arquivo_nao_vira_no_e_so_o_route_guarda_linha_no_indice(self) -> None:
        relations = extract.extract("site/app/api/pedidos/route.ts", HANDLER)
        self.assertEqual(([], []), (relations.nodes, [edge for edge in relations.edges if edge[0] == layer.EXPOSES]))
        self.assertEqual(["GET", "POST"], [item.method for item in relations.surface.declarations])
        self.assertIsNone(extract.extract("site/app/pedidos/page.tsx", PAGE).surface)
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, self._sources())
            conn = sqlite3.connect(store.index_file(root, PROJECT))
            try:
                nodes = conn.execute("SELECT COUNT(*) FROM nodes WHERE kind = 'entry_point'").fetchone()[0]
                rows = [key for (key,) in conn.execute("SELECT key FROM index_meta WHERE key LIKE 'surface:%'")]
            finally:
                conn.close()
        self.assertEqual(0, nodes)
        self.assertEqual([surface_rows.key("site/app/api/pedidos/route.ts")], rows)

    def test_tirar_ou_por_o_next_config_muda_a_lista_sem_reler_os_arquivos_das_rotas(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, self._sources("site/next.config.mjs"))
            without = entry_points.entry_points(root, PROJECT)
            result = rag.sync(root, PROJECT, self._sources())
            confirmed = entry_points.entry_points(root, PROJECT)
        self.assertEqual([], without["entryPoints"])
        self.assertIn((entry_points.UNCONFIRMED_FILE_ROUTES, "site/app/pedidos/page.tsx"), {(spot["kind"], spot["where"]) for spot in without["blindSpots"]})
        self.assertEqual((1, 4), (result["updated"], result["unchanged"]))
        self.assertEqual(3, confirmed["counts"]["total"])

    def test_paths_escolhe_a_pasta_da_rota(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, self._sources())
            answer = entry_points.entry_points(root, PROJECT, ("site/app/api",))
        self.assertEqual(["GET", "POST"], [item["method"] for item in answer["entryPoints"]])


if __name__ == "__main__":
    unittest.main()
