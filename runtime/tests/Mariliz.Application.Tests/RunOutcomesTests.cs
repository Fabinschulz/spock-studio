using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// run.outcomes: quantas execuções terminaram de cada jeito por dia (ou semana), lidas só do diário. Só conta; taxa e nota não existem aqui.
public class RunOutcomesTests : IDisposable
{
    private readonly TempProject _one = TempProject.Dotnet();
    private readonly TempProject _two = TempProject.Dotnet();
    private readonly FileRunStore _store;
    private readonly EngineSession _session;
    private int _next;

    public string One { get; }
    public string Two { get; }

    public RunOutcomesTests()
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
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "run.outcomes", ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Outcomes(JsonObject? parameters = null) => Call(parameters ?? new JsonObject())["result"]!.AsObject();

    private static string ErrorCode(JsonObject response) => response["error"]!["code"]!.GetValue<string>();

    private static DateTimeOffset At(int year, int month, int day, int hour = 12, int minute = 0) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private void Save(string projectId, DateTimeOffset startedAt, string state = RunStates.Completed, string kind = RunKinds.Apply) =>
        _store.SaveJournal(new RunJournal
        {
            RunId = $"run-{++_next:D12}",
            ProjectId = projectId,
            Kind = kind,
            State = state,
            StartedAt = startedAt,
            FinishedAt = RunStates.IsTerminal(state) ? startedAt.AddSeconds(30) : null
        });

    private static (int Completed, int Limited, int Failed) Counts(JsonNode bucket) =>
        (bucket["completed"]!.GetValue<int>(), bucket["completedWithLimitations"]!.GetValue<int>(), bucket["failed"]!.GetValue<int>());

    private static string[] Starts(JsonObject result) => result["buckets"]!.AsArray().Select(bucket => bucket!["start"]!.GetValue<string>()).ToArray();

    [Fact]
    public void Sem_execucoes_nao_ha_baldes_nem_totais_inventados()
    {
        var result = Outcomes();

        Assert.Equal("day", result["granularity"]!.GetValue<string>());
        Assert.Empty(result["buckets"]!.AsArray());
        Assert.Equal(0, result["totals"]!["finished"]!.GetValue<int>());
        Assert.Equal(0, result["outsideBuckets"]!.GetValue<int>());
    }

    [Fact]
    public void Cada_dia_soma_como_terminou_e_o_dia_sem_execucao_aparece_com_zeros()
    {
        Save(One, At(2026, 11, 10, 12));
        Save(One, At(2026, 11, 10, 13));
        Save(One, At(2026, 11, 10, 14));
        Save(One, At(2026, 11, 10, 15), RunStates.Failed);
        Save(One, At(2026, 11, 12, 12), RunStates.CompletedWithLimitations);

        var result = Outcomes();
        var buckets = result["buckets"]!.AsArray();

        Assert.Equal(["2026-11-10", "2026-11-11", "2026-11-12"], Starts(result));
        Assert.Equal((3, 0, 1), Counts(buckets[0]!));
        Assert.Equal((0, 0, 0), Counts(buckets[1]!));
        Assert.Equal((0, 1, 0), Counts(buckets[2]!));
        var totals = result["totals"]!;
        Assert.Equal(5, totals["finished"]!.GetValue<int>());
        Assert.Equal(3, totals["completed"]!.GetValue<int>());
        Assert.Equal(1, totals["completedWithLimitations"]!.GetValue<int>());
        Assert.Equal(1, totals["failed"]!.GetValue<int>());
    }

    [Fact]
    public void O_fuso_decide_em_que_dia_a_execucao_cai()
    {
        // 01h30 UTC de 12/11 ainda é noite de 11/11 em Brasília e já é 12/11 em UTC.
        Save(One, At(2026, 11, 12, 1, 30));
        // 22h30 UTC de 11/11 já é 12/11 em UTC+3.
        Save(One, At(2026, 11, 11, 22, 30), RunStates.Failed);

        Assert.Equal(["2026-11-11", "2026-11-12"], Starts(Outcomes(new JsonObject { ["utcOffsetMinutes"] = 0 })));

        var brasilia = Outcomes(new JsonObject { ["utcOffsetMinutes"] = -180 });
        Assert.Equal(["2026-11-11"], Starts(brasilia));
        Assert.Equal((1, 0, 1), Counts(brasilia["buckets"]![0]!));
        Assert.Equal(-180, brasilia["utcOffsetMinutes"]!.GetValue<int>());

        var east = Outcomes(new JsonObject { ["utcOffsetMinutes"] = 180 });
        Assert.Equal(["2026-11-12"], Starts(east));
        Assert.Equal((1, 0, 1), Counts(east["buckets"]![0]!));
    }

    [Fact]
    public void Sem_o_fuso_no_pedido_vale_UTC()
    {
        Save(One, At(2026, 11, 12, 1, 30));

        var result = Outcomes();

        Assert.Equal(["2026-11-12"], Starts(result));
        Assert.Equal(0, result["utcOffsetMinutes"]!.GetValue<int>());
    }

    [Fact]
    public void Em_andamento_esperando_pessoa_cancelada_e_interrompida_nao_sao_terminadas()
    {
        Save(One, At(2026, 11, 10), RunStates.Running);
        Save(One, At(2026, 11, 10), RunStates.Validating);
        Save(One, At(2026, 11, 10), RunStates.AwaitingApproval);
        Save(One, At(2026, 11, 10), RunStates.RequiresIntervention);
        Save(One, At(2026, 11, 10), RunStates.Cancelled);
        // Um diário "running" sem ninguém executando (queda do processo) é interrompido: também não é resultado.
        Save(One, At(2026, 11, 9), RunStates.Running);
        Save(One, At(2026, 11, 11));

        var result = Outcomes();

        Assert.Equal(["2026-11-11"], Starts(result));
        Assert.Equal(1, result["totals"]!["finished"]!.GetValue<int>());
    }

    [Fact]
    public void Recorte_longo_vira_semanas_que_comecam_na_segunda()
    {
        // 05/01/2026 e 11/01/2026 (domingo) são a mesma semana; 30/03/2026 é a segunda-feira 12 semanas depois: 85 dias, mais que o teto de dias.
        Save(One, At(2026, 1, 5));
        Save(One, At(2026, 1, 11), RunStates.Failed);
        Save(One, At(2026, 3, 30), RunStates.CompletedWithLimitations);

        var result = Outcomes();
        var buckets = result["buckets"]!.AsArray();

        Assert.Equal("week", result["granularity"]!.GetValue<string>());
        Assert.Equal(13, buckets.Count);
        Assert.Equal("2026-01-05", Starts(result)[0]);
        Assert.Equal("2026-03-30", Starts(result)[^1]);
        Assert.Equal((1, 0, 1), Counts(buckets[0]!));
        Assert.Equal((0, 0, 0), Counts(buckets[1]!));
        Assert.Equal((0, 1, 0), Counts(buckets[^1]!));
        Assert.Equal(3, result["totals"]!["finished"]!.GetValue<int>());
    }

    [Fact]
    public void Sessenta_dias_ainda_sao_dias_e_sessenta_e_um_viram_semanas()
    {
        Save(One, At(2026, 1, 1));
        Save(One, At(2026, 3, 1)); // 59 dias depois: 60 dias de ponta a ponta.
        var days = Outcomes();
        Assert.Equal("day", days["granularity"]!.GetValue<string>());
        Assert.Equal(RunOutcomeSeries.MaxBuckets, days["buckets"]!.AsArray().Count);

        Save(One, At(2026, 3, 2));
        Assert.Equal("week", Outcomes()["granularity"]!.GetValue<string>());
    }

    [Fact]
    public void Passando_do_teto_de_baldes_as_semanas_mais_antigas_ficam_so_nos_totais()
    {
        var first = At(2026, 1, 5);
        for (var week = 0; week < 70; week++) Save(One, first.AddDays(7 * week), week == 0 ? RunStates.Failed : RunStates.Completed);

        var result = Outcomes();

        Assert.Equal("week", result["granularity"]!.GetValue<string>());
        Assert.Equal(RunOutcomeSeries.MaxBuckets, result["buckets"]!.AsArray().Count);
        Assert.Equal("2026-03-16", Starts(result)[0]);
        Assert.Equal(10, result["outsideBuckets"]!.GetValue<int>());
        Assert.Equal(70, result["totals"]!["finished"]!.GetValue<int>());
        // A falha mais antiga ficou fora dos baldes mas segue contada nos totais.
        Assert.Equal(1, result["totals"]!["failed"]!.GetValue<int>());
        Assert.Equal(60, result["buckets"]!.AsArray().Sum(bucket => bucket!["completed"]!.GetValue<int>()));
    }

    [Fact]
    public void Recorte_por_projeto_e_por_tipo()
    {
        Save(One, At(2026, 11, 10), kind: RunKinds.Apply);
        Save(One, At(2026, 11, 10), RunStates.Failed, RunKinds.Workflow);
        Save(Two, At(2026, 11, 10), RunStates.Failed, RunKinds.Apply);

        Assert.Equal(3, Outcomes()["totals"]!["finished"]!.GetValue<int>());

        var project = Outcomes(new JsonObject { ["projectId"] = One })["totals"]!;
        Assert.Equal(2, project["finished"]!.GetValue<int>());
        Assert.Equal(1, project["failed"]!.GetValue<int>());

        var kind = Outcomes(new JsonObject { ["kinds"] = new JsonArray(RunKinds.Apply) })["totals"]!;
        Assert.Equal(2, kind["finished"]!.GetValue<int>());

        var both = Outcomes(new JsonObject { ["projectId"] = One, ["kinds"] = new JsonArray(RunKinds.Apply) })["totals"]!;
        Assert.Equal(1, both["finished"]!.GetValue<int>());
        Assert.Equal(0, both["failed"]!.GetValue<int>());
    }

    [Fact]
    public void O_periodo_filtra_pelo_inicio_da_execucao_com_os_dois_extremos_incluidos()
    {
        Save(One, At(2026, 11, 8, 12));
        Save(One, At(2026, 11, 9, 0));
        Save(One, At(2026, 11, 10, 12));
        Save(One, At(2026, 11, 11, 0));
        Save(One, At(2026, 11, 12, 12));

        var result = Outcomes(new JsonObject { ["from"] = "2026-11-09T00:00:00Z", ["to"] = "2026-11-11T00:00:00Z" });

        Assert.Equal(3, result["totals"]!["finished"]!.GetValue<int>());
        Assert.Equal(["2026-11-09", "2026-11-10", "2026-11-11"], Starts(result));
    }

    [Fact]
    public void Projeto_nao_autorizado_tipo_desconhecido_data_e_fuso_invalidos_sao_recusados()
    {
        Assert.Equal("PROJECT_NOT_AUTHORIZED", ErrorCode(Call(new JsonObject { ["projectId"] = "p-esquecido0001" })));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["kinds"] = new JsonArray("outro") })));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["from"] = "ontem" })));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["utcOffsetMinutes"] = 900 })));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["utcOffsetMinutes"] = -900 })));
        Assert.Equal("INVALID_PARAMS", ErrorCode(Call(new JsonObject { ["utcOffsetMinutes"] = "tarde" })));
    }

    [Fact]
    public void Fixture_de_contrato_dos_resultados_por_dia()
    {
        Save(One, At(2026, 11, 10, 12));
        Save(One, At(2026, 11, 10, 14), RunStates.Failed);
        Save(One, At(2026, 11, 10, 16), RunStates.CompletedWithLimitations, RunKinds.Workflow);
        Save(One, At(2026, 11, 12, 1, 30));
        Save(One, At(2026, 11, 12, 15), RunStates.Running);
        Save(Two, At(2026, 11, 13, 9));

        Golden("run-outcomes.json", Outcomes(new JsonObject { ["utcOffsetMinutes"] = -180 }));
    }

    private static void Golden(string file, JsonNode result)
    {
        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");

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
