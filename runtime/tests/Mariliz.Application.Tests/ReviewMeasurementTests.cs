using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Evaluation;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

/// <summary>
/// Roda a revisão sobre as alterações do conjunto SZZ (<c>review-szz-spock.json</c>, minerado por
/// <c>scripts/quality-eval/mine_szz.py</c>) e escreve a medição. Só roda com <c>MARILIZ_MEASURE=1</c>, porque percorre o histórico
/// do repositório inteiro; as versões com modelo exigem também a chave no terminal e enviam o diff de cada commit ao provedor.
/// Variáveis: <c>MARILIZ_EVAL_REPO</c> (padrão: este repositório), <c>MARILIZ_EVAL_DATASET</c>, <c>MARILIZ_EVAL_OUT</c> (pasta do
/// relatório) e <c>MARILIZ_EVAL_LIMIT</c> (quantos commits com defeito; os controles são metade; padrão 30 com modelo, todos sem).
/// </summary>
public class ReviewMeasurementTests(ITestOutputHelper output)
{
    private static string DefaultDataset => Path.Combine(ContractFiles.Root, "intelligence", "evaluations", "datasets", "review-szz-spock.json");

    [MeasureFact]
    public async Task Linha_de_base_sem_modelo_no_historico()
    {
        var report = await MeasureAsync(null, "sem modelo", defaultLimit: int.MaxValue);

        Assert.True(report.DefectCases > 0);
        Assert.True(report.NotRun * 5 <= report.DefectCases + report.Controls + report.NotRun, "Mais de 20% das revisões não rodaram.");
    }

    [MeasureFact(LiveKeys.OpenAi)]
    public async Task Com_a_OpenAI()
    {
        using var network = new HttpsModelTransport();
        var gateway = new ModelGateway(new EnvModelSettings(ModelProviders.OpenAi.Id, LiveKeys.Read(LiveKeys.OpenAi)), network, timeout: TimeSpan.FromSeconds(120), chat: network);
        AssertModelRan(await MeasureAsync(gateway, "OpenAI", defaultLimit: 30));
    }

    [MeasureFact(LiveKeys.Anthropic)]
    public async Task Com_a_Anthropic()
    {
        using var network = new HttpsModelTransport();
        var gateway = new ModelGateway(new EnvModelSettings(ModelProviders.Anthropic.Id, LiveKeys.Read(LiveKeys.Anthropic)), network, timeout: TimeSpan.FromSeconds(120), chat: network);
        AssertModelRan(await MeasureAsync(gateway, "Anthropic", defaultLimit: 30));
    }

    // O Claude Code CLI com o login da própria pessoa (uma assinatura ou uma organização), sem chave de API. Cada chamada gasta o contexto
    // do próprio Claude Code, então o custo é de dezenas de milhares de tokens por revisão: o padrão são 10 commits com defeito.
    [MeasureFact]
    public async Task Com_o_Claude_CLI()
    {
        var executable = ClaudeCliChatTransport.Find();
        Assert.True(executable is not null, "O Claude Code CLI não foi achado: defina MARILIZ_CLAUDE_CLI com o caminho do claude.exe, ou ponha o claude no PATH.");
        var model = Environment.GetEnvironmentVariable("MARILIZ_EVAL_CLI_MODEL") is { Length: > 0 } chosen ? chosen : "sonnet";
        var cli = new ClaudeCliChatTransport(executable!, model);
        var gateway = new ModelGateway(new EnvModelSettings(ModelProviders.Anthropic.Id, "login-do-cli"), new UnusedModelTransport(), timeout: TimeSpan.FromMinutes(5), chat: cli);
        var note = $"Rodada pelo Claude Code CLI (modelo `{model}`), com o login da pessoa que rodou, sem chave de API. O CLI é um agente, não a API de mensagens: sem limite de tokens de saída nem modo JSON, e cada chamada carrega o contexto do próprio Claude Code, então os tokens contados são o consumo da franquia, não o do diff.";
        AssertModelRan(await MeasureAsync(gateway, "Claude CLI", defaultLimit: 10, note));
    }

    // Uma medição "com modelo" em que o modelo não respondeu em nenhuma revisão não mede o modelo: falha, dizendo o porquê.
    private static void AssertModelRan(MeasurementReport report)
    {
        Assert.True(report.DefectCases > 0);
        Assert.True(report.ModelUsed > 0, $"O modelo não rodou em nenhuma das {report.ModelRequested} revisões: {string.Join(", ", (report.ModelFailures ?? []).Select(row => $"{row.Code} em {row.Cases}"))}.");
    }

    private async Task<MeasurementReport> MeasureAsync(ModelGateway? gateway, string label, int defaultLimit, string? note = null)
    {
        var repo = Environment.GetEnvironmentVariable("MARILIZ_EVAL_REPO") is { Length: > 0 } custom ? custom : ContractFiles.Root;
        var datasetPath = Environment.GetEnvironmentVariable("MARILIZ_EVAL_DATASET") is { Length: > 0 } path ? path : DefaultDataset;
        var limit = int.TryParse(Environment.GetEnvironmentVariable("MARILIZ_EVAL_LIMIT"), out var asked) && asked > 0 ? asked : defaultLimit;
        var dataset = JsonNode.Parse(await File.ReadAllTextAsync(datasetPath))!;
        Assert.Equal("review-measure.v1", dataset["schema"]!.GetValue<string>());

        var defects = Spread(dataset["cases"]!.AsArray(), limit).ToList();
        var controls = Spread(dataset["controls"]!.AsArray(), limit == int.MaxValue ? int.MaxValue : Math.Max(1, limit / 2)).ToList();

        using var data = new TempProject();
        var engine = LocalEngine.Create(data.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(repo).Project!.ProjectId;
        var files = new TestFilesFactory();
        var service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(data.DataDir), new SystemClock(), files, new MemoryAudit(),
            modelReviewer: gateway is null ? null : new ModelReviewer(gateway, TimeSpan.FromSeconds(180)));
        var options = new ReviewOptions(UseModel: gateway is not null);

        var measured = await RunAllAsync(service, projectId, options, defects, controls);

        var report = ReviewScoring.Score(measured);
        var markdown = ReviewScoring.ToMarkdown(report, $"Medição da revisão ({label})");
        if (note is not null) markdown += $"\n> {note}\n";
        // Um gateway de teste não prova que o modelo anunciado é o que responde: o relatório diz o que foi usado e o aviso.
        if (gateway is not null && note is null && Environment.GetEnvironmentVariable("MARILIZ_DEV_MODEL_GATEWAY") is { Length: > 0 } via)
            markdown += $"\n> Rodada por um gateway de teste (`{new Uri(via).Host}`), com o modelo `{Environment.GetEnvironmentVariable($"MARILIZ_DEV_{label.ToUpperInvariant()}_MODEL") ?? "padrão"}`. O gateway não verifica a identidade do modelo, então isto não é uma linha de base oficial.\n";
        var folder = Environment.GetEnvironmentVariable("MARILIZ_EVAL_OUT") is { Length: > 0 } outFolder ? outFolder : Path.GetTempPath();
        Directory.CreateDirectory(folder);
        var stem = Path.Combine(folder, $"medicao-da-revisao-{label.Replace(' ', '-').ToLowerInvariant()}");
        await File.WriteAllTextAsync(stem + ".md", markdown);
        await File.WriteAllTextAsync(stem + ".json", JsonSerializer.Serialize(new { label, report, cases = measured }, new JsonSerializerOptions { WriteIndented = true }));
        output.WriteLine(markdown);
        output.WriteLine($"Relatório em {stem}.md e {stem}.json");
        return report;
    }

    internal static async Task<List<MeasuredCase>> RunAllAsync(CodeReviewService service, string projectId, ReviewOptions options, IEnumerable<JsonNode?> defects, IEnumerable<JsonNode?> controls)
    {
        var measured = new List<MeasuredCase>();
        foreach (var item in defects) measured.Add(await RunOneAsync(service, projectId, options, item!, isControl: false));
        foreach (var item in controls) measured.Add(await RunOneAsync(service, projectId, options, item!, isControl: true));
        return measured;
    }

    private static async Task<MeasuredCase> RunOneAsync(CodeReviewService service, string projectId, ReviewOptions options, JsonNode item, bool isControl)
    {
        var id = item["id"]!.GetValue<string>();
        var defects = isControl ? [] : item["defects"]!.AsArray().Select(node => new DefectLocation(node!["path"]!.GetValue<string>(), node["line"]!.GetValue<int>())).ToList();
        try
        {
            var review = await service.ReviewCommitAsync(projectId, item["commit"]!.GetValue<string>(), options, CancellationToken.None);
            var findings = review.Findings.Select(finding => new MeasuredFinding(finding.RuleId, finding.Path, finding.StartLine, ModeOf(finding), finding.Source, finding.Title, finding.ActualBehavior, finding.Evidence.Excerpt)).ToList();
            var runs = review.ModelRuns ?? [];
            var outcome = runs.Count == 0 ? null : runs.All(run => run.State == ModelRunStates.Used) ? "used" : runs.First(run => run.State != ModelRunStates.Used).FailureCode ?? runs.First(run => run.State != ModelRunStates.Used).State;
            return new MeasuredCase(id, isControl, defects, findings, review.Verdict, runs.Sum(run => run.InputTokens), runs.Sum(run => run.OutputTokens), null, outcome);
        }
        catch (EngineException ex)
        {
            return new MeasuredCase(id, isControl, defects, [], null, 0, 0, ex.Code);
        }
    }

    // O que o achado faz com a entrega: bloqueia (confirmado e grave), só informa (gravidade informativa) ou pede conferência.
    private static string ModeOf(ReviewFinding finding) =>
        ReviewJudges.IsBlocking(finding) ? "blocking" : finding.Severity == QualitySeverities.Informational ? "informative" : "warning";

    // Escolhe até <limit> itens espalhados pela lista inteira, para a amostra não ficar só nos commits mais antigos.
    private static IEnumerable<JsonNode?> Spread(JsonArray items, int limit)
    {
        if (items.Count <= limit) return items;
        var step = (double)items.Count / limit;
        return Enumerable.Range(0, limit).Select(index => items[(int)(index * step)]);
    }
}

// Roda só com MARILIZ_MEASURE=1 e, nas versões com modelo, com a chave do provedor no terminal.
public sealed class MeasureFactAttribute : FactAttribute
{
    public MeasureFactAttribute(params string[] variables)
    {
        var missing = new[] { "MARILIZ_MEASURE" }.Concat(variables).Where(name => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(name))).ToArray();
        if (missing.Length > 0) Skip = $"Medição da revisão: defina {string.Join(", ", missing)} no seu terminal (percorre o histórico do repositório; com modelo, envia o diff de cada commit ao provedor).";
    }
}

// O caminho da medição, sem o histórico do repositório: um repositório de teste com um defeito semeado e um commit de controle.
public sealed class ReviewMeasurementHarnessTests : IDisposable
{
    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task A_medicao_acha_o_defeito_semeado_na_linha_certa_e_nao_aponta_o_commit_de_controle()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("src/a.cs", "class A\n{\n}\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        _project.Write("src/b.cs", "class B\n{\n    void M()\n    {\n        try { Work(); }\n        catch (Exception) { }\n    }\n}\n");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "defeito");
        var defect = _project.GitOutput("rev-parse", "HEAD");
        _project.Write("src/c.cs", "class C\n{\n    int One() => 1;\n}\n");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "controle");
        var control = _project.GitOutput("rev-parse", "HEAD");

        var projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        var service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit());
        var cases = new[] { JsonNode.Parse($"{{\"id\":\"d1\",\"commit\":\"{defect}\",\"defects\":[{{\"path\":\"src/b.cs\",\"line\":6}}]}}") };
        var controls = new[] { JsonNode.Parse($"{{\"id\":\"c1\",\"commit\":\"{control}\"}}") };

        var measured = await ReviewMeasurementTests.RunAllAsync(service, projectId, new ReviewOptions(), cases, controls);
        var report = ReviewScoring.Score(measured);

        Assert.Equal((1, 1, 1, 1), (report.Recall[0].Cases, report.Recall[0].LineHits, report.Recall[0].FileHits, report.Recall[0].DefectsHit));
        Assert.Equal(0, report.NotRun);
        Assert.Equal((1, 0), (report.ControlFlags[0].Controls, report.ControlFlags[0].Flagged));
        Assert.Contains(report.Rules, row => row.RuleId == ReviewRules.EmptyCatch && row.OnDefectLine == 1);
    }

    [Fact]
    public async Task Commit_raiz_ou_inexistente_conta_como_nao_rodou_e_nao_derruba_a_medicao()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _project.Write("src/a.cs", "class A\n{\n}\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        var root = _project.GitOutput("rev-parse", "HEAD");
        var projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        var service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit());
        var cases = new[] { JsonNode.Parse($"{{\"id\":\"r\",\"commit\":\"{root}\",\"defects\":[{{\"path\":\"src/a.cs\",\"line\":1}}]}}"), JsonNode.Parse("{\"id\":\"x\",\"commit\":\"nao-existe\",\"defects\":[]}") };

        var measured = await ReviewMeasurementTests.RunAllAsync(service, projectId, new ReviewOptions(), cases, []);

        Assert.Equal(["REVIEW_ROOT_COMMIT", "REVIEW_REF_NOT_FOUND"], measured.Select(item => item.Error));
        Assert.Equal((0, 2), (ReviewScoring.Score(measured).DefectCases, ReviewScoring.Score(measured).NotRun));
    }
}