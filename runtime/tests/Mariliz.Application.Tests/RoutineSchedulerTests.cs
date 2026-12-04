using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Routines;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Routines;

namespace Mariliz.Application.Tests;

public sealed class RoutineSchedulerTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new() { UtcNow = DateTimeOffset.Parse("2026-12-03T16:00:00Z") };
    private readonly RunTracker _tracker = new();
    private readonly FileRunStore _runs;
    private readonly CapabilityRegistry _registry = new();
    private readonly WorkspaceAuthorizer _workspace = new(new LocalWorkspaceFileSystem());
    private readonly FileRoutineStore _store;
    private readonly RoutineService _service;
    private readonly RoutineScheduler _scheduler;
    private readonly string _projectId;

    public RoutineSchedulerTests()
    {
        _runs = new FileRunStore(_project.DataDir);
        _store = new FileRoutineStore(_project.DataDir);
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _service = new RoutineService(_workspace, _registry, _store, _tracker, _runs, _clock);
        _service.BindEngine(async (_, parameters, _) =>
        {
            await Task.Yield();
            return new JsonObject { ["projectId"] = parameters["projectId"]?.GetValue<string>() };
        });
        _scheduler = new RoutineScheduler(_service, _store, _workspace, _clock);
    }

    public void Dispose() => _project.Dispose();

    [Fact]
    public async Task Intervalo_dispara_quando_vence_e_grava_a_origem()
    {
        var routine = _service.Save(_projectId, new RoutineDraft(null, "De hora em hora", null, true,
        [
            new RoutineStepDraft(null, "platform.timeline", null)
        ], RoutineTriggers.Interval, 1));

        Assert.Equal(1, _scheduler.RunDue());
        var first = _tracker.Find(Assert.Single(_runs.ListJournals(_projectId)).RunId)!;
        await first.Completion!;
        Assert.Equal(RoutineTriggers.Interval, first.Result!["trigger"]!.GetValue<string>());

        Assert.Equal(0, _scheduler.RunDue());
        _clock.UtcNow = _clock.UtcNow.AddHours(1).AddMinutes(1);
        Assert.Equal(1, _scheduler.RunDue());
    }

    [Fact]
    public async Task Evento_interno_dispara_a_rotina_correspondente()
    {
        _service.Save(_projectId, new RoutineDraft(null, "Após sync", null, true,
        [
            new RoutineStepDraft(null, "management.report", null)
        ], RoutineTriggers.Event, null, RoutineEventKinds.SyncFinished));

        Assert.Equal(0, _scheduler.HandleEvent(_projectId, RoutineEventKinds.RunFailed));
        Assert.Equal(1, _scheduler.HandleEvent(_projectId, RoutineEventKinds.SyncFinished));
        var run = _tracker.Find(_runs.ListJournals(_projectId).Single().RunId)!;
        await run.Completion!;
        Assert.Equal(RoutineTriggers.Event, run.Result!["trigger"]!.GetValue<string>());
        Assert.Equal(RoutineEventKinds.SyncFinished, run.Result!["triggerDetail"]!.GetValue<string>());
    }

    [Fact]
    public async Task Evento_run_completed_dispara_rotina()
    {
        _service.Save(_projectId, new RoutineDraft(null, "Após conclusão", null, true,
        [
            new RoutineStepDraft(null, "management.report", null)
        ], RoutineTriggers.Event, null, RoutineEventKinds.RunCompleted));

        Assert.Equal(1, _scheduler.HandleEvent(_projectId, RoutineEventKinds.RunCompleted));
        var run = _tracker.Find(_runs.ListJournals(_projectId).Single().RunId)!;
        await run.Completion!;
        Assert.Equal(RoutineEventKinds.RunCompleted, run.Result!["triggerDetail"]!.GetValue<string>());
    }
}
