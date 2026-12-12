using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Validation;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// INT-12: os evals do Harness ficavam só na tela. A leitura devolve o que o diário da última aplicação ou validação guardou.
public sealed class HarnessEvalTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FileRunStore _store;
    private readonly WorkspaceAuthorizer _workspace = new(new LocalWorkspaceFileSystem());
    private readonly string _projectId;

    public HarnessEvalTests()
    {
        _store = new FileRunStore(_project.DataDir);
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private HarnessEvalService Service() => new(_workspace, _store);

    private void Save(string runId, string kind, DateTimeOffset startedAt, params (string Id, string Status, bool Required)[] evals) =>
        _store.SaveJournal(new RunJournal
        {
            RunId = runId, ProjectId = _projectId, Kind = kind, State = RunStates.Completed, StartedAt = startedAt, FinishedAt = startedAt.AddMinutes(1),
            Evals = evals.Select(eval => new EvalSummary { Id = eval.Id, Status = eval.Status, Required = eval.Required }).ToList()
        });

    [Fact]
    public void Sem_nenhuma_execucao_nao_ha_eval_e_nao_ha_run()
    {
        var result = Service().Read(_projectId);

        Assert.Null(result.Run);
        Assert.Empty(result.Evals);
    }

    [Fact]
    public void Devolve_os_evals_da_execucao_mais_recente_que_rodou_evals()
    {
        Save("run-000000000001", RunKinds.Validate, T0, (EvalIds.Config, "Passed", true), (EvalIds.Lock, "Passed", true));
        Save("run-000000000002", RunKinds.Apply, T0.AddHours(1), (EvalIds.Config, "Passed", true), (EvalIds.Specification, "Blocked", true), (EvalIds.Regression, "NotRun", false));
        // Mais novos, mas não são do Harness ou não rodaram evals: não valem.
        Save("run-000000000003", RunKinds.Workflow, T0.AddHours(2), (EvalIds.Config, "Failed", true));
        Save("run-000000000004", RunKinds.Revert, T0.AddHours(3));

        var result = Service().Read(_projectId);

        Assert.Equal(("run-000000000002", RunKinds.Apply), (result.Run!.RunId, result.Run.Kind));
        Assert.Equal([EvalIds.Config, EvalIds.Specification, EvalIds.Regression], result.Evals.Select(eval => eval.Id));
        Assert.Equal(["passed", "blocked", "notRun"], result.Evals.Select(eval => eval.Status));
    }

    [Fact]
    public void O_nome_e_o_tipo_vem_do_catalogo_e_um_id_que_ele_nao_tem_fica_pelo_id()
    {
        Save("run-000000000001", RunKinds.Validate, T0, (EvalIds.Regression, "NotRun", false), (EvalIds.Hook, "Passed", true), ("EV-GONE-001", "Passed", false));

        var evals = Service().Read(_projectId).Evals;

        Assert.Equal(("Regressão", "deterministic", false), (evals[0].Name, evals[0].Kind, evals[0].Required));
        Assert.Equal(("Hooks", "deterministic", true), (evals[1].Name, evals[1].Kind, evals[1].Required));
        Assert.Equal(("EV-GONE-001", "deterministic"), (evals[2].Name, evals[2].Kind));
    }

    // Diários de antes da remoção do stub guardam EV-JUDGE-001 como "não rodou": o agente não pode ler isso como algo que o Harness checa.
    [Fact]
    public void O_juiz_por_modelo_que_o_catalogo_aposentou_nao_aparece_em_diario_antigo()
    {
        Save("run-000000000001", RunKinds.Validate, T0, (EvalIds.Config, "Passed", true), ("EV-JUDGE-001", "NotRun", false));

        var evals = Service().Read(_projectId).Evals;

        Assert.Equal([EvalIds.Config], evals.Select(eval => eval.Id));
        Assert.DoesNotContain(EvalCatalog.Specs, spec => spec.Id == "EV-JUDGE-001");
    }

    [Fact]
    public void Ler_nao_grava_nada_no_projeto_nem_no_diario()
    {
        Save("run-000000000001", RunKinds.Validate, T0, (EvalIds.Config, "Passed", true));
        var before = _project.Fingerprint();
        var journals = _store.ListJournals(_projectId).Select(journal => journal.RunId).ToList();

        Service().Read(_projectId);

        Assert.Equal(before, _project.Fingerprint());
        Assert.Equal(journals, _store.ListJournals(_projectId).Select(journal => journal.RunId));
    }

    [Fact]
    public void Projeto_sem_autorizacao_nao_e_lido()
    {
        Assert.ThrowsAny<EngineException>(() => Service().Read("p-naoautorizado"));
    }

    [Fact]
    public void O_metodo_engineering_harness_evals_responde_pelo_protocolo()
    {
        Save("run-000000000001", RunKinds.Validate, T0, (EvalIds.Config, "Passed", true), (EvalIds.Specification, "Blocked", true));
        // O tratador de engenharia só entra na sessão quando há o serviço do perfil; este teste não o usa.
        var profiles = new TechnologyProfileService(null!, null!, _workspace, null!, new FakeClock());
        var session = new EngineSession("test", profiles: profiles, harnessEvals: Service());

        var response = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringHarnessEvals,
            ["params"] = new JsonObject { ["projectId"] = _projectId }
        }.ToJsonString()).Response;

        var result = response["result"] ?? throw new InvalidOperationException(response.ToJsonString());
        Assert.Equal(_projectId, result["projectId"]!.GetValue<string>());
        Assert.Equal("validate", result["run"]!["kind"]!.GetValue<string>());
        Assert.Equal(["passed", "blocked"], result["evals"]!.AsArray().Select(eval => eval!["status"]!.GetValue<string>()));
    }

    // A fixture é o contrato do que o Boot resume e o que a IDE recebe.
    [Fact]
    public void O_formato_da_resposta_bate_com_a_fixture_do_contrato()
    {
        Save("run-000000000001", RunKinds.Validate, T0,
            (EvalIds.Config, "Passed", true), (EvalIds.Specification, "Blocked", true), (EvalIds.SkillSize, "Failed", false), (EvalIds.Regression, "NotRun", false));

        var text = IntegrationJson.Node(Service().Read(_projectId))!.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(_projectId, "p-000000000001").ReplaceLineEndings("\n");
        text = Regex.Replace(text, "\"at\": \"[^\"]*\"", "\"at\": \"2026-12-10T09:01:00+00:00\"");
        text = text.Replace("run-000000000001", "run-1");

        var path = ContractFiles.Path_("fixtures", "engineering", "harness-evals.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }
        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "harness-evals: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1.");
    }
}
