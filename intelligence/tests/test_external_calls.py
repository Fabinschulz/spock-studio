"""As bordas no índice: o leitor tira de um arquivo as chamadas HTTP que ele escreve, a camada grava o nó ``external_api`` e a aresta
``calls_external``, e a leitura do índice resolve os caminhos na consulta, com o envelope das análises (evidência, corte, pontos cegos e ``stale``)."""

import sqlite3
import unittest
from contextlib import contextmanager
from pathlib import Path

import _paths  # noqa: F401
from support_analysis import dump, source
from support_files import TemporaryDirectory

from contracts.messages import parse_search
from evaluations import external_calls as gauge
from evaluations.relations import corpus_sources
from knowledge import external, external_rows, extract, graph_rows, store
from knowledge import index as rag
from knowledge.analysis import blind_spots, external_calls
from knowledge.extract import external_calls as layer
from knowledge.lookup import lookup

PROJECT = "p-0123456789ab"
ORIGIN = f"{layer.ExternalCallExtractor.name}@{layer.ExternalCallExtractor.version}"

PATHS = 'export const API = {\n  pedidos: "/pedidos",\n} as const;\n'
ORDERS = (
    'import { api } from "../shared/http";\n'
    'import { API } from "../routing/paths";\n'
    "\n"
    "export const listar = () => api.get(API.pedidos);\n"
    "export const detalhe = (id: string) => api.get(`/pedidos/${id}`);\n"
    "export const montado = (formato: string) => api.get(montar(formato));\n"
)
CLIENT = 'public class Estoque(HttpClient http)\n{\n    public Task<string> Saldos() => http.GetStringAsync("/estoque/saldos");\n}\n'


def _project() -> list[dict]:
    return [source("web/src/routing/paths.ts", PATHS), source("web/src/pedidos/pedidos-api.ts", ORDERS), source("api/Estoque.cs", CLIENT)]


def _read(path: str, text: str, *others: tuple[str, str]) -> list[external.ExternalCall]:
    return external.extract([source(path, text), *(source(other, body) for other, body in others)])


def _shown(calls: list[external.ExternalCall]) -> list[tuple]:
    return [(call.method or call.called, (call.host or "") + call.path if call.resolved else "?" + (call.expression or "")) for call in calls]


@contextmanager
def _connect(root: str):
    conn = sqlite3.connect(store.index_file(root, PROJECT))
    try:
        yield conn
    finally:
        conn.close()


def _kinds(answer: dict) -> set[str]:
    return {spot["kind"] for spot in answer["blindSpots"]}


class TypeScript(unittest.TestCase):
    def test_literal_parametro_no_caminho_e_query_fora(self) -> None:
        text = (
            'import axios from "axios";\n'
            'const api = axios.create({ baseURL: process.env.API });\n'
            'export const a = () => api.get("/pedidos");\n'
            "export const b = (id: string, item: string) => api.put(`/pedidos/${id}/itens/${item}`, {});\n"
            "export const c = (termo: string) => api.get(`/pedidos/busca?q=${termo}`);\n"
            "export const d = (id: string) => api.delete<void>(\n  `/pedidos/${id}`\n);\n"
        )
        calls = _read("web/src/a.ts", text)
        self.assertEqual([("GET", "/pedidos"), ("PUT", "/pedidos/{id}/itens/{item}"), ("GET", "/pedidos/busca"), ("DELETE", "/pedidos/{id}")], _shown(calls))
        self.assertEqual([0, 2, 0, 1], [call.parameters for call in calls])
        self.assertEqual((6, 7), (calls[3].line, calls[3].end_line))

    def test_comentario_texto_mapa_e_registro_de_rota_nao_sao_borda(self) -> None:
        text = (
            'import axios from "axios";\n'
            "// axios.get('/comentado')\n"
            "const texto = \"api.get('/em-texto')\";\n"
            "const cache = new Map<string, string>();\n"
            "cache.get('/pedidos');\n"
            "new URLSearchParams(location.search).get('pagina');\n"
            "request.headers.get('cookie');\n"
            "servidor.get('/saude', (req, res) => res.send('ok'));\n"
        )
        self.assertEqual([], _read("web/src/a.ts", text))

    def test_o_receptor_so_vale_com_sinal_de_cliente(self) -> None:
        text = (
            'import { instancia } from "../shared/http";\n'
            'import { fila } from "../shared/fila";\n'
            "export const a = () => instancia.get('/pedidos');\n"
            "export const b = () => fila.get('/pedidos');\n"
            "export const c = () => this.http.post('/pedidos', {});\n"
        )
        self.assertEqual([("GET", "/pedidos"), ("POST", "/pedidos")], _shown(_read("web/src/a.ts", text)))

    def test_fetch_com_verbo_nas_opcoes_e_prefixo_de_execucao(self) -> None:
        text = (
            "export const a = () => fetch('/sessao', { method: 'POST' });\n"
            "export const b = () => fetch('/sessao');\n"
            "export const c = () => fetch(`${process.env.BASE}/sessao/sair`, opcoes);\n"
            "export const d = () => fetch('https://cotacao.exemplo.test/v1/moedas?base=BRL');\n"
        )
        calls = _read("web/src/a.ts", text)
        self.assertEqual([("POST", "/sessao"), ("GET", "/sessao"), ("fetch", "/sessao/sair"), ("GET", "cotacao.exemplo.test/v1/moedas")], _shown(calls))
        self.assertEqual((True, "process.env.BASE"), (calls[2].partial, calls[2].base))
        self.assertEqual("cotacao.exemplo.test", calls[3].host)

    def test_a_constante_do_arquivo_vale_antes_da_do_projeto_e_o_nome_repetido_nao_resolve(self) -> None:
        own = 'import { api } from "./http";\nconst RECURSO = "/pedidos";\nexport const a = () => api.get(RECURSO);\n'
        outside = 'import { api } from "./http";\nimport { RECURSO } from "./recursos";\nexport const a = () => api.get(RECURSO);\n'
        one = ("web/src/um.ts", 'export const RECURSO = "/clientes";\n')
        two = ("web/src/dois.ts", 'export const RECURSO = "/fornecedores";\n')
        self.assertEqual([("GET", "/pedidos")], _shown(_read("web/src/a.ts", own, one)))
        self.assertEqual([("GET", "/clientes")], _shown(_read("web/src/a.ts", outside, one)))
        self.assertEqual([("GET", "?RECURSO")], _shown(_read("web/src/a.ts", outside, one, two)))

    def test_o_nome_local_nao_e_trocado_por_uma_constante_de_outro_arquivo(self) -> None:
        text = 'import { api } from "./http";\nexport const a = (caminho: string) => api.get(caminho);\n'
        self.assertEqual([("GET", "?caminho")], _shown(_read("web/src/a.ts", text, ("web/src/b.ts", 'export const caminho = "/outro";\n'))))

    def test_request_com_o_nome_de_uma_operacao_remota_nao_e_borda(self) -> None:
        text = (
            'import type { MotorClient } from "./cliente";\n'
            "export const api = (client: MotorClient) => ({\n"
            '  listar: () => client.request("pedido.listar", {}),\n'
            '  saude: () => client.request("/motor/saude"),\n'
            "  repetir: (config: Config) => client.request(config),\n"
            '  itens: () => client.get("pedidos/itens"),\n'
            "});\n"
        )
        # Sem verbo no nome do método, o literal que não é endereço é um nome; com verbo, o caminho relativo vale e ganha a barra.
        self.assertEqual([("request", "/motor/saude"), ("request", "?config"), ("GET", "/pedidos/itens")], _shown(_read("web/src/motor.ts", text)))

    def test_arquivo_de_teste_nao_e_lido(self) -> None:
        text = 'import axios from "axios";\naxios.get("/pedidos");\n'
        self.assertEqual([], _read("web/src/a.test.ts", text))
        self.assertIsNone(external.read("web/tests/a.ts", text))

    def test_a_mesma_chamada_duas_vezes_e_um_item_com_a_contagem(self) -> None:
        text = 'import axios from "axios";\nexport const a = () => axios.get("/pedidos");\nexport const b = () => axios.get("/pedidos");\n'
        calls = _read("web/src/a.ts", text)
        self.assertEqual([("GET", "/pedidos")], _shown(calls))
        self.assertEqual((2, 2), (calls[0].line, calls[0].sites))


class Dart(unittest.TestCase):
    HEAD = "class R {\n  final Api _api;\n  final Dio dio;\n  final ClientRepository _clientRepository;\n  final Disco disco;\n"

    def _calls(self, body: str) -> list[external.ExternalCall]:
        return _read("lib/infra/r.dart", self.HEAD + body + "}\n")

    def test_involucro_com_url_nomeado_verbo_escrito_e_ternario(self) -> None:
        calls = self._calls(
            '  a() => _api.get(url: "/api/pedidos/listar", params: p);\n'
            '  b(String id) => _api.remove(url: "/api/pedidos/$id");\n'
            '  c(bool x) => _api.get(url: x ? "/api/internos" : "/api/externos");\n'
            '  d(String id) => _api.get(url: "/api/detalhe?id=$id");\n'
        )
        self.assertEqual(
            [("GET", "/api/pedidos/listar"), ("remove", "/api/pedidos/{id}"), ("GET", "/api/externos"), ("GET", "/api/internos"), ("GET", "/api/detalhe")],
            _shown(calls),
        )
        self.assertIsNone(calls[1].method)

    def test_path_so_vale_como_url_com_verbo_ou_com_literal_que_comeca_por_barra(self) -> None:
        calls = self._calls(
            '  a(v) => _api.upload(value: v, path: "/api/produtos/imagem");\n'
            '  b(String url) => dio.download(url, path: "/armazenamento/foto.png");\n'
            '  c(v) => disco.salvar(v, path: "/tmp/relatorio.pdf");\n'
            '  d(v) => _api.upload(value: v, path: destino);\n'
        )
        self.assertEqual([("upload", "/api/produtos/imagem"), ("download", "?url")], _shown(calls))

    def test_uri_parse_em_varias_linhas_e_strings_vizinhas(self) -> None:
        calls = self._calls(
            "  a(String p) => http.get(\n    Uri.parse(\n      '$base/trajeto/v1/$p?resumo=completo',\n    ),\n  );\n"
            '  b(int n) => _api.get(\n    url: "/api/busca?inicio=${i ?? \'\'}&"\n        "pagina=$n",\n  );\n'
        )
        self.assertEqual([("GET", "/trajeto/v1/{p}"), ("GET", "/api/busca")], _shown(calls))
        self.assertEqual((True, "base"), (calls[0].partial, calls[0].base))

    def test_repositorio_de_clientes_e_colecao_nao_sao_cliente_http(self) -> None:
        calls = self._calls(
            "  a(String id) => _clientRepository.get(id);\n"
            "  b() => GetIt.I.get<Api>();\n"
            '  c() => prefs.remove("usuario");\n'
        )
        self.assertEqual([], calls)

    def test_request_e_download_so_valem_com_endereco_escrito_ou_recebido(self) -> None:
        text = (
            "class Arquivos {\n  final Dio dio;\n  Arquivos(this.dio);\n"
            '  Future<Response> a() => dio.request("arquivo.listar");\n'
            '  Future<Response> b() => dio.request("/arquivos");\n'
            "  Future<Response> c(String endereco, String destino) => dio.download(endereco, destino);\n"
            "}\n"
        )
        self.assertEqual([("request", "/arquivos"), ("download", "?endereco")], _shown(_read("movel/lib/arquivos.dart", text)))

    def test_arquivo_gerado_nao_e_lido(self) -> None:
        self.assertIsNone(external.read("lib/infra/r.g.dart", self.HEAD + '  a() => dio.get("/x");\n}\n'))


class CSharp(unittest.TestCase):
    def test_http_client_interpolacao_constante_e_request_message(self) -> None:
        text = (
            "public class C(HttpClient http)\n{\n"
            '    private const string Base = "/estoque";\n'
            "    public Task A() => http.GetAsync(Base);\n"
            '    public Task B(int id) => http.GetFromJsonAsync<Item>($"/estoque/{id}");\n'
            '    public Task D(int id) => http.PostAsJsonAsync($"/estoque/{id:D}/baixas", new { });\n'
            '    public Task E() => http.SendAsync(new HttpRequestMessage(HttpMethod.Put, "https://x.exemplo.test/v1/itens"));\n'
            "    public Task F(string destino) => http.DeleteAsync(destino);\n"
            "}\n"
        )
        calls = _read("api/C.cs", text)
        self.assertEqual(
            [("GET", "/estoque"), ("GET", "/estoque/{id}"), ("POST", "/estoque/{id}/baixas"), ("PUT", "x.exemplo.test/v1/itens"), ("DELETE", "?destino")],
            _shown(calls),
        )

    def test_dicionario_e_projeto_de_testes_nao_sao_borda(self) -> None:
        text = 'public class C\n{\n    private readonly Dictionary<string, string> cache = new();\n    public string A() => cache.GetValueOrDefault("/x");\n}\n'
        self.assertEqual([], _read("api/C.cs", text))
        self.assertIsNone(external.read("api/Loja.Tests/CTests.cs", "class T { void A(HttpClient http) { http.GetAsync(\"/x\"); } }\n"))


class Layer(unittest.TestCase):
    def test_um_arquivo_sozinho_declara_o_no_e_a_aresta_de_cada_chamada(self) -> None:
        found = extract.extract("web/src/pedidos/pedidos-api.ts", ORDERS)
        keys = [node.key for node in found.nodes if node.kind == layer.EXTERNAL_API]
        self.assertEqual(["xa:GET {API.pedidos}", "xa:GET /pedidos/{id}", "xa:GET {montar(formato)}"], keys)
        self.assertEqual([4, 5, 6], [node.line for node in found.nodes if node.kind == layer.EXTERNAL_API])
        for key in keys:
            self.assertIn((layer.CALLS_EXTERNAL, key), found.edges)
            self.assertEqual([ORIGIN], found.origins[layer.CALLS_EXTERNAL, key])
        self.assertEqual((5, 5), found.lines[layer.CALLS_EXTERNAL, "xa:GET /pedidos/{id}"])

    def test_a_camada_faz_parte_da_revisao_dos_extratores_e_a_aresta_e_inferida(self) -> None:
        self.assertIn(layer.ExternalCallExtractor.name, [item["name"] for item in extract.describe()])
        self.assertEqual(extract.REVISION, extract.fingerprint())
        self.assertEqual(graph_rows.INFERRED, graph_rows.CONFIDENCE_BY_KIND[layer.CALLS_EXTERNAL])

    def test_arquivo_sem_chamada_nao_ganha_no_nem_linha(self) -> None:
        found = extract.extract("web/src/routing/paths.ts", PATHS)
        self.assertEqual([], [node for node in found.nodes if node.kind == layer.EXTERNAL_API])
        self.assertIsNone(found.external)

    def test_o_teto_por_arquivo_corta_e_conta(self) -> None:
        text = 'import axios from "axios";\n' + "".join(f'axios.get("/a/{n}");\n' for n in range(layer.MAX_CALLS + 3))
        found = extract.extract("web/src/a.ts", text)
        self.assertEqual((layer.MAX_CALLS, 3), (len(found.external.calls), found.external.calls_cut))

    def test_a_linha_gravada_devolve_o_que_o_leitor_tirou_do_arquivo(self) -> None:
        seen = 0
        for item in corpus_sources(gauge._CORPUS):
            read = external.read(item["path"], item["text"])
            if read is None or not read.calls:
                continue
            seen += 1
            self.assertEqual(read, external_rows.decode(item["path"], external_rows.encode(read)), item["path"])
        self.assertGreater(seen, 10)

    def test_linha_de_formato_desconhecido_fica_de_fora(self) -> None:
        self.assertIsNone(external_rows.decode("a.ts", '{"v": 99}'))
        self.assertIsNone(external_rows.decode("a.ts", "nao e json"))


class Stored(unittest.TestCase):
    def test_grava_o_no_a_aresta_inferida_e_a_evidencia(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            with _connect(root) as conn:
                nodes = conn.execute("SELECT id, qualified_name, file, start_line, language FROM nodes WHERE kind = 'external_api' ORDER BY file, start_line").fetchall()
                edges = conn.execute(
                    "SELECT g.target_key, g.target_id, g.confidence, g.extractor, v.start_line FROM graph_edges g "
                    "LEFT JOIN edge_evidence v ON v.edge_id = g.id WHERE g.kind = 'calls_external' AND g.owner_file LIKE 'web/%' ORDER BY v.start_line"
                ).fetchall()
                rows = conn.execute("SELECT key FROM index_meta WHERE key LIKE 'external:%' ORDER BY key").fetchall()
        self.assertIn(("external_api:api/Estoque.cs#xa:GET /estoque/saldos", "GET /estoque/saldos", "api/Estoque.cs", 3, "csharp"), nodes)
        self.assertEqual(4, len(nodes))
        self.assertEqual(
            [
                ("xa:GET {API.pedidos}", "external_api:web/src/pedidos/pedidos-api.ts#xa:GET {API.pedidos}", "inferred", ORIGIN, 4),
                ("xa:GET /pedidos/{id}", "external_api:web/src/pedidos/pedidos-api.ts#xa:GET /pedidos/{id}", "inferred", ORIGIN, 5),
                ("xa:GET {montar(formato)}", "external_api:web/src/pedidos/pedidos-api.ts#xa:GET {montar(formato)}", "inferred", ORIGIN, 6),
            ],
            edges,
        )
        self.assertEqual([("external:api/Estoque.cs",), ("external:web/src/pedidos/pedidos-api.ts",)], rows)

    def test_a_aresta_calls_external_nao_vira_dependencia_de_arquivo(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            request = parse_search({"schema": "ai.knowledge.search.v1", "projectId": PROJECT, "query": "mapa", "knowledgeRoot": root, "limit": 1,
                                    "graph": {"op": "depends", "paths": ["web/src/pedidos/pedidos-api.ts"]}})
            depends = lookup(request)["graph"]["depends"]["web/src/pedidos/pedidos-api.ts"]
        self.assertEqual({"web/src/routing/paths.ts"}, {item["path"] for item in depends})

    def test_tirar_o_arquivo_apaga_o_no_a_aresta_e_a_linha_dele(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            rag.sync(root, PROJECT, [item for item in _project() if not item["path"].endswith("pedidos-api.ts")])
            with _connect(root) as conn:
                left = (
                    conn.execute("SELECT COUNT(*) FROM nodes WHERE kind = 'external_api' AND file LIKE 'web/%'").fetchone()[0],
                    conn.execute("SELECT COUNT(*) FROM graph_edges WHERE kind = 'calls_external' AND owner_file LIKE 'web/%'").fetchone()[0],
                    conn.execute("SELECT COUNT(*) FROM index_meta WHERE key = ?", (external_rows.key("web/src/pedidos/pedidos-api.ts"),)).fetchone()[0],
                )
            answer = external_calls.external_calls(root, PROJECT)
        self.assertEqual((0, 0, 0), left)
        self.assertEqual(["/estoque/saldos"], [item["path"] for item in answer["externalCalls"]])


class Reading(unittest.TestCase):
    def test_resolve_a_constante_de_outro_arquivo_e_deixa_a_expressao_como_foi_escrita(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            answer = external_calls.external_calls(root, PROJECT)
        found = {item["path"] or item["expression"]: item for item in answer["externalCalls"]}
        self.assertEqual({"/pedidos", "/pedidos/{id}", "montar(formato)", "/estoque/saldos"}, set(found))
        orders = found["/pedidos"]
        self.assertEqual(("http", "GET", "get", True, None, "inferred"), (orders["kind"], orders["method"], orders["called"], orders["resolved"], orders["expression"], orders["confidence"]))
        self.assertEqual([{"file": "web/src/pedidos/pedidos-api.ts", "startLine": 4, "endLine": 4}], orders["evidence"])
        self.assertEqual("external_api:web/src/pedidos/pedidos-api.ts#xa:GET {API.pedidos}", orders["id"])
        self.assertEqual((False, None), (found["montar(formato)"]["resolved"], found["montar(formato)"]["path"]))
        self.assertEqual({"total": 4, "unresolved": 1, "partial": 0, "withoutVerb": 0, "absolute": 0, "files": 2, "byMethod": {"GET": 4}}, answer["counts"])

    def test_os_pontos_cegos_fixos_vem_sempre_e_os_observados_quando_ha(self) -> None:
        with TemporaryDirectory() as root:
            empty = external_calls.external_calls(root, PROJECT)
            rag.sync(root, PROJECT, [*_project(), source("jobs/tarefa.py", "import requests\nrequests.get('https://x.exemplo.test/a')\n")])
            answer = external_calls.external_calls(root, PROJECT)
        fixed = {external_calls.BOUNDARY_READERS, external_calls.BOUNDARY_CLIENT_SIGN, external_calls.BOUNDARY_SERVER}
        self.assertEqual((None, []), (empty["graphRevision"], empty["externalCalls"]))
        self.assertLessEqual(fixed | {blind_spots.NOT_INDEXED}, _kinds(empty))
        self.assertLessEqual(fixed | {external_calls.BOUNDARY_UNRESOLVED, external_calls.BOUNDARY_LANGUAGE}, _kinds(answer))
        self.assertIn("python", [spot["where"] for spot in answer["blindSpots"] if spot["kind"] == external_calls.BOUNDARY_LANGUAGE])
        self.assertNotIn(external_calls.BOUNDARY_NO_VERB, _kinds(answer))

    def test_o_corte_e_o_filtro_por_pasta(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            cut = external_calls.external_calls(root, PROJECT, (), 1)
            only = external_calls.external_calls(root, PROJECT, ("api",))
        self.assertEqual(({"omitted": 3, "limit": 1}, 4), (cut["cut"], cut["counts"]["total"]))
        self.assertEqual(["api/Estoque.cs"], [item["file"] for item in only["externalCalls"]])

    def test_stale_confere_o_trecho_da_chamada_com_o_disco(self) -> None:
        with TemporaryDirectory() as root, TemporaryDirectory() as project:
            for item in _project():
                target = Path(project) / item["path"]
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_text(item["text"], encoding="utf-8", newline="\n")
            rag.sync(root, PROJECT, _project())
            fresh = external_calls.external_calls(root, PROJECT, (), 500, project)
            (Path(project) / "api/Estoque.cs").write_text(CLIENT.replace("/estoque/saldos", "/estoque/outros"), encoding="utf-8", newline="\n")
            stale = external_calls.external_calls(root, PROJECT, (), 500, project)
        self.assertEqual({"checked": True, "files": []}, fresh["stale"])
        self.assertEqual({"checked": True, "files": ["api/Estoque.cs"]}, stale["stale"])

    def test_a_leitura_nao_grava_nada_no_indice(self) -> None:
        with TemporaryDirectory() as root:
            rag.sync(root, PROJECT, _project())
            before = dump(store.index_file(root, PROJECT))
            external_calls.external_calls(root, PROJECT)
            self.assertEqual(before, dump(store.index_file(root, PROJECT)))


if __name__ == "__main__":
    unittest.main()
