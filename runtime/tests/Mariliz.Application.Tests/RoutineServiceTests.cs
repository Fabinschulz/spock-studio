using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Routines;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Routines;

namespace Mariliz.Application.Tests;

public sealed class RoutineServiceTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new() { UtcNow = DateTimeOffset.Parse("2026-12-03T16:00:00Z") };
    private readonly RunTracker _tracker = new();
    private readonly FileRunStore _runs;
    private readonly CapabilityRegistry _registry = new();
    private readonly WorkspaceAuthorizer _workspace = new(new LocalWorkspaceFileSystem());
    private readonly RoutineService _service;
    private readonly string _projectId;

    public RoutineServiceTests()
    {
        _runs = new FileRunStore(_project.DataDir);
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _service = new RoutineService(_workspace, _registry, new FileRoutineStore(_project.DataDir), _tracker, _runs, _clock);
        _service.BindEngine(async (method, parameters, _) =>
        {
            await Task.Yield();
            return new JsonObject
            {
                ["method"] = method,
                ["projectId"] = parameters["projectId"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null
            };
        });
    }

    public void Dispose() => _project.Dispose();

    private string ProjectId => _projectId;

    [Fact]
    public void Salva_lista_e_desativa_uma_rotina()
    {
        var saved = _service.Save(ProjectId, new RoutineDraft(null, "Resumo", "Duas leituras", true,
        [
            new RoutineStepDraft(null, "engineering.project_overview", null),
            new RoutineStepDraft(null, "engineering.harness_status", null)
        ]));

        Assert.StartsWith("rtn-", saved.Id);
        Assert.Equal(2, saved.Steps.Count);
        Assert.Equal("manual", saved.Trigger);
        Assert.Single(_service.List(ProjectId));

        var disabled = _service.SetEnabled(ProjectId, saved.Id, false);
        Assert.False(disabled.Enabled);
        Assert.Equal(2, disabled.Version);
    }

    [Fact]
    public void Recusa_passo_que_nao_e_leitura_direta()
    {
        var ex = Assert.Throws<EngineException>(() => _service.Save(ProjectId, new RoutineDraft(null, "Inválida", null, true,
        [
            new RoutineStepDraft(null, "engineering.configure", null)
        ])));
        Assert.Equal("ROUTINE_INVALID", ex.Code);
    }

    [Fact]
    public void Cria_a_partir_de_modelo_e_duplica()
    {
        var created = _service.CreateFromTemplate(ProjectId, "tpl-project-report");
        Assert.Equal("Relatório do projeto", created.Name);
        Assert.Equal("management.report", Assert.Single(created.Steps).CapabilityId);

        var copy = _service.Duplicate(ProjectId, created.Id);
        Assert.Contains("(cópia)", copy.Name);
        Assert.Equal(2, _service.List(ProjectId).Count);
    }

    // PB-1: a conferência periódica do índice é uma rotina como as outras; o intervalo é o gatilho que a pessoa escolhe.
    [Fact]
    public async Task O_modelo_do_indice_em_dia_atualiza_o_indice_e_depois_le_o_estado()
    {
        var routine = _service.CreateFromTemplate(ProjectId, "tpl-knowledge-refresh");
        Assert.Equal(["engineering.knowledge_refresh", "engineering.knowledge"], routine.Steps.Select(step => step.CapabilityId));

        var scheduled = _service.Save(ProjectId, new RoutineDraft(routine.Id, routine.Name, routine.Description, true,
            [.. routine.Steps.Select(step => new RoutineStepDraft(step.Id, step.CapabilityId, null))], RoutineTriggers.Interval, 24));
        var run = _service.Start(ProjectId, scheduled.Id);
        await run.Completion!;

        Assert.Equal((RoutineTriggers.Interval, 24), (scheduled.Trigger, scheduled.IntervalHours));
        Assert.Equal(RunStates.Completed, run.State);
        Assert.All(_runs.LoadJournal(ProjectId, run.RunId)!.Steps, step => Assert.Equal(StepStatus.Completed, step.Status));
    }

    [Fact]
    public async Task Executa_os_passos_e_grava_o_diario()
    {
        var routine = _service.CreateFromTemplate(ProjectId, "tpl-project-overview");
        var run = _service.Start(ProjectId, routine.Id);
        await run.Completion!;

        Assert.Equal(RunStates.Completed, run.State);
        var journal = _runs.LoadJournal(ProjectId, run.RunId);
        Assert.Equal(RunKinds.Routine, journal!.Kind);
        Assert.Equal(2, journal.Steps.Count);
        Assert.All(journal.Steps, step => Assert.Equal(StepStatus.Completed, step.Status));
        Assert.Equal(routine.Id, run.Result!["routineId"]!.GetValue<string>());
    }

    [Fact]
    public void Protocolo_anuncia_e_salva_pelo_contrato()
    {
        // Sessão monta o BindEngine; precisa de uma instância ainda não ligada (o _service do fixture já está).
        var routines = new RoutineService(_workspace, _registry, new FileRoutineStore(_project.DataDir), _tracker, _runs, _clock);
        var session = new EngineSession("test", workspace: _workspace, tracker: _tracker, runs: new RunQueries(_tracker, _runs, new RunCatalog(_runs, _workspace, _tracker)),
            routines: routines);
        var hello = session.Handle("""{"v":1,"kind":"request","id":"0","method":"engine.hello","params":{"protocol":[1],"hostVersion":"t"}}""").Response;
        Assert.Contains("routine.list", hello["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()));

        var saveRequest = new JsonObject
        {
            ["v"] = 1,
            ["kind"] = "request",
            ["id"] = "1",
            ["method"] = "routine.save",
            ["params"] = new JsonObject
            {
                ["projectId"] = ProjectId,
                ["routine"] = new JsonObject
                {
                    ["name"] = "Linha do tempo",
                    ["description"] = "Atividade",
                    ["enabled"] = true,
                    ["steps"] = new JsonArray
                    {
                        new JsonObject { ["capabilityId"] = "platform.timeline" }
                    }
                }
            }
        };
        var saved = session.Handle(saveRequest.ToJsonString()).Response;
        Assert.Null(saved["error"]);
        var routineId = saved["result"]!["routine"]!["id"]!.GetValue<string>();
        Assert.StartsWith("rtn-", routineId);

        var listRequest = new JsonObject
        {
            ["v"] = 1,
            ["kind"] = "request",
            ["id"] = "2",
            ["method"] = "routine.list",
            ["params"] = new JsonObject { ["projectId"] = ProjectId }
        };
        var list = session.Handle(listRequest.ToJsonString()).Response;
        Assert.Single(list["result"]!["routines"]!.AsArray());

        WriteFixture(list["result"]!);
    }

    [Fact]
    public void Catalogo_de_passos_so_traz_direct_de_leitura()
    {
        var steps = _service.StepCatalog();
        Assert.Contains(steps, step => step.CapabilityId == "management.report");
        Assert.DoesNotContain(steps, step => step.CapabilityId == "engineering.configure");
        Assert.DoesNotContain(steps, step => step.CapabilityId == "platform.routines");
    }

    [Fact]
    public async Task Continua_apos_falha_quando_politica_permite()
    {
        var calls = 0;
        var routines = new RoutineService(_workspace, _registry, new FileRoutineStore(_project.DataDir), _tracker, _runs, _clock);
        routines.BindEngine(async (method, _, _) =>
        {
            await Task.Yield();
            calls++;
            if (method.Contains("timeline", StringComparison.Ordinal))
                throw new EngineException("STEP_FAIL", "falhou de propósito");
            return new JsonObject { ["method"] = method };
        });

        var saved = routines.Save(ProjectId, new RoutineDraft(null, "Com continue", null, true,
        [
            new RoutineStepDraft("step-a", "platform.timeline", null, RoutineFailurePolicies.Continue),
            new RoutineStepDraft("step-b", "platform.audit", null)
        ]));
        var run = routines.Start(ProjectId, saved.Id);
        await run.Completion!;

        Assert.Equal(RunStates.Completed, run.State);
        Assert.Equal(2, calls);
        Assert.Equal(2, _runs.LoadJournal(ProjectId, run.RunId)!.Steps.Count);
    }

    [Fact]
    public async Task Encadeia_saida_do_passo_anterior_no_input()
    {
        JsonObject? secondInput = null;
        var routines = new RoutineService(_workspace, _registry, new FileRoutineStore(_project.DataDir), _tracker, _runs, _clock);
        routines.BindEngine(async (method, parameters, _) =>
        {
            await Task.Yield();
            if (method.Contains("audit", StringComparison.Ordinal))
            {
                secondInput = parameters.DeepClone()!.AsObject();
                return new JsonObject { ["ok"] = true };
            }
            return new JsonObject { ["token"] = "abc-123" };
        });

        var saved = routines.Save(ProjectId, new RoutineDraft(null, "Com binding", null, true,
        [
            new RoutineStepDraft("step-a", "platform.timeline", null),
            new RoutineStepDraft("step-b", "platform.audit", new JsonObject
            {
                ["ref"] = "${steps.step-a.token}"
            })
        ]));
        var run = routines.Start(ProjectId, saved.Id);
        await run.Completion!;

        Assert.Equal(RunStates.Completed, run.State);
        Assert.Equal("abc-123", secondInput!["ref"]!.GetValue<string>());
        Assert.Equal("manual", run.Result!["trigger"]!.GetValue<string>());
        Assert.Equal(saved.Id, _runs.LoadJournal(ProjectId, run.RunId)!.RoutineId);
    }

    private static void WriteFixture(JsonNode node)
    {
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") != "1") return;
        var path = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "contracts", "fixtures", "routines", "list.json"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, node.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }
}
