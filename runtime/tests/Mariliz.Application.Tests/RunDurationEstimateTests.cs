using System.Text.Json.Nodes;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Tests;

public class RunDurationEstimateTests
{
    private static readonly DateTimeOffset Base = new(2026, 11, 12, 9, 0, 0, TimeSpan.Zero);

    private static (string ProjectId, RunJournal Journal) Run(string runId, int seconds, string project = "p-1", string kind = RunKinds.Apply,
        string state = RunStates.Completed, int startMinutes = 0, Action<RunJournal>? shape = null)
    {
        var started = Base.AddMinutes(startMinutes);
        var journal = new RunJournal
        {
            RunId = runId,
            ProjectId = project,
            Kind = kind,
            State = state,
            StartedAt = started,
            FinishedAt = started.AddSeconds(seconds)
        };
        shape?.Invoke(journal);
        return (project, journal);
    }

    // Cinco execuções de 10, 20, 30, 40 e 50 s: nearest-rank dá p25 = 20 s (rank 2), mediana = 30 s (rank 3), p75 = 40 s (rank 4).
    private static IEnumerable<(string, RunJournal)> Five(string project = "p-1", string kind = RunKinds.Apply) =>
        new[] { 10, 20, 30, 40, 50 }.Select((seconds, index) => Run($"r-{index}", seconds, project, kind, startMinutes: index));

    private static JsonObject Only(JsonArray groups) => Assert.Single(groups)!.AsObject();

    [Fact]
    public void Com_cinco_amostras_devolve_mediana_e_quartis_por_nearest_rank_em_milissegundos()
    {
        var group = Only(RunDurationEstimate.Summarize(Five()));

        Assert.Equal("p-1", group["projectId"]!.GetValue<string>());
        Assert.Equal("apply", group["kind"]!.GetValue<string>());
        Assert.Equal(5, group["samples"]!.GetValue<int>());
        Assert.Equal("ok", group["status"]!.GetValue<string>());
        Assert.Equal(20_000, group["p25Ms"]!.GetValue<long>());
        Assert.Equal(30_000, group["medianMs"]!.GetValue<long>());
        Assert.Equal(40_000, group["p75Ms"]!.GetValue<long>());
    }

    [Fact]
    public void A_mediana_e_uma_duracao_real_e_nao_a_media()
    {
        // A média seria 203 s por causa da discrepante; o nearest-rank devolve o valor da terceira execução na ordem de duração, e a ordem de chegada não importa.
        var runs = new[] { 1000, 2, 3, 4, 5 }.Select((seconds, index) => Run($"r-{index}", seconds, startMinutes: index));

        var group = Only(RunDurationEstimate.Summarize(runs));

        Assert.Equal(4_000, group["medianMs"]!.GetValue<long>());
        Assert.Equal(3_000, group["p25Ms"]!.GetValue<long>());
        Assert.Equal(5_000, group["p75Ms"]!.GetValue<long>());
    }

    [Fact]
    public void Percentis_com_dez_amostras_seguem_o_ranking()
    {
        // 1..10 s: rank de p25 = ceil(2,5) = 3, mediana = 5, p75 = ceil(7,5) = 8.
        var runs = Enumerable.Range(1, 10).Select(seconds => Run($"r-{seconds}", seconds, startMinutes: seconds));

        var group = Only(RunDurationEstimate.Summarize(runs));

        Assert.Equal(3_000, group["p25Ms"]!.GetValue<long>());
        Assert.Equal(5_000, group["medianMs"]!.GetValue<long>());
        Assert.Equal(8_000, group["p75Ms"]!.GetValue<long>());
    }

    [Fact]
    public void Abaixo_do_minimo_devolve_so_a_contagem_sem_numero_nenhum()
    {
        var group = Only(RunDurationEstimate.Summarize(Five().Take(4)));

        Assert.Equal(4, group["samples"]!.GetValue<int>());
        Assert.Equal("insufficient", group["status"]!.GetValue<string>());
        Assert.False(group.ContainsKey("medianMs"));
        Assert.False(group.ContainsKey("p25Ms"));
        Assert.False(group.ContainsKey("p75Ms"));
    }

    [Fact]
    public void Grupo_sem_nenhuma_amostra_valida_nao_aparece()
    {
        var runs = new[]
        {
            Run("r-1", 10, state: RunStates.Failed),
            Run("r-2", 10, state: RunStates.Cancelled)
        };

        Assert.Empty(RunDurationEstimate.Summarize(runs));
    }

    [Fact]
    public void Exclui_o_que_distorce_o_tempo_de_trabalho()
    {
        var excluded = new[]
        {
            Run("r-failed", 1, state: RunStates.Failed),
            Run("r-cancelled", 1, state: RunStates.Cancelled),
            Run("r-running", 1, state: RunStates.Running, shape: journal => journal.FinishedAt = null),
            Run("r-waiting", 1, state: RunStates.AwaitingApproval),
            Run("r-intervention", 1, state: RunStates.RequiresIntervention),
            Run("r-approved", 9_999, shape: journal => journal.ApprovedAt = Base),
            Run("r-inverted", 1, shape: journal => journal.FinishedAt = journal.StartedAt.AddSeconds(-5)),
            Run("r-no-finish", 1, shape: journal => journal.FinishedAt = null)
        };

        // Cinco válidas ao lado: só elas contam, e nenhuma das excluídas mexe nos números.
        var group = Only(RunDurationEstimate.Summarize(Five().Concat(excluded)));

        Assert.Equal(5, group["samples"]!.GetValue<int>());
        Assert.Equal(30_000, group["medianMs"]!.GetValue<long>());
    }

    [Fact]
    public void Entrega_com_ressalvas_conta_e_duracao_zero_e_uma_amostra_valida()
    {
        var runs = new[]
        {
            Run("r-1", 0), Run("r-2", 0, state: RunStates.CompletedWithLimitations), Run("r-3", 0),
            Run("r-4", 0), Run("r-5", 0)
        };

        var group = Only(RunDurationEstimate.Summarize(runs));

        Assert.Equal(5, group["samples"]!.GetValue<int>());
        Assert.Equal(0, group["medianMs"]!.GetValue<long>());
    }

    [Fact]
    public void Agrupa_por_projeto_e_por_tipo_sem_misturar()
    {
        var runs = Five("p-1", RunKinds.Apply)
            .Concat(Five("p-2", RunKinds.Apply).Take(2))
            .Concat(Five("p-1", RunKinds.Validate).Take(3));

        var groups = RunDurationEstimate.Summarize(runs).Select(item => item!.AsObject()).ToArray();

        Assert.Equal(3, groups.Length);
        Assert.Equal(
            [("p-1", "apply", "ok"), ("p-1", "validate", "insufficient"), ("p-2", "apply", "insufficient")],
            groups.Select(group => (group["projectId"]!.GetValue<string>(), group["kind"]!.GetValue<string>(), group["status"]!.GetValue<string>())));
    }

    [Fact]
    public void Limita_as_trinta_mais_recentes_do_grupo()
    {
        // As 30 mais recentes duram 10 s; as 10 mais antigas, 500 s. Se as antigas entrassem, a mediana e o p75 subiriam.
        var recent = Enumerable.Range(0, 30).Select(index => Run($"new-{index:00}", 10, startMinutes: 1_000 + index));
        var old = Enumerable.Range(0, 10).Select(index => Run($"old-{index:00}", 500, startMinutes: index));

        var group = Only(RunDurationEstimate.Summarize(old.Concat(recent)));

        Assert.Equal(30, group["samples"]!.GetValue<int>());
        Assert.Equal(10_000, group["medianMs"]!.GetValue<long>());
        Assert.Equal(10_000, group["p75Ms"]!.GetValue<long>());
    }

    [Fact]
    public void A_janela_de_trinta_vale_depois_de_descartar_as_invalidas()
    {
        // As falhas mais recentes não ocupam vaga: a janela é das 30 mais recentes entre as válidas.
        var failures = Enumerable.Range(0, 10).Select(index => Run($"fail-{index}", 1, state: RunStates.Failed, startMinutes: 2_000 + index));
        var valid = Enumerable.Range(0, 30).Select(index => Run($"ok-{index:00}", 20, startMinutes: index));

        var group = Only(RunDurationEstimate.Summarize(failures.Concat(valid)));

        Assert.Equal(30, group["samples"]!.GetValue<int>());
    }
}
