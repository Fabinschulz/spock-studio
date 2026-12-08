using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// T7, testes de API: o passo `request` do plano, executado pelo motor sob a mesma guarda de rede do navegador. Aqui: o validador,
// o executor da requisição (com um transporte de mentira que registra o que o motor mandou) e a execução inteira de um plano só
// de API, sem abrir navegador. O transporte de verdade roda contra a aplicação de exemplo no fim.
public sealed class AssessmentApiTests : IDisposable
{
    private const string Username = "ana.teste@exemplo.test";
    // Aspas e barra invertida de propósito: o valor que vai num corpo JSON precisa sair escapado.
    private const string Password = "Zx9\"secreta\\de teste";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeProbe _probe = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly FakeApiTransport _transport = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly string _projectId;

    public AssessmentApiTests()
    {
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _service = new QualityAssessmentService(workspace, new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), _secrets, _clock, _audit);
        var guard = new NetworkScopeGuard(_resolver);
        _execution = new AssessmentExecutionService(_service, _store,
            new ScenarioExecutor(_driver, guard, _store, _secrets, _clock, api: new ApiStepRunner(guard, _transport)),
            new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
    }

    public void Dispose() => _project.Dispose();

    private static PlanStep Get(string path, int status = 200, params ShapeCheck[] shape) =>
        new(StepKinds.Request, Path: path, Method: "GET", Status: status, Shape: shape.Length == 0 ? null : shape);

    private static AssessmentPlan Plan(PlanStep step, params DeclaredWrite[] writes) =>
        new(PlanContract.Version, [new PlanScenario("api", "API", [step], writes)]);

    private static PlanCheck Check(AssessmentPlan plan, ValueRedactor? secrets = null) => PlanValidator.Check(plan, secrets);

    private static IReadOnlyList<string> Codes(PlanCheck check) => [.. check.Problems.Select(problem => problem.Code)];

    // ---- o validador ----

    [Fact]
    public void Um_passo_de_api_com_status_e_forma_e_aceito_e_normalizado()
    {
        var check = Check(Plan(new PlanStep(StepKinds.Request, Path: "/api/pedidos?pagina=1", Method: "get", Status: 200,
            Shape: [new ShapeCheck("$", "array"), new ShapeCheck("0.id", "number")])));

        Assert.True(check.Accepted, string.Join("; ", check.Problems.Select(problem => $"{problem.Code} {problem.Message}")));
        Assert.Equal("GET", check.Plan!.Scenarios[0].Steps[0].Method);
        Assert.Equal(64, check.Hash!.Length);
    }

    [Fact]
    public void O_plano_que_nao_usa_api_continua_com_o_mesmo_texto_e_o_mesmo_hash()
    {
        // Os campos novos só aparecem quando existem: o hash de um plano aprovado antes da T7 não muda.
        var plan = new AssessmentPlan(PlanContract.Version, [new PlanScenario("a", "a", [new PlanStep(StepKinds.Open, Path: "/"), new PlanStep(StepKinds.ConsoleClean)], [])]);
        var json = JsonSerializer.Serialize(Check(plan).Plan, IntegrationJson.Options);

        Assert.DoesNotContain("\"auth\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"body\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"shape\"", json, StringComparison.Ordinal);
        Assert.Contains("\"status\":null", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Um_cenario_so_de_api_nao_precisa_abrir_a_pagina_mas_nao_mistura_sem_abrir()
    {
        var onlyApi = new AssessmentPlan(PlanContract.Version, [new PlanScenario("a", "a", [Get("/api/a"), Get("/api/b")])]);
        var mixedWithoutOpen = new AssessmentPlan(PlanContract.Version, [new PlanScenario("a", "a", [Get("/api/a"), new PlanStep(StepKinds.ConsoleClean)])]);
        var mixedWithOpen = new AssessmentPlan(PlanContract.Version, [new PlanScenario("a", "a", [new PlanStep(StepKinds.Open, Path: "/"), Get("/api/a")])]);

        Assert.True(Check(onlyApi).Accepted);
        Assert.Contains(PlanProblems.ApiMixed, Codes(Check(mixedWithoutOpen)));
        Assert.True(Check(mixedWithOpen).Accepted);
    }

    [Fact]
    public void Uma_requisicao_de_escrita_so_vale_se_o_cenario_a_declarou()
    {
        var post = new PlanStep(StepKinds.Request, Path: "/api/pedidos", Method: "POST", Status: 201, Body: "{\"nome\":\"x\"}");

        var undeclared = Check(Plan(post));
        var declared = Check(Plan(post, new DeclaredWrite("POST", "/api/pedidos")));
        var withQuery = Check(Plan(post with { Path = "/api/pedidos?x=1" }, new DeclaredWrite("POST", "/api/pedidos")));
        var otherPath = Check(Plan(post, new DeclaredWrite("POST", "/api/outro")));

        Assert.Contains(PlanProblems.ApiWriteNotDeclared, Codes(undeclared));
        Assert.True(declared.Accepted);
        Assert.True(withQuery.Accepted);
        Assert.Contains(PlanProblems.ApiWriteNotDeclared, Codes(otherPath));
    }

    [Theory]
    [InlineData("GET", "{\"a\":1}", PlanProblems.ApiBody)]
    [InlineData("POST", "{\"a\":", PlanProblems.ApiBody)]
    [InlineData("POST", "{\"a\":\"{{outro}}\"}", PlanProblems.ApiBody)]
    [InlineData("POST", "{\"a\":{{password}}}", PlanProblems.ApiBody)]
    [InlineData("POST", "{\"senha\":\"hunter22\"}", PlanProblems.SecretInText)]
    [InlineData("POST", "{\"login\":{\"api_token\":\"abc123\"}}", PlanProblems.SecretInText)]
    [InlineData("POST", "{\"a\":\"linha\\nquebrada\",\n\"b\":1}", PlanProblems.ApiBody)]
    public void O_corpo_precisa_ser_json_valido_sem_segredo_escrito(string method, string body, string code)
    {
        var step = new PlanStep(StepKinds.Request, Path: "/api/x", Method: method, Status: 200, Body: body);

        var check = Check(Plan(step, new DeclaredWrite("POST", "/api/x")));

        Assert.Contains(code, Codes(check));
    }

    [Fact]
    public void Os_marcadores_da_credencial_e_a_autenticacao_basica_sao_aceitos()
    {
        var login = new PlanStep(StepKinds.Request, Path: "/api/entrar", Method: "POST", Status: 200, Body: "{\"email\":\"{{username}}\",\"senha\":\"{{password}}\"}");
        var basic = new PlanStep(StepKinds.Request, Path: "/api/protegido", Method: "GET", Status: 200, Auth: ApiPlan.BasicAuth);

        Assert.True(Check(Plan(login, new DeclaredWrite("POST", "/api/entrar"))).Accepted);
        Assert.True(Check(Plan(basic)).Accepted);
        Assert.Contains(PlanProblems.ApiAuth, Codes(Check(Plan(basic with { Auth = "bearer" }))));
    }

    [Fact]
    public void A_senha_ja_informada_nao_pode_aparecer_no_corpo_nem_na_consulta()
    {
        var redactor = new ValueRedactor([Password]);
        var inBody = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "POST", Status: 200, Body: "{\"motivo\":\"" + JsonEncodedText.Encode(Password) + "\"}");
        var inQuery = Get("/api/x?q=" + Uri.EscapeDataString(Password));

        Assert.Contains(PlanProblems.SecretInText, Codes(Check(Plan(inBody, new DeclaredWrite("POST", "/api/x")), redactor)));
        Assert.Contains(PlanProblems.SecretInText, Codes(Check(Plan(inQuery), redactor)));
        Assert.Contains(PlanProblems.SecretInText, Codes(Check(Plan(Get("/api/x?token=abc")))));
    }

    [Theory]
    [InlineData("$", "array", true)]
    [InlineData("itens.0.sku", "string", true)]
    [InlineData("itens..sku", "string", false)]
    [InlineData("itens[0]", "string", false)]
    [InlineData("itens", "list", false)]
    [InlineData("", "string", false)]
    public void A_forma_usa_caminhos_simples_e_tipos_do_json(string path, string type, bool accepted)
    {
        var check = Check(Plan(Get("/api/x", 200, new ShapeCheck(path, type))));

        Assert.Equal(accepted, check.Accepted);
        if (!accepted) Assert.Contains(PlanProblems.ApiShape, Codes(check));
    }

    [Fact]
    public void Faltando_campo_ou_com_campo_de_outro_passo_o_plano_e_recusado()
    {
        var noStatus = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "GET");
        var noMethod = new PlanStep(StepKinds.Request, Path: "/api/x", Status: 200);
        var strangeField = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "GET", Status: 200, Text: "x");
        var headShape = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "HEAD", Status: 200, Shape: [new ShapeCheck("$", "object")]);
        var otherOrigin = Get("//evil.example/x");
        var badMethod = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "TRACE", Status: 200);

        Assert.Contains(PlanProblems.StepField, Codes(Check(Plan(noStatus))));
        Assert.Contains(PlanProblems.StepField, Codes(Check(Plan(noMethod))));
        Assert.Contains(PlanProblems.StepUnexpected, Codes(Check(Plan(strangeField))));
        Assert.Contains(PlanProblems.ApiShape, Codes(Check(Plan(headShape))));
        Assert.Contains(PlanProblems.PathInvalid, Codes(Check(Plan(otherOrigin))));
        Assert.Contains(PlanProblems.MethodInvalid, Codes(Check(Plan(badMethod))));
    }

    [Fact]
    public void O_plano_de_api_chega_pelo_json_do_protocolo_e_o_json_e_estrito()
    {
        const string json = """
            { "contract": "quality.plan.v1", "scenarios": [ { "id": "api", "title": "API", "writes": [ { "method": "POST", "path": "/api/entrar" } ], "steps": [
              { "kind": "request", "method": "POST", "path": "/api/entrar", "status": 200, "auth": "basic",
                "body": "{\"email\":\"{{username}}\"}", "shape": [ { "path": "token", "type": "string" } ] } ] } ] }
            """;

        var plan = JsonSerializer.Deserialize<AssessmentPlan>(json, PlanJson.Strict);
        var check = Check(plan!);

        Assert.True(check.Accepted, string.Join("; ", check.Problems.Select(problem => problem.Message)));
        Assert.Equal("token", check.Plan!.Scenarios[0].Steps[0].Shape![0].Path);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AssessmentPlan>(json.Replace("\"auth\"", "\"cookie\""), PlanJson.Strict));
    }

    // ---- o executor da requisição ----

    private ApiStepRunner Runner() => new(new NetworkScopeGuard(_resolver), _transport);

    private static NetworkScope LocalScope(params string[] others) =>
        new(true, false, ["http://localhost:3000", .. others], [], null);

    private static ApiCall Call(PlanStep step, NetworkScope? scope = null, string? body = null, AssessmentCredentials? credentials = null, params DeclaredWrite[] writes) =>
        new(scope ?? LocalScope(), new Uri("http://localhost:3000"), step, writes, TimeSpan.FromSeconds(5)) { Body = body, Credentials = credentials };

    [Fact]
    public async Task Uma_leitura_que_responde_como_esperado_passa_e_a_evidencia_nao_traz_valor_do_corpo()
    {
        _transport.Reply = _ => FakeApiTransport.Json(200, "{\"id\":1,\"nome\":\"valor-secreto-do-corpo\",\"itens\":[{\"sku\":\"A1\"}]}");
        var step = Get("/api/pedido/1", 200, new ShapeCheck("id", "number"), new ShapeCheck("nome", "string"), new ShapeCheck("itens.0.sku", "string"));

        var outcome = await Runner().RunAsync(Call(step), CancellationToken.None);

        Assert.Equal(StepStates.Done, outcome.Result.State);
        Assert.Contains("requisição: GET /api/pedido/1", outcome.Evidence, StringComparison.Ordinal);
        Assert.Contains("itens.0.sku string: ok", outcome.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain("valor-secreto-do-corpo", outcome.Evidence, StringComparison.Ordinal);
        // A conexão vai ao IP que a guarda conferiu.
        Assert.Equal(IPAddress.Loopback, _transport.Calls.Single().Address);
    }

    [Fact]
    public async Task Forma_diferente_reprova_com_o_tipo_que_veio_e_nunca_o_valor()
    {
        _transport.Reply = _ => FakeApiTransport.Json(200, "{\"id\":\"abc-123\",\"lista\":{}}");
        var step = Get("/api/x", 200, new ShapeCheck("id", "number"), new ShapeCheck("ausente", "string"));

        var outcome = await Runner().RunAsync(Call(step), CancellationToken.None);

        Assert.Equal((StepStates.Unmet, ExecutionCodes.ExpectationNotMet), (outcome.Result.State, outcome.Result.Code));
        Assert.Contains("id: esperado number, veio string", outcome.Result.Detail, StringComparison.Ordinal);
        Assert.Contains("ausente string: veio ausente", outcome.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain("abc-123", outcome.Evidence + outcome.Result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_diferente_reprova_e_corpo_que_nao_e_json_nao_confere_a_forma()
    {
        _transport.Reply = request => request.Url.AbsolutePath == "/api/texto"
            ? new ApiTransportReply(200, null, "text/plain", "nao e json"u8.ToArray(), false)
            : FakeApiTransport.Json(404, "{}");

        var wrongStatus = await Runner().RunAsync(Call(Get("/api/x")), CancellationToken.None);
        var notJson = await Runner().RunAsync(Call(Get("/api/texto", 200, new ShapeCheck("$", "object"))), CancellationToken.None);

        Assert.Equal(StepStates.Unmet, wrongStatus.Result.State);
        Assert.Contains("respondeu 404", wrongStatus.Result.Detail, StringComparison.Ordinal);
        Assert.Equal(StepStates.Unmet, notJson.Result.State);
        Assert.Contains(ApiShape.NotJson, notJson.Result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Corpo_acima_do_limite_nao_e_aprovado_sem_conferir_a_forma()
    {
        _transport.Reply = _ => FakeApiTransport.Json(200, "[1,2,3", truncated: true);

        var outcome = await Runner().RunAsync(Call(Get("/api/x", 200, new ShapeCheck("$", "array"))), CancellationToken.None);

        Assert.Equal(StepStates.Unmet, outcome.Result.State);
        Assert.Contains("passa do limite", outcome.Result.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Escrita_nao_declarada_e_barrada_antes_de_sair()
    {
        var step = new PlanStep(StepKinds.Request, Path: "/api/apagar", Method: "DELETE", Status: 200);

        var undeclared = await Runner().RunAsync(Call(step), CancellationToken.None);
        var otherPath = await Runner().RunAsync(Call(step, writes: [new DeclaredWrite("DELETE", "/api/outro")]), CancellationToken.None);

        Assert.Equal((StepStates.Unmet, ExecutionCodes.UndeclaredWrite), (undeclared.Result.State, undeclared.Result.Code));
        Assert.Equal(ExecutionCodes.UndeclaredWrite, otherPath.Result.Code);
        Assert.Empty(_transport.Calls);
    }

    [Fact]
    public async Task Escrita_declarada_sai_com_o_corpo_com_a_credencial_escapada_e_a_autenticacao_basica()
    {
        var step = new PlanStep(StepKinds.Request, Path: "/api/entrar?x=1", Method: "POST", Status: 200, Auth: ApiPlan.BasicAuth, Body: "{\"senha\":\"{{password}}\"}");
        var body = "{\"senha\":\"" + JsonEncodedText.Encode(Password) + "\"}";

        var outcome = await Runner().RunAsync(Call(step, body: body, credentials: new AssessmentCredentials(Username, Password), writes: [new DeclaredWrite("POST", "/api/entrar")]), CancellationToken.None);

        Assert.Equal(StepStates.Done, outcome.Result.State);
        var call = _transport.Calls.Single();
        Assert.Equal("POST", call.Method);
        Assert.Equal("/api/entrar", call.Url.AbsolutePath);
        Assert.Equal(Password, JsonDocument.Parse(call.Body!).RootElement.GetProperty("senha").GetString());
        Assert.Equal((Username, Password), call.Basic);
        Assert.DoesNotContain(Password, outcome.Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_redirecionamento_de_leitura_dentro_da_origem_e_seguido_e_conferido_a_cada_salto()
    {
        _transport.Reply = request => request.Url.AbsolutePath == "/api/vai" ? FakeApiTransport.Json(302, "", "/api/pedidos") : FakeApiTransport.Json(200, "[]");

        var outcome = await Runner().RunAsync(Call(Get("/api/vai", 200, new ShapeCheck("$", "array"))), CancellationToken.None);

        Assert.Equal(StepStates.Done, outcome.Result.State);
        Assert.Equal(["/api/vai", "/api/pedidos"], _transport.Calls.Select(call => call.Url.AbsolutePath));
        Assert.Contains("redirecionamentos seguidos: 1", outcome.Evidence, StringComparison.Ordinal);
        Assert.Equal(2, _resolver.Calls.Count);
    }

    [Fact]
    public async Task Redirecionamento_para_metadados_de_nuvem_bloqueia_sem_seguir()
    {
        _transport.Reply = _ => FakeApiTransport.Json(302, "", "http://169.254.169.254/latest/meta-data/");

        var outcome = await Runner().RunAsync(Call(Get("/api/metadados")), CancellationToken.None);
        // Nem listada a origem dos metadados passa: a classe do endereço é proibida antes da lista.
        var listed = await Runner().RunAsync(Call(Get("/api/metadados"), LocalScope("http://169.254.169.254:80")), CancellationToken.None);

        Assert.Equal((StepStates.Blocked, NetworkDenials.Origin), (outcome.Result.State, outcome.Result.Code));
        Assert.Equal((StepStates.Blocked, NetworkDenials.Metadata), (listed.Result.State, listed.Result.Code));
        Assert.Equal(2, _transport.Calls.Count);
    }

    [Fact]
    public async Task Redirecionamento_para_outra_origem_permitida_nao_e_seguido_para_a_credencial_nao_ir_junto()
    {
        _resolver.Hosts["login.exemplo.test"] = [IPAddress.Loopback];
        _transport.Reply = _ => FakeApiTransport.Json(302, "", "http://login.exemplo.test:4000/entrar");
        var step = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "GET", Status: 200, Auth: ApiPlan.BasicAuth);

        var outcome = await Runner().RunAsync(Call(step, LocalScope("http://login.exemplo.test:4000"), credentials: new AssessmentCredentials(Username, Password)), CancellationToken.None);

        Assert.Equal(StepStates.Unmet, outcome.Result.State);
        Assert.Contains("outra origem", outcome.Result.Detail, StringComparison.Ordinal);
        Assert.Single(_transport.Calls);
    }

    [Fact]
    public async Task Redirecionamento_para_origem_fora_da_lista_bloqueia()
    {
        _resolver.Hosts["fora.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];
        _transport.Reply = _ => FakeApiTransport.Json(302, "", "https://fora.exemplo.test/x");

        var outcome = await Runner().RunAsync(Call(Get("/api/x")), CancellationToken.None);

        Assert.Equal((StepStates.Blocked, NetworkDenials.Origin), (outcome.Result.State, outcome.Result.Code));
    }

    [Fact]
    public async Task Redirecionamento_sem_fim_para_no_limite_de_saltos()
    {
        _transport.Reply = _ => FakeApiTransport.Json(302, "", "/api/vai");

        var outcome = await Runner().RunAsync(Call(Get("/api/vai")), CancellationToken.None);

        Assert.Equal(StepStates.Unmet, outcome.Result.State);
        Assert.Equal(ApiStepRunner.MaxRedirects + 1, _transport.Calls.Count);
    }

    [Fact]
    public async Task Uma_resposta_3xx_de_escrita_nao_e_seguida()
    {
        _transport.Reply = _ => FakeApiTransport.Json(307, "", "/api/outro");
        var step = new PlanStep(StepKinds.Request, Path: "/api/x", Method: "PUT", Status: 307);

        var outcome = await Runner().RunAsync(Call(step, writes: [new DeclaredWrite("PUT", "/api/x")]), CancellationToken.None);

        Assert.Equal(StepStates.Done, outcome.Result.State);
        Assert.Single(_transport.Calls);
    }

    [Fact]
    public async Task O_nome_que_passou_a_apontar_para_outro_endereco_e_barrado_antes_de_conectar()
    {
        var pinned = new NetworkScope(true, false, ["http://localhost:3000"], [], [new PinnedHost("localhost", ["127.0.0.1"], false)]);
        _resolver.Hosts["localhost"] = [IPAddress.Parse("93.184.216.34")];

        var outcome = await Runner().RunAsync(Call(Get("/api/x"), pinned), CancellationToken.None);

        Assert.Equal((StepStates.Blocked, NetworkDenials.AddressChanged), (outcome.Result.State, outcome.Result.Code));
        Assert.Empty(_transport.Calls);
    }

    [Theory]
    [InlineData(ApiTransportFailures.Timeout, StepStates.Unmet, ExecutionCodes.ApiTimeout)]
    [InlineData(ApiTransportFailures.Tls, StepStates.Blocked, ExecutionCodes.ApiTls)]
    [InlineData(ApiTransportFailures.Refused, StepStates.Blocked, ExecutionCodes.ApiUnreachable)]
    [InlineData(ApiTransportFailures.Failed, StepStates.Blocked, ExecutionCodes.ApiUnreachable)]
    public async Task Falha_de_conexao_vira_estado_e_codigo_fechados(string failure, string state, string code)
    {
        _transport.Reply = _ => throw new ApiTransportException(failure);

        var outcome = await Runner().RunAsync(Call(Get("/api/x")), CancellationToken.None);

        Assert.Equal((state, code), (outcome.Result.State, outcome.Result.Code));
    }

    // ---- a execução de um plano só de API ----

    private async Task<string> NewAssessment(EnvironmentInput? input = null) =>
        (await _service.CreateAsync(_projectId, input ?? new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;

    private async Task<(string Id, ExecutionRecord Record)> RunPlan(string json, EnvironmentInput? input = null, bool credentials = true, params string[] confirmed)
    {
        var id = await NewAssessment(input);
        if (credentials) _service.SetCredentials(_projectId, id, Username, Password);
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(json));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where} {problem.Message}")));
        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, confirmed);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return (id, _execution.GetExecution(_projectId, id)!);
    }

    private const string ApiOnly = """
        { "contract": "quality.plan.v1", "scenarios": [
          { "id": "lista", "title": "A lista de pedidos responde", "steps": [
            { "kind": "request", "method": "GET", "path": "/api/pedidos", "status": 200, "shape": [ { "path": "$", "type": "array" } ] } ] },
          { "id": "errado", "title": "A forma nao bate", "steps": [
            { "kind": "request", "method": "GET", "path": "/api/pedido/1", "status": 200, "shape": [ { "path": "id", "type": "string" } ] } ] },
          { "id": "entrar", "title": "Entrar pela API", "writes": [ { "method": "POST", "path": "/api/entrar" } ], "steps": [
            { "kind": "request", "method": "POST", "path": "/api/entrar", "status": 200, "body": "{\"email\":\"{{username}}\",\"senha\":\"{{password}}\"}",
              "shape": [ { "path": "token", "type": "string" } ] },
            { "kind": "request", "method": "GET", "path": "/api/protegido", "status": 200, "auth": "basic" } ] } ] }
        """;

    [Fact]
    public async Task Um_plano_so_de_api_roda_sem_abrir_navegador_e_cada_cenario_ganha_a_nota_do_juiz()
    {
        _driver.Status = new BrowserAvailability(false, "sem navegador");
        _transport.Reply = request => (request.Method, request.Url.AbsolutePath) switch
        {
            ("GET", "/api/pedidos") => FakeApiTransport.Json(200, "[\"Pedido 1\"]"),
            ("GET", "/api/pedido/1") => FakeApiTransport.Json(200, "{\"id\":1}"),
            ("POST", "/api/entrar") => FakeApiTransport.Json(200, "{\"token\":\"abc\"}"),
            _ => FakeApiTransport.Json(401, "{}")
        };

        var (_, record) = await RunPlan(ApiOnly);

        Assert.Equal(ExecutionStates.Finished, record.State);
        Assert.Equal(0, _driver.Opened);
        string State(string id) => record.Scenarios.Single(scenario => scenario.ScenarioId == id).State;
        Assert.Equal(ScenarioStates.Passed, State("lista"));
        Assert.Equal(ScenarioStates.Failed, State("errado"));
        // O POST passou; o GET protegido respondeu 401 no roteiro de mentira, e o cenário reprova no segundo passo.
        Assert.Equal(ScenarioStates.Failed, State("entrar"));
        Assert.Equal([StepStates.Done, StepStates.Unmet], record.Scenarios.Single(scenario => scenario.ScenarioId == "entrar").Steps.Select(step => step.State));
        Assert.All(record.Scenarios.Where(scenario => scenario.State == ScenarioStates.Passed), scenario =>
            Assert.Equal("api", Assert.Single(scenario.Evidence).Kind));
    }

    [Fact]
    public async Task A_evidencia_da_api_fica_no_disco_com_hash_e_a_senha_nao_aparece_em_arquivo_nenhum()
    {
        // O servidor devolve a senha no corpo: a evidência guarda só tipos, e a senha não chega ao disco por nenhum caminho.
        _transport.Reply = request => request.Url.AbsolutePath == "/api/eco"
            ? FakeApiTransport.Json(200, JsonSerializer.Serialize(new { eco = Password }))
            : FakeApiTransport.Json(200, "{\"token\":\"abc\"}");
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [ { "id": "eco", "title": "Eco", "writes": [ { "method": "POST", "path": "/api/entrar" } ], "steps": [
              { "kind": "request", "method": "POST", "path": "/api/entrar", "status": 200, "auth": "basic", "body": "{\"senha\":\"{{password}}\"}" },
              { "kind": "request", "method": "GET", "path": "/api/eco", "status": 200, "shape": [ { "path": "eco", "type": "string" } ] } ] } ] }
            """;

        var (id, record) = await RunPlan(plan);

        var scenario = Assert.Single(record.Scenarios);
        Assert.Equal(ScenarioStates.Passed, scenario.State);
        Assert.Equal(2, scenario.Evidence.Count);
        Assert.All(scenario.Evidence, evidence => Assert.True(_store.VerifyEvidence(_projectId, id, evidence)));
        var everything = string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText))
            + JsonSerializer.Serialize(record) + string.Join("\n", _audit.Entries.Select(entry => entry.Detail));
        Assert.DoesNotContain(Password, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(JsonEncodedText.Encode(Password).ToString(), everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{Username}:{Password}")), everything, StringComparison.Ordinal);
        Assert.False(_secrets.Status(id).Provided);
        var report = _store.FindReport(_projectId, id)!;
        Assert.Contains("chamar a API POST /api/entrar", report, StringComparison.Ordinal);
        Assert.DoesNotContain(Password, report, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_a_credencial_o_passo_que_a_usa_bloqueia_e_a_requisicao_nao_sai()
    {
        var (_, record) = await RunPlan(ApiOnly, credentials: false);

        var scenario = record.Scenarios.Single(item => item.ScenarioId == "entrar");
        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.CredentialsMissing), (scenario.State, scenario.Code));
        Assert.DoesNotContain(_transport.Calls, call => call.Url.AbsolutePath == "/api/entrar");
    }

    [Fact]
    public async Task Fora_do_ambiente_local_o_cenario_que_escreve_so_roda_confirmado()
    {
        _resolver.Hosts["app.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];
        var input = new EnvironmentInput(EnvironmentKinds.Staging, "https://app.exemplo.test", [], [], false);

        var (_, refused) = await RunPlan(ApiOnly, input);
        var postsBefore = _transport.Calls.Count(call => call.Method == "POST");
        var (_, confirmed) = await RunPlan(ApiOnly, input, true, "entrar");

        var blocked = refused.Scenarios.Single(item => item.ScenarioId == "entrar");
        Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.WriteNotConfirmed), (blocked.State, blocked.Code));
        Assert.Equal(0, postsBefore);
        Assert.Equal(1, _transport.Calls.Count(call => call.Method == "POST"));
        Assert.NotEqual(ScenarioStates.Blocked, confirmed.Scenarios.Single(item => item.ScenarioId == "entrar").State);
        // A conexão da API vai ao IP público que a guarda conferiu para o nome.
        Assert.All(_transport.Calls, call => Assert.Equal(IPAddress.Parse("93.184.216.34"), call.Address));
    }

    [Fact]
    public async Task Um_cenario_que_mistura_pagina_e_api_abre_o_navegador_so_quando_precisa()
    {
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "so-api", "title": "So API", "steps": [ { "kind": "request", "method": "GET", "path": "/api/pedidos", "status": 200 } ] },
              { "id": "mista", "title": "Pagina e API", "steps": [
                { "kind": "open", "path": "/" },
                { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } },
                { "kind": "request", "method": "GET", "path": "/api/pedidos", "status": 200 } ] } ] }
            """;

        var (_, record) = await RunPlan(plan);

        Assert.All(record.Scenarios, scenario => Assert.Equal(ScenarioStates.Passed, scenario.State));
        // Só a página do cenário misto existe: o de API não criou contexto de navegador.
        Assert.Equal(1, _driver.Pages.Count);
        Assert.Equal(1, _driver.Opened);
    }

    [Fact]
    public async Task Sem_o_cliente_de_api_o_cenario_fica_bloqueado_e_nao_abre_nada()
    {
        var guard = new NetworkScopeGuard(_resolver);
        var withoutApi = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(_driver, guard, _store, _secrets, _clock),
            new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
        var id = await NewAssessment();
        var plan = withoutApi.SetPlan(_projectId, id, JsonNode.Parse(ApiOnly)).Stored!;

        var run = withoutApi.Start(_projectId, id, plan.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));

        var record = withoutApi.GetExecution(_projectId, id)!;
        Assert.All(record.Scenarios, scenario => Assert.Equal((ScenarioStates.Blocked, ExecutionCodes.ApiUnavailable), (scenario.State, scenario.Code)));
        Assert.Empty(_transport.Calls);
    }

    // ---- o transporte de verdade, contra a aplicação de exemplo ----

    [Fact]
    public async Task O_transporte_de_verdade_fala_com_a_aplicacao_de_exemplo_sob_a_mesma_guarda()
    {
        const string email = "ana.teste@exemplo.test";
        const string password = "Zx9-senha/secreta&de teste";
        using var app = new SampleApp(email, password);
        var guard = new NetworkScopeGuard(_resolver);
        var executor = new ScenarioExecutor(new FakeBrowserDriver { Status = new BrowserAvailability(false, "sem navegador") }, guard, _store, _secrets, _clock,
            api: new ApiStepRunner(guard, new HttpApiTransport()));
        var real = new AssessmentExecutionService(_service, _store, executor, new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, app.BaseUrl, [], [], false), CancellationToken.None)).Assessment.Id;
        _service.SetCredentials(_projectId, id, email, password);
        const string plan = """
            { "contract": "quality.plan.v1", "scenarios": [
              { "id": "lista", "title": "Lista", "steps": [ { "kind": "request", "method": "GET", "path": "/api/pedidos", "status": 200, "shape": [ { "path": "$", "type": "array" }, { "path": "1", "type": "string" } ] } ] },
              { "id": "detalhe", "title": "Detalhe", "steps": [ { "kind": "request", "method": "GET", "path": "/api/pedido/1", "status": 200,
                "shape": [ { "path": "id", "type": "number" }, { "path": "itens.0.sku", "type": "string" }, { "path": "cancelado", "type": "boolean" }, { "path": "obs", "type": "null" } ] } ] },
              { "id": "forma", "title": "Forma errada", "steps": [ { "kind": "request", "method": "GET", "path": "/api/pedido/1", "status": 200, "shape": [ { "path": "id", "type": "string" } ] } ] },
              { "id": "status", "title": "Status errado", "steps": [ { "kind": "request", "method": "GET", "path": "/api/nao-existe", "status": 200 } ] },
              { "id": "basica", "title": "Autenticacao basica", "steps": [
                { "kind": "request", "method": "GET", "path": "/api/protegido", "status": 200, "auth": "basic", "shape": [ { "path": "ok", "type": "boolean" } ] },
                { "kind": "request", "method": "GET", "path": "/api/protegido", "status": 401 } ] },
              { "id": "entrar", "title": "Entrar por corpo JSON", "writes": [ { "method": "POST", "path": "/api/entrar" } ], "steps": [
                { "kind": "request", "method": "POST", "path": "/api/entrar", "status": 200, "body": "{\"email\":\"{{username}}\",\"senha\":\"{{password}}\"}",
                  "shape": [ { "path": "token", "type": "string" }, { "path": "usuario.id", "type": "number" } ] } ] },
              { "id": "vai", "title": "Redireciona na mesma origem", "steps": [ { "kind": "request", "method": "GET", "path": "/api/vai", "status": 200, "shape": [ { "path": "$", "type": "array" } ] } ] },
              { "id": "metadados", "title": "Redireciona para metadados", "steps": [ { "kind": "request", "method": "GET", "path": "/api/metadados", "status": 200 } ] },
              { "id": "eco", "title": "Servidor que repete a senha", "steps": [ { "kind": "request", "method": "GET", "path": "/api/eco", "status": 200, "shape": [ { "path": "eco", "type": "string" } ] } ] } ] }
            """;
        var submission = real.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => $"{problem.Code} {problem.Where} {problem.Message}")));

        var run = real.Start(_projectId, id, submission.Stored!.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(60));
        var record = real.GetExecution(_projectId, id)!;

        string State(string scenario) => record.Scenarios.Single(item => item.ScenarioId == scenario).State;
        var summary = string.Join("; ", record.Scenarios.Select(item => $"{item.ScenarioId}={item.State}/{item.Code} [{string.Join(",", item.Steps.Select(step => $"{step.State}:{step.Detail}"))}]"));
        Assert.True(record.State == ExecutionStates.Finished, $"{record.State} {record.Code}: {summary}");
        foreach (var passed in new[] { "lista", "detalhe", "basica", "entrar", "vai", "eco" }) Assert.True(State(passed) == ScenarioStates.Passed, summary);
        foreach (var failed in new[] { "forma", "status" }) Assert.True(State(failed) == ScenarioStates.Failed, summary);
        Assert.True((State("metadados"), record.Scenarios.Single(item => item.ScenarioId == "metadados").Code) == (ScenarioStates.Blocked, NetworkDenials.Origin), summary);

        // A requisição para metadados nunca saiu: a aplicação de exemplo recebeu só o pedido original e nenhum outro.
        Assert.Contains("GET /api/metadados", app.Seen);
        Assert.DoesNotContain(app.Seen, seen => seen.Contains("169.254", StringComparison.Ordinal));
        Assert.Equal(2, app.Seen.Count(seen => seen == "GET /api/pedidos"));

        var everything = string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories).Select(File.ReadAllText))
            + JsonSerializer.Serialize(record) + string.Join("\n", _audit.Entries.Select(entry => entry.Detail));
        Assert.DoesNotContain(password, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Uri.EscapeDataString(password), everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{email}:{password}")), everything, StringComparison.Ordinal);
    }
}
