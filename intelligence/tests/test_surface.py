import unittest
from pathlib import Path

import _paths  # noqa: F401

from knowledge import surface

ROOT = Path(__file__).resolve().parents[2]


def _map(**files: str) -> surface.SurfaceMap:
    return surface.extract([{"path": path.replace("__", "/").replace("_dot_", "."), "text": text} for path, text in files.items()])


def _found(result: surface.SurfaceMap, *kinds: str) -> set[str]:
    return {item.path for item in result.items if item.kind in kinds and item.path}


class ReactRouterObjectTests(unittest.TestCase):
    def test_caminhos_aninhados_filhos_relativos_e_indice(self) -> None:
        result = _map(
            src__routes_dot_tsx="""
import { createBrowserRouter } from 'react-router';
export const router = createBrowserRouter([
  {
    path: '/',
    element: <Layout />,
    children: [
      { index: true, element: <Home /> },
      { path: 'pedidos', element: <Pedidos /> },
      { path: 'clientes', children: [
        { index: true, element: <Clientes /> },
        { path: ':id', element: <Cliente /> },
        { path: '/sobre', element: <Sobre /> },
      ] },
    ],
  },
  { path: '*', element: <NaoEncontrada /> },
]);
"""
        )

        self.assertEqual({"/", "/pedidos", "/clientes", "/clientes/:id", "/sobre", "/*"}, _found(result, surface.PAGE))
        self.assertEqual({"/", "/clientes"}, _found(result, surface.LAYOUT))

    def test_constantes_de_outro_arquivo_resolvem_e_a_origem_aponta_a_linha(self) -> None:
        result = _map(
            src__paths_dot_ts="export const paths = {\n  home: '/',\n  pedidos: '/pedidos',\n  admin: { usuarios: '/admin/usuarios' }\n} as const;\n",
            src__routes_dot_tsx=(
                "import { RouteObject } from 'react-router';\n"
                "import { paths } from './paths';\n"
                "export const routes: RouteObject[] = [\n"
                "  { path: paths.pedidos, element: <A /> },\n"
                "  { path: paths.admin.usuarios, element: <B /> },\n"
                "];\n"
            ),
        )

        pages = {item.path: item for item in result.of_kind(surface.PAGE)}
        self.assertEqual({"/pedidos", "/admin/usuarios"}, set(pages))
        self.assertEqual(
            ("src/routes.tsx", 4, surface.ORIGIN_CODE), (pages["/pedidos"].file, pages["/pedidos"].line, pages["/pedidos"].origin)
        )
        self.assertIn("paths.pedidos", pages["/pedidos"].evidence)

    def test_caminho_que_o_codigo_nao_resolve_aparece_como_nao_resolvido(self) -> None:
        result = _map(
            src__routes_dot_tsx=(
                "import { RouteObject } from 'react-router';\n"
                "export const routes: RouteObject[] = [\n"
                "  { path: prefixoDoTenant() + '/painel', element: <A /> },\n"
                "  { path: `/p/${id}`, element: <B /> },\n"
                "  { path: '/fixa', element: <C /> },\n"
                "];\n"
            )
        )

        unresolved = [item for item in result.items if not item.resolved]
        self.assertEqual(2, len(unresolved))
        self.assertTrue(all(item.path is None and item.expression for item in unresolved))
        self.assertEqual({"/fixa"}, _found(result, surface.PAGE))

    def test_nome_repetido_com_valores_diferentes_nao_e_adivinhado(self) -> None:
        result = _map(
            src__a_dot_ts="export const base = '/a';\n",
            src__b_dot_ts="export const base = '/b';\n",
            src__routes_dot_tsx="import { RouteObject } from 'react-router';\nexport const r: RouteObject[] = [{ path: base, element: <X /> }];\n",
        )

        self.assertEqual([False], [item.resolved for item in result.items])

    def test_redirecionamento_guarda_o_destino_e_nao_e_tela(self) -> None:
        result = _map(
            src__routes_dot_tsx=(
                "import { RouteObject, Navigate } from 'react-router';\n"
                "export const r: RouteObject[] = [\n"
                "  { path: '/antiga', element: <Navigate to=\"/nova\" replace /> },\n"
                "  { path: '/nova', element: <Nova /> },\n"
                "];\n"
            )
        )

        redirect = result.of_kind(surface.REDIRECT)[0]
        self.assertEqual(("/antiga", "/nova"), (redirect.path, redirect.target))
        self.assertEqual({"/nova"}, _found(result, surface.PAGE))

    def test_tela_carregada_sob_demanda_aponta_o_arquivo(self) -> None:
        result = _map(
            src__routes_dot_tsx=(
                "import { RouteObject } from 'react-router';\n"
                "export const r: RouteObject[] = [\n"
                "  { path: '/configurar', element: page(() => import('./telas/configurar')) },\n"
                "];\n"
            ),
            src__telas__configurar_dot_tsx="export default function Configurar() { return null; }\n",
        )

        self.assertEqual("src/telas/configurar.tsx", result.of_kind(surface.PAGE)[0].module)

    def test_objeto_com_path_fora_de_roteador_e_ignorado(self) -> None:
        result = _map(
            src__api_dot_ts="export const chamada = { path: '/api/x', element: 1, method: 'GET' };\n",
            src__routes_dot_tsx="// path: '/comentado', element: 1\nconst texto = \"{ path: '/em-string', element: 1 }\";\n",
        )

        self.assertEqual([], result.items)

    def test_arquivo_de_teste_nao_entra(self) -> None:
        result = _map(
            src__routes_dot_test_dot_tsx="import { createMemoryRouter } from 'react-router';\nconst r = createMemoryRouter([{ path: '/x', element: <X /> }]);\n"
        )

        self.assertEqual([], result.items)
        self.assertEqual(1, result.files_skipped)


class ReactRouterJsxTests(unittest.TestCase):
    def test_route_aninhado_com_indice_e_redirect(self) -> None:
        result = _map(
            src__app_dot_tsx="""
import { Routes, Route, Navigate } from 'react-router';
export function App() {
  return (
    <Routes>
      <Route path="/" element={<Layout />}>
        <Route index element={<Home />} />
        <Route path="pedidos" element={<Pedidos />}>
          <Route path=":id" element={<Pedido />} />
        </Route>
        <Route path="velho" element={<Navigate to="/pedidos" />} />
      </Route>
    </Routes>
  );
}
"""
        )

        self.assertEqual({"/", "/pedidos/:id"}, _found(result, surface.PAGE))
        self.assertEqual({"/", "/pedidos"}, _found(result, surface.LAYOUT))
        self.assertEqual({"/velho"}, _found(result, surface.REDIRECT))
        self.assertEqual("/pedidos", result.of_kind(surface.REDIRECT)[0].target)


class AspNetTests(unittest.TestCase):
    def test_minimal_api_com_grupos_encadeados(self) -> None:
        result = _map(
            Program_dot_cs="""
var app = builder.Build();
app.MapGet("/saude", () => "ok");
var api = app.MapGroup("/api");
var pedidos = api.MapGroup("/pedidos").RequireAuthorization();
pedidos.MapGet("/", () => Results.Ok());
pedidos.MapGet("/{id}", (int id) => Results.Ok());
pedidos.MapPost("", (Pedido p) => { var x = 1; return Results.Created(); });
api.MapMethods("/lote", new[] { "PUT", "PATCH" }, () => Results.Ok());
app.MapGroup("/v2").MapDelete("/{id}", (int id) => Results.NoContent());
"""
        )

        found = {(item.method, item.path) for item in result.of_kind(surface.ENDPOINT)}
        self.assertEqual(
            {
                ("GET", "/saude"),
                ("GET", "/api/pedidos"),
                ("GET", "/api/pedidos/{id}"),
                ("POST", "/api/pedidos"),
                ("PUT", "/api/lote"),
                ("PATCH", "/api/lote"),
                ("DELETE", "/v2/{id}"),
            },
            found,
        )
        self.assertTrue(all(item.line > 0 and item.origin == surface.ORIGIN_CODE for item in result.items))

    def test_grupo_recebido_por_parametro_marca_prefixo_possivelmente_faltando(self) -> None:
        result = _map(
            Rotas__Clientes_dot_cs="""
public static class Clientes
{
    public static void Mapear(this RouteGroupBuilder grupo)
    {
        grupo.MapGet("/clientes", () => Results.Ok());
    }
}
"""
        )

        item = result.of_kind(surface.ENDPOINT)[0]
        self.assertEqual("/clientes", item.path)
        self.assertTrue(item.partial)

    def test_controller_com_token_template_e_rota_absoluta(self) -> None:
        result = _map(
            Controllers__PedidosController_dot_cs="""
namespace App.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PedidosController : ControllerBase
{
    private readonly IServico _servico;

    public PedidosController(IServico servico) { _servico = servico; }

    [HttpGet]
    public async Task<ActionResult<List<Pedido>>> Listar() => Ok();

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(Pedido), 200)]
    public IActionResult Obter(int id)
    {
        var texto = "[HttpGet(\\"falso\\")]";
        return Ok();
    }

    [HttpPost, Authorize]
    public IActionResult Criar([FromBody] Pedido pedido) { return Ok(); }

    [HttpGet("/status")]
    public IActionResult Status() { return Ok(); }

    [HttpDelete("{id}")]
    [NonAction]
    public IActionResult Interno(int id) { return Ok(); }

    [HttpGet("privado")]
    private IActionResult Escondido() { return Ok(); }

    [Route("acao/[action]")]
    public IActionResult Qualquer() { return Ok(); }
}
"""
        )

        found = {(item.method, item.path) for item in result.of_kind(surface.ENDPOINT)}
        self.assertEqual(
            {
                ("GET", "/api/Pedidos"),
                ("GET", "/api/Pedidos/{id:int}"),
                ("POST", "/api/Pedidos"),
                ("GET", "/status"),
                (None, "/api/Pedidos/acao/Qualquer"),
            },
            found,
        )

    def test_comentario_e_string_nao_viram_endpoint(self) -> None:
        result = _map(
            Program_dot_cs='// app.MapGet("/comentado", () => 1);\nvar texto = "app.MapGet(\\"/em-string\\", x)";\n/* app.MapPost("/bloco", x); */\n'
        )

        self.assertEqual([], result.items)

    def test_caminho_montado_em_tempo_de_execucao_nao_e_inventado(self) -> None:
        result = _map(Program_dot_cs='app.MapGet(Rotas.Pedidos, () => 1);\napp.MapGet($"/v{versao}/x", () => 1);\n')

        self.assertEqual([False, False], [item.resolved for item in result.items])
        self.assertTrue(all(item.path is None for item in result.items))


class CoverageTests(unittest.TestCase):
    def test_conta_o_que_achou_o_que_faltou_e_o_que_sobrou_sem_olhar_a_caixa(self) -> None:
        result = _map(
            src__routes_dot_tsx="import { RouteObject } from 'react-router';\nexport const r: RouteObject[] = [{ path: '/A', element: <A /> }, { path: '/b', element: <B /> }];\n"
        )

        report = surface.coverage(result.items, ["/a", "/c"])

        self.assertEqual({"expected": 2, "found": 1, "missing": ["/c"], "extra": ["/b"], "recall": 0.5}, report)


# O gabarito das telas do próprio aplicativo, escrito à mão a partir do menu e da tela de cada uma, sem olhar o que o extrator
# acha: as 40 chaves de ``shared/routing/paths.ts`` mais os padrões da execução e do ciclo.
SPOCK_UI_GABARITO = [
    "/",
    "/boas-vindas",
    "/projeto",
    "/projeto/harness",
    "/projeto/conhecimento",
    "/projeto/arquitetura",
    "/projeto/catalogo",
    "/projeto/banco",
    "/configurar",
    "/pedido",
    "/agentes",
    "/agentes/ide",
    "/seguranca",
    "/qualidade",
    "/qualidade/avaliacoes",
    "/ideia",
    "/portfolio",
    "/gestao",
    "/gestao/assistente",
    "/gestao/relatorio",
    "/execucoes",
    "/ciclo",
    "/rotinas",
    "/para-revisar",
    "/uso-de-modelos",
    "/linha-do-tempo",
    "/auditoria",
    "/conexoes",
    "/integracoes",
    "/cloud",
    "/infraestrutura",
    "/conexoes/modelos",
    "/configuracoes",
    "/configuracoes/ia",
    "/configuracoes/geral",
    "/configuracoes/diagnostico",
    "/configuracoes/notificacoes",
    "/configuracoes/idioma",
    "/configuracoes/atualizacoes",
    "/configuracoes/sobre",
    "/execucao/:runId",
    "/ciclo/:key",
]


class SpockMeasurementTests(unittest.TestCase):
    def test_telas_do_aplicativo_contra_o_gabarito(self) -> None:
        ui = ROOT / "desktop" / "ui" / "src"
        if not ui.is_dir():
            self.skipTest("a interface do aplicativo não está neste checkout")
        files = [
            {"path": path.relative_to(ROOT).as_posix(), "text": path.read_text(encoding="utf-8")}
            for path in ui.rglob("*.ts*")
            if "node_modules" not in path.parts
        ]

        result = surface.extract(files)
        report = surface.coverage(result.items, SPOCK_UI_GABARITO, surface.PAGE, surface.REDIRECT)

        self.assertEqual([], report["missing"], report)
        self.assertEqual([], report["extra"], report)
        self.assertEqual(0, result.to_dict()["unresolved"])
        self.assertTrue(all(item.line > 0 and item.file for item in result.items))


if __name__ == "__main__":
    unittest.main()
