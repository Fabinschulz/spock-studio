using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// run.usage: tokens por projeto e por modelo, lidos só do diário. costUsd é estimativa local (ModelPrices).
public class RunUsageTests : IDisposable
{
    private static readonly DateTimeOffset Base = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);
    private const string Mini = "gpt-4o-mini";
    private const string Sonnet = "claude-sonnet-5-5";

    private readonly TempProject _one = TempProject.Dotnet();
    private readonly TempProject _two = TempProject.Dotnet();
    private readonly FileRunStore _store;
    private readonly EngineSession _session;

    public string One { get; }
    public string Two { get; }

    public RunUsageTests()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
        One = workspace.Authorize(_one.Root).Project!.ProjectId;
        Two = workspace.Authorize(_two.Root).Project!.ProjectId;
        _store = new FileRunStore(_one.DataDir);
        var tracker = new RunTracker();
        _session = new EngineSession("test", workspace: workspace, tracker: tracker,
            runs: new RunQueries(tracker, _store, new RunCatalog(_store, workspace, tracker)));
    }

    public void Dispose()
    {
        _one.Dispose();
        _two.Dispose();
    }

    private JsonObject Call(JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "run.usage", ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Usage(JsonObject? parameters = null) => Call(parameters ?? new JsonObject())["result"]!.AsObject();

    private static string ErrorCode(JsonObject response) => response["error"]!["code"]!.GetValue<string>();

    private void Save(string projectId, string runId, int minutes, Action<JournalModelUsage>? usage, string kind = RunKinds.Workflow, Action<RunJournal>? shape = null)
    {
        var journal = new RunJournal
        {
            RunId = runId,
            ProjectId = projectId,
            Kind = kind,
            State = RunStates.Completed,
            StartedAt = Base.AddMinutes(minutes),
            FinishedAt = Base.AddMinutes(minutes).AddSeconds(30)
        };
        if (usage is not null)
        {
            journal.ModelUsage = new JournalModelUsage();
            usage(journal.ModelUsage);
        }
        shape?.Invoke(journal);
        _store.SaveJournal(journal);
    }

    private static Action<JournalModelUsage> Calls(string purpose, string model, int calls, int input, int output) =>
        usage => usage.Add(purpose, model, calls, input, output);

    private static JsonObject ModelOf(JsonArray byModel, string? model) =>
        byModel.Select(node => node!.AsObject()).Single(item => item["model"]?.GetValue<string>() == model);

    [Fact]
    public void Um_projeto_soma_as_execucoes_e_abre_o_uso_por_modelo_com_o_provedor_e_as_finalidades()
    {
        Save(One, "run-a", 1, usage =>
        {
            usage.Add(ModelPurposes.Workflow, Mini, 2, 700, 200);
            usage.Add(ModelPurposes.Judge, Sonnet, 1, 300, 50);
        });
        Save(One, "run-b", 2, Calls(ModelPurposes.Assistant, Mini, 1, 100, 40), RunKinds.Assistant);

        var result = Usage(new JsonObject { ["projectId"] = One });

        var totals = result["totals"]!;
        Assert.Equal(2, totals["runs"]!.GetValue<int>());
        Assert.Equal(4, totals["calls"]!.GetValue<int>());
        Assert.Equal(1100, totals["inputTokens"]!.GetValue<int>());
        Assert.Equal(290, totals["outputTokens"]!.GetValue<int>());
        Assert.Equal(0, totals["runsWithoutBreakdown"]!.GetValue<int>());

        var byModel = result["byModel"]!.AsArray();
        var mini = ModelOf(byModel, Mini);
        Assert.Equal("openai", mini["provider"]!.GetValue<string>());
        Assert.Equal(["assistant", "workflow"], mini["purposes"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Equal((3, 800, 240), (mini["calls"]!.GetValue<int>(), mini["inputTokens"]!.GetValue<int>(), mini["outputTokens"]!.GetValue<int>()));
        var sonnet = ModelOf(byModel, Sonnet);
        Assert.Equal("anthropic", sonnet["provider"]!.GetValue<string>());
        Assert.Equal(["judge"], sonnet["purposes"]!.AsArray().Select(item => item!.GetValue<string>()));

        // O que mais gastou vem primeiro; costUsd soma a estimativa local dos modelos com preço.
        Assert.Equal([Mini, Sonnet], byModel.Select(item => item!["model"]!.GetValue<string>()));
        var expectedCost = ModelPrices.EstimateUsd(Mini, 800, 240) + ModelPrices.EstimateUsd(Sonnet, 300, 50);
        Assert.Equal(expectedCost, result["costUsd"]!.GetValue<double>());
        Assert.Equal(ModelPrices.EstimateUsd(Mini, 800, 240), mini["costUsd"]!.GetValue<double>());

        var project = result["byProject"]!.AsArray().Single()!;
        Assert.Equal(One, project["projectId"]!.GetValue<string>());
        Assert.Equal(Path.GetFileName(_one.Root), project["projectName"]!.GetValue<string>());
        Assert.Equal(2, project["runs"]!.GetValue<int>());
        Assert.Equal(2, project["byModel"]!.AsArray().Count);
    }

    [Fact]
    public void Varios_projetos_aparecem_do_que_mais_gastou_ao_que_menos_e_o_total_e_a_soma_deles()
    {
        Save(One, "run-a", 1, Calls(ModelPurposes.Workflow, Mini, 1, 100, 20));
        Save(Two, "run-b", 2, Calls(ModelPurposes.Workflow, Mini, 3, 900, 300));
        Save(Two, "run-c", 3, Calls(ModelPurposes.Workflow, Sonnet, 1, 400, 100));

        var result = Usage();

        Assert.Equal([Two, One], result["byProject"]!.AsArray().Select(item => item!["projectId"]!.GetValue<string>()));
        var totals = result["totals"]!;
        Assert.Equal(3, totals["runs"]!.GetValue<int>());
        Assert.Equal(5, totals["calls"]!.GetValue<int>());
        Assert.Equal(1400, totals["inputTokens"]!.GetValue<int>());
        Assert.Equal(420, totals["outputTokens"]!.GetValue<int>());
        Assert.Equal(1000, ModelOf(result["byModel"]!.AsArray(), Mini)["inputTokens"]!.GetValue<int>());
    }

    [Fact]
    public void So_entram_projetos_autorizados_e_um_projeto_nao_autorizado_e_recusado()
    {
        Save(One, "run-a", 1, Calls(ModelPurposes.Workflow, Mini, 1, 100, 20));
        Save("p-esquecido0001", "run-x", 2, Calls(ModelPurposes.Workflow, Mini, 9, 9000, 9000));

        var result = Usage();

        Assert.Equal(1, result["totals"]!["runs"]!.GetValue<int>());
        Assert.Equal(100, result["totals"]!["inputTokens"]!.GetValue<int>());
        Assert.Equal([One], result["byProject"]!.AsArray().Select(item => item!["projectId"]!.GetValue<string>()));

        Assert.Equal("PROJECT_NOT_AUTHORIZED", ErrorCode(Call(new JsonObject { ["projectId"] = "p-esquecido0001" })));
    }

    [Fact]
    public void O_periodo_filtra_pelo_inicio_da_execucao_com_os_dois_extremos_incluidos()
    {
        Save(One, "run-1", 10, Calls(ModelPurposes.Workflow, Mini, 1, 10, 1));
        Save(One, "run-2", 20, Calls(ModelPurposes.Workflow, Mini, 1, 20, 2));
        Save(One, "run-3", 30, Calls(ModelPurposes.Workflow, Mini, 1, 30, 3));

        int Input(JsonObject parameters) => Usage(parameters)["totals"]!["inputTokens"]!.GetValue<int>();

        Assert.Equal(60, Input(new JsonObject()));
        Assert.Equal(50, Input(new JsonObject { ["from"] = Base.AddMinutes(20).ToString("O") }));
        Assert.Equal(30, Input(new JsonObject { ["to"] = Base.AddMinutes(20).ToString("O") }));
        Assert.Equal(20, Input(new JsonObject { ["from"] = Base.AddMinutes(20).ToString("O"), ["to"] = Base.AddMinutes(20).ToString("O") }));
        Assert.Equal(0, Input(new JsonObject { ["from"] = Base.AddDays(1).ToString("O") }));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["from"] = "ontem" })));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["to"] = "amanha" })));
    }

    [Fact]
    public void O_tipo_filtra_e_um_tipo_desconhecido_e_recusado()
    {
        Save(One, "run-a", 1, Calls(ModelPurposes.Workflow, Mini, 1, 100, 10), RunKinds.Workflow);
        Save(One, "run-b", 2, Calls(ModelPurposes.Assistant, Mini, 1, 50, 5), RunKinds.Assistant);

        var assistant = Usage(new JsonObject { ["kinds"] = new JsonArray(RunKinds.Assistant) });

        Assert.Equal(50, assistant["totals"]!["inputTokens"]!.GetValue<int>());
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["kinds"] = new JsonArray("outro") })));
    }

    [Fact]
    public void Execucao_sem_uso_de_modelo_ou_sem_nenhuma_chamada_nao_entra()
    {
        Save(One, "run-apply", 1, null, RunKinds.Apply);
        Save(One, "run-vazio", 2, usage => { }, RunKinds.Workflow);
        Save(One, "run-real", 3, Calls(ModelPurposes.Workflow, Mini, 1, 100, 10));

        var result = Usage();

        Assert.Equal(1, result["totals"]!["runs"]!.GetValue<int>());
        Assert.Single(result["byProject"]!.AsArray());
    }

    [Fact]
    public void Diario_antigo_sem_linhas_entra_num_grupo_proprio_sem_modelo_inventado()
    {
        Save(One, "run-novo", 1, Calls(ModelPurposes.Workflow, Mini, 1, 100, 10));
        Save(One, "run-antigo", 2, usage => { usage.Calls = 4; usage.InputTokens = 5000; usage.OutputTokens = 900; });

        var result = Usage();

        var totals = result["totals"]!;
        Assert.Equal(1, totals["runsWithoutBreakdown"]!.GetValue<int>());
        Assert.Equal(5, totals["calls"]!.GetValue<int>());
        Assert.Equal(5100, totals["inputTokens"]!.GetValue<int>());

        var byModel = result["byModel"]!.AsArray();
        Assert.Equal([Mini, null], byModel.Select(item => item!["model"]?.GetValue<string>()));
        var unknown = byModel[1]!.AsObject();
        Assert.Null(unknown["provider"]);
        Assert.Empty(unknown["purposes"]!.AsArray());
        Assert.Equal((4, 5000, 900), (unknown["calls"]!.GetValue<int>(), unknown["inputTokens"]!.GetValue<int>(), unknown["outputTokens"]!.GetValue<int>()));
        Assert.Equal(2, result["byProject"]![0]!["byModel"]!.AsArray().Count);
    }

    [Fact]
    public void O_diario_gravado_antes_das_linhas_le_sem_erro_e_o_novo_sobrevive_ao_disco()
    {
        Save(One, "run-novo", 1, Calls(ModelPurposes.Workflow, Mini, 2, 100, 10));

        var loaded = _store.LoadJournal(One, "run-novo")!.ModelUsage!;
        Assert.Equal(("openai", Mini, 2), (loaded.Lines.Single().Provider, loaded.Lines.Single().Model, loaded.Lines.Single().Calls));

        var old = System.Text.Json.JsonSerializer.Deserialize<JournalModelUsage>(
            """{"calls":3,"inputTokens":10,"outputTokens":5}""", JournalJson.Options)!;
        Assert.Empty(old.Lines);
        Assert.Null(old.SharedGroup);
        Assert.Equal(3, old.Calls);
    }

    [Fact]
    public void Pergunta_ao_portfolio_aparece_inteira_em_cada_projeto_mas_o_total_a_conta_uma_vez()
    {
        Save(One, "ask-1", 1, usage => { usage.SharedGroup = "ask-grupo"; usage.Add(ModelPurposes.Assistant, Mini, 1, 1000, 200); }, RunKinds.Assistant);
        Save(Two, "ask-2", 1, usage => { usage.SharedGroup = "ask-grupo"; usage.Add(ModelPurposes.Assistant, Mini, 1, 1000, 200); }, RunKinds.Assistant);
        Save(Two, "run-c", 2, Calls(ModelPurposes.Workflow, Mini, 1, 100, 10));

        var result = Usage();

        var totals = result["totals"]!;
        Assert.Equal(2, totals["runs"]!.GetValue<int>());
        Assert.Equal(2, totals["calls"]!.GetValue<int>());
        Assert.Equal(1100, totals["inputTokens"]!.GetValue<int>());
        Assert.Equal(1100, ModelOf(result["byModel"]!.AsArray(), Mini)["inputTokens"]!.GetValue<int>());

        var projects = result["byProject"]!.AsArray().ToDictionary(item => item!["projectId"]!.GetValue<string>(), item => item!.AsObject());
        Assert.Equal((1, 1, 1000), (projects[One]["runs"]!.GetValue<int>(), projects[One]["sharedRuns"]!.GetValue<int>(), projects[One]["inputTokens"]!.GetValue<int>()));
        Assert.Equal((2, 1, 1100), (projects[Two]["runs"]!.GetValue<int>(), projects[Two]["sharedRuns"]!.GetValue<int>(), projects[Two]["inputTokens"]!.GetValue<int>()));

        // Olhando um projeto só, a pergunta é dele inteira.
        Assert.Equal(1000, Usage(new JsonObject { ["projectId"] = One })["totals"]!["inputTokens"]!.GetValue<int>());
    }

    [Fact]
    public void O_juiz_ja_esta_no_uso_do_fluxo_e_o_resumo_dele_nao_e_somado_de_novo()
    {
        Save(One, "run-a", 1, usage =>
        {
            usage.Add(ModelPurposes.Workflow, Mini, 2, 600, 150);
            usage.Add(ModelPurposes.Judge, Sonnet, 1, 400, 80);
        }, shape: journal => journal.Judgment = new JournalJudgment { Model = Sonnet, InputTokens = 400, OutputTokens = 80 });

        var totals = Usage()["totals"]!;

        Assert.Equal(3, totals["calls"]!.GetValue<int>());
        Assert.Equal(1000, totals["inputTokens"]!.GetValue<int>());
        Assert.Equal(230, totals["outputTokens"]!.GetValue<int>());
    }

    [Fact]
    public void Fixture_de_contrato_do_uso()
    {
        Save(One, "run-1", 1, usage =>
        {
            usage.Add(ModelPurposes.Workflow, Mini, 2, 700, 200);
            usage.Add(ModelPurposes.Judge, Sonnet, 1, 300, 50);
        });
        Save(One, "run-2", 2, usage => { usage.SharedGroup = "ask-1"; usage.Add(ModelPurposes.Assistant, Mini, 1, 1000, 200); }, RunKinds.Assistant);
        Save(Two, "run-3", 3, usage => { usage.SharedGroup = "ask-1"; usage.Add(ModelPurposes.Assistant, Mini, 1, 1000, 200); }, RunKinds.Assistant);
        Save(Two, "run-4", 4, usage => { usage.Calls = 4; usage.InputTokens = 5000; usage.OutputTokens = 900; });

        Golden("run-usage.json", Call(new JsonObject())["result"]!);
    }

    private void Golden(string file, JsonNode result)
    {
        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        text = text.Replace(One, "p-000000000001").Replace(Two, "p-000000000002");
        text = Regex.Replace(text, "\"projectName\": \"[^\"]*\"", "\"projectName\": \"app\"");

        var path = ContractFiles.Path_("fixtures", "runs", file);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{file}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
