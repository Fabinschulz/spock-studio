"""As telas do Flutter que o código declara com um caminho: rotas nomeadas do Navigator, go_router, GetX e auto_route, lidas pelos dois caminhos (os
arquivos juntos e o índice). O que não tem caminho escrito, ou é de um pacote sem leitor, fica dito nos pontos cegos."""

import sqlite3
import unittest

import _paths  # noqa: F401
from support_analysis import source
from support_files import TemporaryDirectory

from knowledge import extract, store, surface
from knowledge import index as rag
from knowledge.analysis import entry_points
from knowledge.extract import entry_points as layer

PROJECT = "p-0123456789ab"
NAMES = (
    "abstract class Rotas {\n"
    "  static const login = _Caminhos.login;\n"
    "  static const pedido = _Caminhos.pedidos + _Caminhos.detalhe;\n"
    "  static const String ajuda = '/ajuda';\n"
    "}\n"
    "\n"
    "abstract class _Caminhos {\n"
    "  static const login = '/login';\n"
    "  static const pedidos = '/pedidos';\n"
    "  static const detalhe = '/detalhe';\n"
    "}\n"
)
GO_ROUTER = (
    "final roteador = GoRouter(\n"
    "  routes: [\n"
    "    GoRoute(\n"
    "      path: '/loja',\n"
    "      builder: (context, state) => const VitrinePage(),\n"
    "      routes: [\n"
    "        GoRoute(path: 'produtos/:id', builder: (context, state) => ProdutoPage(id: state.pathParameters['id']!)),\n"
    "      ],\n"
    "    ),\n"
    "    GoRoute(path: '/entrar', redirect: (context, state) => Rotas.login),\n"
    "    GoRoute(path: '/filial/$filial', builder: (context, state) => const FilialPage()),\n"
    "  ],\n"
    ");\n"
)
AUTO_ROUTE = (
    "import 'package:auto_route/auto_route.dart';\n"
    "\n"
    "@AutoRouterConfig()\n"
    "class AppRouter extends RootStackRouter {\n"
    "  @override\n"
    "  List<AutoRoute> get routes => [\n"
    "        AutoRoute(path: '/entrada', page: EntradaRoute.page, initial: true),\n"
    "        AutoRoute(\n"
    "          path: \"/conta\",\n"
    "          page: ContaRoute.page,\n"
    "          children: [\n"
    "            RedirectRoute(path: '', redirectTo: 'dados'),\n"
    "            // AutoRoute(path: 'antiga', page: AntigaRoute.page),\n"
    "            AutoRoute(path: 'dados', page: DadosRoute.page),\n"
    "            CustomRoute(\n"
    "              path: 'faturas/:id',\n"
    "              page: FaturaRoute.page,\n"
    "            ),\n"
    "          ],\n"
    "        ),\n"
    "        AutoRoute(page: AvisosRoute.page),\n"
    "      ];\n"
    "}\n"
)


def _read(files: dict[str, str]) -> list[tuple[str, str, str | None, str]]:
    found = surface.extract([{"path": path, "text": text} for path, text in files.items()])
    return sorted(((item.framework, item.kind, item.path, item.file) for item in found.items), key=lambda item: (item[0], item[1], item[2] or ""))


def _paths_of(text: str, path: str = "lib/rotas.dart") -> list[str | None]:
    return [route for _, _, route, _ in _read({path: text})]


class Navigator(unittest.TestCase):
    def test_a_tabela_do_aplicativo_e_o_home_viram_telas(self) -> None:
        found = _read({
            "lib/main.dart": (
                "Widget build(BuildContext context) {\n"
                "  return MaterialApp(\n"
                "    home: const SplashPage(),\n"
                "    initialRoute: '/login',\n"
                "    routes: {\n"
                "      '/login': (context) => const LoginPage(),\n"
                "      '/pedidos': (_) {\n"
                "        return const PedidosPage();\n"
                "      },\n"
                "      // '/comentada': (context) => const X(),\n"
                "    },\n"
                "  );\n"
                "}\n"
            )
        })
        self.assertEqual(
            [
                (surface.FLUTTER_NAVIGATOR, "page", "/", "lib/main.dart"),
                (surface.FLUTTER_NAVIGATOR, "page", "/login", "lib/main.dart"),
                (surface.FLUTTER_NAVIGATOR, "page", "/pedidos", "lib/main.dart"),
            ],
            found,
        )

    def test_a_tabela_declarada_a_parte_e_lida_pelo_tipo(self) -> None:
        self.assertEqual(["/a", "/b"], _paths_of("final Map<String, WidgetBuilder> tabela = {\n  '/a': (c) => const A(),\n  '/b': (c) => const B(),\n};\n"))
        self.assertEqual(["/c"], _paths_of("Map<String, WidgetBuilder> get tabela => {\n  '/c': (c) => const C(),\n};\n"))
        self.assertEqual(["/d"], _paths_of("final tabela = <String, Widget Function(BuildContext)>{\n  '/d': (c) => const D(),\n};\n"))

    def test_on_generate_route_le_o_que_e_comparado_com_o_nome_pedido(self) -> None:
        text = (
            "Route<dynamic>? gerar(RouteSettings settings) {\n"
            "  if (settings.name == '/ajuda') {\n    return tela(const AjudaPage());\n  }\n"
            "  switch (settings.name) {\n"
            "    case '/carrinho':\n      return tela(const CarrinhoPage());\n"
            "    case '/pedido':\n      return tela(const PedidoPage());\n"
            "    default:\n      return null;\n"
            "  }\n"
            "}\n"
        )
        self.assertEqual(["/ajuda", "/carrinho", "/pedido"], _paths_of(text))

    def test_o_switch_de_expressao_tambem_e_lido(self) -> None:
        text = "Widget tela(RouteSettings s) => switch (s.name) {\n  '/a' => const A(),\n  '/b' => const B(),\n  _ => const Erro(),\n};\n"
        self.assertEqual(["/a", "/b"], _paths_of(text))

    def test_o_que_parece_rota_e_nao_e_fica_fora(self) -> None:
        text = (
            "String rotulo(Usuario usuario) {\n  switch (usuario.name) {\n    case 'admin':\n      return 'A';\n    default:\n      return 'C';\n  }\n}\n"
            "final api = Cliente(routes: {'pedidos': '/v1/pedidos'});\n"
            "final itens = [{'path': '/pedidos'}];\n"
            "const atalho = Atalho(path: '/sobre', name: 'Sobre');\n"
            "const exemplo = \"GoRoute(path: '/texto', builder: (c, s) => const X())\";\n"
        )
        self.assertEqual([], _read({"lib/menu.dart": text}))


class Packages(unittest.TestCase):
    def test_go_route_herda_o_caminho_do_pai_e_o_so_redirect_e_redirecionamento(self) -> None:
        self.assertEqual(
            [
                (surface.GO_ROUTER, "page", None, "lib/roteador.dart"),
                (surface.GO_ROUTER, "page", "/loja", "lib/roteador.dart"),
                (surface.GO_ROUTER, "page", "/loja/produtos/:id", "lib/roteador.dart"),
                (surface.GO_ROUTER, "redirect", "/entrar", "lib/roteador.dart"),
            ],
            _read({"lib/roteador.dart": GO_ROUTER}),
        )

    def test_caminho_com_interpolacao_sai_nao_resolvido_com_o_texto(self) -> None:
        found = surface.extract([{"path": "lib/roteador.dart", "text": GO_ROUTER}])
        unresolved = [item for item in found.items if not item.resolved]
        self.assertEqual(["/filial/$filial"], [item.expression for item in unresolved])

    def test_get_page_concatena_o_nome_dos_filhos(self) -> None:
        text = (
            "final paginas = [\n"
            "  GetPage(\n"
            "    name: '/admin',\n"
            "    page: () => const AdminPage(),\n"
            "    children: [\n"
            "      GetPage(name: '/usuarios', page: () => const UsuariosPage()),\n"
            "    ],\n"
            "  ),\n"
            "];\n"
        )
        self.assertEqual([(surface.GETX, "page", "/admin", "lib/paginas.dart"), (surface.GETX, "page", "/admin/usuarios", "lib/paginas.dart")], _read({"lib/paginas.dart": text}))

    def test_auto_route_le_a_lista_do_roteador_com_o_caminho_dos_pais(self) -> None:
        found = surface.extract([{"path": "lib/app_router.dart", "text": AUTO_ROUTE}]).items
        self.assertEqual(
            [
                ("page", "/entrada", "EntradaRoute", None),
                ("page", "/conta", "ContaRoute", None),
                ("redirect", "/conta", None, "/conta/dados"),
                ("page", "/conta/dados", "DadosRoute", None),
                ("page", "/conta/faturas/:id", "FaturaRoute", None),
                ("page", None, "AvisosRoute", None),
            ],
            [(item.kind, item.path, item.component, item.target) for item in found],
        )
        self.assertEqual({surface.AUTO_ROUTE}, {item.framework for item in found})

    def test_auto_route_liga_a_rota_ao_arquivo_da_tela_anotada(self) -> None:
        files = {
            "lib/app_router.dart": AUTO_ROUTE,
            "lib/telas/entrada_page.dart": "import 'package:auto_route/auto_route.dart';\n\n@RoutePage()\nclass EntradaPage extends StatelessWidget {}\n",
            "lib/telas/fatura_screen.dart": "import 'package:auto_route/auto_route.dart';\n\n@RoutePage()\n@immutable\nfinal class FaturaScreen extends StatelessWidget {}\n",
            "lib/telas/meus_dados.dart": "import 'package:auto_route/auto_route.dart';\n\n@RoutePage(name: 'DadosRoute')\nclass MeusDados extends StatelessWidget {}\n",
            # A mesma rota gerada em dois arquivos: ninguém sabe qual o roteador usa.
            "lib/telas/conta_page.dart": "import 'package:auto_route/auto_route.dart';\n\n@RoutePage()\nclass ContaPage extends StatelessWidget {}\n",
            "lib/antigas/conta_page.dart": "import 'package:auto_route/auto_route.dart';\n\n@RoutePage()\nclass ContaPage extends StatelessWidget {}\n",
        }
        found = surface.extract([{"path": path, "text": text} for path, text in files.items()]).items
        self.assertEqual(
            {
                "EntradaRoute": "lib/telas/entrada_page.dart",
                "FaturaRoute": "lib/telas/fatura_screen.dart",
                "DadosRoute": "lib/telas/meus_dados.dart",
                "ContaRoute": None,
                "AvisosRoute": None,
            },
            {item.component: item.module for item in found if item.component},
        )

    def test_a_tela_anotada_guarda_linha_no_indice_e_a_consulta_a_liga(self) -> None:
        screen = "import 'package:auto_route/auto_route.dart';\n\n@RoutePage()\nclass EntradaPage extends StatelessWidget {}\n"
        relations = extract.extract("lib/telas/entrada_page.dart", screen)
        self.assertEqual((("EntradaRoute",), []), (relations.surface.screens, relations.nodes))
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source("lib/app_router.dart", AUTO_ROUTE), source("lib/telas/entrada_page.dart", screen)])
            answer = entry_points.entry_points(root, PROJECT)
        modules = {item["component"]: item["module"] for item in answer["entryPoints"] if item["component"]}
        self.assertEqual("lib/telas/entrada_page.dart", modules["EntradaRoute"])
        self.assertIsNone(modules["ContaRoute"])

    def test_auto_route_sem_path_sai_nao_resolvida_com_a_pagina_escrita(self) -> None:
        found = surface.extract([{"path": "lib/app_router.dart", "text": AUTO_ROUTE}]).items
        self.assertEqual([(False, "AvisosRoute.page")], [(item.resolved, item.expression) for item in found if item.path is None])

    def test_rota_com_nome_do_auto_route_so_vale_no_arquivo_que_importa_o_pacote(self) -> None:
        text = "const atalho = CustomRoute(path: '/atalho', page: SizedBox());\nfinal rota = AutoRoute(path: '/x', page: XRoute.page);\n"
        self.assertEqual([], _read({"lib/atalhos.dart": text}))

    def test_constante_de_outro_arquivo_resolve_e_sem_o_arquivo_fica_nao_resolvida(self) -> None:
        table = "final Map<String, WidgetBuilder> tabela = {\n  Rotas.login: (c) => const LoginPage(),\n  Rotas.pedido: (c) => const PedidoPage(),\n};\n"
        self.assertEqual(
            [(surface.FLUTTER_NAVIGATOR, "page", "/login", "lib/tabela.dart"), (surface.FLUTTER_NAVIGATOR, "page", "/pedidos/detalhe", "lib/tabela.dart")],
            _read({"lib/tabela.dart": table, "lib/nomes.dart": NAMES}),
        )
        alone = surface.extract([{"path": "lib/tabela.dart", "text": table}]).items
        self.assertEqual([(False, "Rotas.login"), (False, "Rotas.pedido")], [(item.resolved, item.expression) for item in alone])

    def test_arquivo_gerado_e_arquivo_de_teste_nao_sao_lidos(self) -> None:
        route = "final rota = GoRoute(path: '/x', builder: (c, s) => const X());\n"
        self.assertEqual([], _read({"lib/roteador.g.dart": route, "lib/modelo.freezed.dart": route, "lib/app_router.gr.dart": route, "test/roteador_test.dart": route}))


class Indexed(unittest.TestCase):
    SOURCES = (
        ("movel/lib/nomes.dart", NAMES),
        ("movel/lib/roteador.dart", GO_ROUTER),
        ("movel/lib/tela.dart", "class Tela extends StatelessWidget {\n  const Tela({super.key});\n}\n"),
    )

    def _sources(self) -> list[dict]:
        return [source(path, text) for path, text in self.SOURCES]

    def test_a_rota_do_flutter_vira_no_e_aresta_do_arquivo_que_a_declara(self) -> None:
        relations = extract.extract("movel/lib/roteador.dart", GO_ROUTER)
        self.assertEqual(4, len([node for node in relations.nodes if node.kind == "entry_point"]))
        self.assertEqual(4, len([edge for edge in relations.edges if edge[0] == layer.EXPOSES]))
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, self._sources())
            conn = sqlite3.connect(store.index_file(root, PROJECT))
            try:
                nodes = conn.execute("SELECT COUNT(*) FROM nodes WHERE kind = 'entry_point'").fetchone()[0]
            finally:
                conn.close()
        self.assertEqual(4, nodes)

    def test_a_operacao_lista_as_telas_e_diz_o_que_do_flutter_fica_de_fora(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, self._sources())
            answer = entry_points.entry_points(root, PROJECT)
        listed = sorted((item["kind"], item["path"] or item["expression"], item["resolved"]) for item in answer["entryPoints"])
        self.assertEqual(
            [("page", "/filial/$filial", False), ("page", "/loja", True), ("page", "/loja/produtos/:id", True), ("redirect", "/entrar", True)], listed
        )
        self.assertEqual({surface.GO_ROUTER: 4}, answer["counts"]["byFramework"])
        self.assertLessEqual({surface.FLUTTER_NAVIGATOR, surface.GO_ROUTER, surface.GETX, surface.AUTO_ROUTE}, set(answer["readers"]))
        kinds = {spot["kind"] for spot in answer["blindSpots"]}
        self.assertIn(entry_points.FLUTTER_ROUTES, kinds)
        self.assertNotIn(entry_points.FRAMEWORK_WITHOUT_READER, kinds)

    def test_sem_dart_no_projeto_o_ponto_cego_do_flutter_nao_aparece(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, [source("web/src/a.ts", "export const a = 1;\n")])
            answer = entry_points.entry_points(root, PROJECT)
        self.assertNotIn(entry_points.FLUTTER_ROUTES, {spot["kind"] for spot in answer["blindSpots"]})


if __name__ == "__main__":
    unittest.main()
