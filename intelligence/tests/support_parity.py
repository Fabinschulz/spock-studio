"""Um par pequeno (legado Flutter com auto_route, moderno Next.js) para os testes do casamento: cabe numa fixture e tem um caso de cada tipo.

O que ele tem de propósito: uma tela de rota e chamada iguais; uma de rota renomeada com as mesmas chamadas (uma delas por método sem nome de
verbo no legado); uma de rota e nome iguais com contratos diferentes; uma que só o nome liga; e uma sem par de cada lado.
"""

from __future__ import annotations

OLD, NEW = "p-aaaaaaaaaaaa", "p-bbbbbbbbbbbb"
PAIR = "pair-dddddddddddd"

_PUBSPEC = "name: loja\nenvironment:\n  sdk: '>=3.0.0 <4.0.0'\ndependencies:\n  flutter:\n    sdk: flutter\n  auto_route: ^9.0.0\n  dio: ^5.0.0\n"

_API = """import 'package:dio/dio.dart';

class Api {
  final Dio _dio = Dio();
  final String _base;

  Api(this._base);

  Future<Response> get({required String url}) => _dio.get('$_base$url');

  Future<Response> post({required String url, Object? data}) => _dio.post('$_base$url', data: data);

  Future<Response> remove({required String url}) => _dio.delete('$_base$url');
}
"""

_FRAME = """import 'package:flutter/widgets.dart';

import 'api.dart';

class Moldura extends StatelessWidget {
  final Widget filho;
  final Api? api;

  const Moldura({super.key, required this.filho, this.api});

  @override
  Widget build(BuildContext context) => filho;
}
"""

_ROUTER = """import 'package:auto_route/auto_route.dart';

part 'app_router.gr.dart';

@AutoRouterConfig()
class AppRouter extends RootStackRouter {
  @override
  List<AutoRoute> get routes => [
        AutoRoute(path: '/entrar', page: EntrarRoute.page, initial: true),
        AutoRoute(path: '/pedidos', page: PedidosRoute.page),
        AutoRoute(path: '/clientes', page: ClientesRoute.page),
        AutoRoute(path: '/relatorios', page: RelatoriosRoute.page),
      ];
}
"""


def _page(name: str, repo: str) -> str:
    return (
        "import 'package:auto_route/auto_route.dart';\nimport 'package:flutter/widgets.dart';\n\n"
        f"import '../dados/{repo}.dart';\nimport '../nucleo/moldura.dart';\n\n"
        f"@RoutePage()\nclass {name}Page extends StatelessWidget {{\n  const {name}Page({{super.key}});\n\n"
        "  @override\n  Widget build(BuildContext context) => const Moldura(filho: SizedBox());\n}\n"
    )


def _repo(name: str, calls: list[str]) -> str:
    body = "\n\n".join(f"  {call}" for call in calls)
    return f"import '../nucleo/api.dart';\n\nclass {name} {{\n  final Api _api;\n\n  {name}(this._api);\n\n{body}\n}}\n"


LEGACY_PAIR = [
    ("pubspec.yaml", _PUBSPEC),
    ("lib/app_router.dart", _ROUTER),
    ("lib/nucleo/api.dart", _API),
    ("lib/nucleo/moldura.dart", _FRAME),
    ("lib/telas/entrar_page.dart", _page("Entrar", "sessao_repo")),
    ("lib/telas/pedidos_page.dart", _page("Pedidos", "pedidos_repo")),
    ("lib/telas/clientes_page.dart", _page("Clientes", "clientes_repo")),
    ("lib/telas/relatorios_page.dart", _page("Relatorios", "relatorios_repo")),
    ("lib/dados/sessao_repo.dart", _repo("SessaoRepo", ['Future<Response> entrar(Object corpo) => _api.post(url: "/api/sessao/entrar", data: corpo);'])),
    ("lib/dados/pedidos_repo.dart", _repo("PedidosRepo", [
        'Future<Response> listar() => _api.get(url: "/api/pedidos");',
        'Future<Response> criar(Object corpo) => _api.post(url: "/api/pedidos", data: corpo);',
        'Future<Response> apagar(String id) => _api.remove(url: "/api/pedidos/$id");',
    ])),
    ("lib/dados/clientes_repo.dart", _repo("ClientesRepo", ['Future<Response> listar() => _api.get(url: "/api/clientes");'])),
    ("lib/dados/relatorios_repo.dart", _repo("RelatoriosRepo", ['Future<Response> vendas() => _api.get(url: "/api/relatorios/vendas");'])),
]

_HTTP = "import axios from 'axios';\n\nexport const api = axios.create({ baseURL: process.env.NEXT_PUBLIC_API_URL });\n"


def _api(functions: list[tuple[str, str, str]]) -> str:
    body = "\n".join(f"export async function {name}({arguments}) {{\n  return {call};\n}}\n" for name, arguments, call in functions)
    return f"import {{ api }} from '../shared/http';\n\n{body}"


def _screen(name: str, names: str = "", module: str = "", depth: str = "../..") -> str:
    imported = f"import {{ {names} }} from '{depth}/features/{module}';\n\n" if module else ""
    used = f"  void [{names}];\n" if module else ""
    return f"{imported}export default function {name}() {{\n{used}  return <main>{name}</main>;\n}}\n"


MODERN_PAIR = [
    ("next.config.mjs", "const nextConfig = { reactStrictMode: true };\n\nexport default nextConfig;\n"),
    ("package.json", '{\n  "name": "loja-moderna",\n  "private": true,\n  "dependencies": { "axios": "^1.7.0", "next": "^15.0.0", "react": "^19.0.0" }\n}\n'),
    ("src/shared/http.ts", _HTTP),
    ("src/features/sessao-api.ts", _api([("entrar", "corpo: unknown", "api.post('/api/sessao/entrar', corpo)")])),
    ("src/features/encomendas-api.ts", _api([
        ("listar", "", "api.get('/api/pedidos')"),
        ("criar", "corpo: unknown", "api.post('/api/pedidos', corpo)"),
        ("apagar", "codigo: string", "api.delete(`/api/pedidos/${codigo}`)"),
    ])),
    ("src/features/relatorios-api.ts", _api([("posicoes", "", "api.get('/api/relatorios/estoque')")])),
    ("src/app/entrar/page.tsx", _screen("EntrarPage", "entrar", "sessao-api")),
    ("src/app/encomendas/page.tsx", _screen("EncomendasPage", "apagar, criar, listar", "encomendas-api")),
    ("src/app/relatorios/page.tsx", _screen("RelatoriosPage", "posicoes", "relatorios-api")),
    ("src/app/clientes/novo/page.tsx", _screen("ClienteNovoPage")),
    ("src/app/ajuda/page.tsx", _screen("AjudaPage")),
]

# O que o casamento do par acima tem de dar: (tipo, rota do legado, rota do moderno).
EXPECTED_PAIR = [
    ("matched", "/entrar", "/entrar"),
    ("matched", "/pedidos", "/encomendas"),
    ("conflicting", "/relatorios", "/relatorios"),
    ("candidate", "/clientes", "/clientes/novo"),
]


def match_payload(root: str, action: str = "read", **changes) -> dict:
    return {
        "schema": "ai.parity.match.start.v1", "parityId": "pty-cccccccccccc", "pairId": PAIR, "action": action, "knowledgeRoot": root,
        "sides": {"legacy": {"projectId": OLD}, "modern": {"projectId": NEW}}, **changes,
    }


def state_payload(root: str, declarations: list[dict] | None = None, **changes) -> dict:
    return {
        "schema": "ai.parity.state.start.v1", "parityId": "pty-cccccccccccc", "pairId": PAIR, "action": "read", "knowledgeRoot": root,
        "sides": {"legacy": {"projectId": OLD}, "modern": {"projectId": NEW}}, "declarations": declarations or [], **changes,
    }
