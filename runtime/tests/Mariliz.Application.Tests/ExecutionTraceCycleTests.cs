using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Trace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// EP-15: o taskId vira traceId opcional no Execution Trace. O agrupamento continua por conexão; o id da tarefa só acompanha, e o handoff gravado na tarefa
// fecha a pendência handoff_not_recorded (e só ela). Auditoria, pasta de tarefas e git reais; nenhum agente de verdade.
public sealed class ExecutionTraceCycleTests : IDisposable
{
    private static readonly DateTimeOffset Base = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Cx = "cx-0123456789ab";
    private const string OtherCx = "cx-ba9876543210";

    private readonly IntegrationHarness _h = new();
    private readonly FilePipelineStore _store;
    private readonly PipelineService _pipeline;
    private readonly string _taskId;

    public ExecutionTraceCycleTests()
    {
        _store = new FilePipelineStore(_h.DataDir);
        _pipeline = new PipelineService(_h.Workspace, _store, _h.Clock);
        _taskId = _pipeline.Create(new PipelineCreateRequest(_h.ProjectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;
    }

    public void Dispose() => _h.Dispose();

    private void Line(double minutes, string connection, JsonObject detail)
    {
        _h.Clock.UtcNow = Base.AddMinutes(minutes);
        detail["projectId"] = _h.ProjectId;
        detail["connectionId"] = connection;
        detail["origin"] = "mcp";
        detail["client"] = "claude-code";
        _h.Audit.Record(AuditActions.IdeContextRead, detail);
    }

    private void Tool(double minutes, string connection, string? traceId = null)
    {
        var detail = new JsonObject { ["tool"] = "spock_impact", ["items"] = 1, ["paths"] = new JsonArray(), ["files"] = 0 };
        if (traceId is not null) detail[PipelineTrail.TraceIdKey] = traceId;
        Line(minutes, connection, detail);
    }

    private ExecutionTraces Read(double nowMinutes)
    {
        _h.Clock.UtcNow = Base.AddMinutes(nowMinutes);
        return new ExecutionTraceService(_h.Workspace, _h.Clock, _h.Audit, pipeline: _store).Read(_h.ProjectId, null, null);
    }

    [Fact]
    public void Sem_a_tarefa_o_trace_continua_por_conexao_e_as_duas_pendencias_continuam()
    {
        Tool(0, Cx);

        var traces = Read(5);

        var trace = Assert.Single(traces.Traces);
        Assert.Null(trace.TraceId);
        Assert.Null(trace.HandoffRecorded);
        Assert.Contains(TraceNotCovered.TraceIdNotRecorded, traces.NotCovered);
        Assert.Contains(TraceNotCovered.HandoffNotRecorded, traces.NotCovered);
    }

    [Fact]
    public void A_sessao_que_tocou_a_tarefa_devolve_o_traceId_e_o_agrupamento_por_conexao_nao_muda()
    {
        Tool(0, Cx, _taskId);
        Tool(1, OtherCx);

        var traces = Read(5);

        Assert.Equal(2, traces.Traces.Count);
        Assert.Equal(_taskId, Assert.Single(traces.Traces, trace => trace.ConnectionId == Cx).TraceId);
        Assert.Null(Assert.Single(traces.Traces, trace => trace.ConnectionId == OtherCx).TraceId);
        // Nem toda sessão tocou a tarefa: a pendência continua.
        Assert.Contains(TraceNotCovered.TraceIdNotRecorded, traces.NotCovered);
    }

    [Fact]
    public void Registrar_o_handoff_na_tarefa_fecha_handoff_not_recorded_so_quando_todas_as_sessoes_o_tem()
    {
        var cycle = new PipelineCycle(_pipeline, _store, new PipelineAttachments(_store, _h.Clock), new PipelineTrail(_h.Audit), _h.Clock);
        Tool(0, Cx, _taskId);
        Assert.Equal(false, Assert.Single(Read(5).Traces).HandoffRecorded);
        Assert.Contains(TraceNotCovered.HandoffNotRecorded, Read(5).NotCovered);

        cycle.RecordHandoff(_h.ProjectId, _taskId, null, "claude");
        var closed = Read(6);

        Assert.True(Assert.Single(closed.Traces).HandoffRecorded);
        Assert.DoesNotContain(TraceNotCovered.HandoffNotRecorded, closed.NotCovered);
        // O traceId só some da lista quando todas as sessões o têm: aqui há uma só, e ela o tem.
        Assert.DoesNotContain(TraceNotCovered.TraceIdNotRecorded, closed.NotCovered);
        // Uma segunda sessão sem tarefa reabre a pendência: a projeção não afirma o que não viu.
        Tool(7, OtherCx);
        Assert.Contains(TraceNotCovered.HandoffNotRecorded, Read(8).NotCovered);
    }

    private const string BootRef = "boot-0123456789ab";

    private ExecutionTraces ReadWithBoots(double nowMinutes, FileBootStore boots)
    {
        _h.Clock.UtcNow = Base.AddMinutes(nowMinutes);
        return new ExecutionTraceService(_h.Workspace, _h.Clock, _h.Audit, boots, pipeline: _store).Read(_h.ProjectId, null, null);
    }

    private void Opened(string? bootId, string taskId)
    {
        new PipelineTrail(_h.Audit).Progress(_h.ProjectId, taskId, "opened", null, null, null, PipelineActors.Person, runId: "run-1", bootId: bootId);
    }

    [Fact]
    public void O_Boot_que_abriu_a_tarefa_aparece_no_trace_e_a_lacuna_so_surge_quando_o_registro_some()
    {
        var boots = new FileBootStore(_h.DataDir);
        boots.Save(new BootRecord { Id = BootRef, ProjectId = _h.ProjectId, State = BootStates.Completed, CreatedAt = Base, UpdatedAt = Base });
        Opened(BootRef, _taskId);
        Tool(1, Cx, _taskId);

        var trace = Assert.Single(ReadWithBoots(5, boots).Traces);

        Assert.Equal(BootRef, trace.OriginBootId);
        Assert.True(trace.OriginBootFound);
        Assert.DoesNotContain("boot_record_not_found", trace.Gaps);

        Assert.True(boots.Delete(_h.ProjectId, BootRef));
        var gone = Assert.Single(ReadWithBoots(6, boots).Traces);

        Assert.Equal(BootRef, gone.OriginBootId);
        Assert.False(gone.OriginBootFound);
        Assert.Contains("boot_record_not_found", gone.Gaps);
    }

    [Fact]
    public void Boot_de_origem_que_foi_retomado_liga_as_duas_pontas_da_recuperacao()
    {
        const string Recovery = "boot-ba9876543210";
        var boots = new FileBootStore(_h.DataDir);
        boots.Save(new BootRecord { Id = BootRef, ProjectId = _h.ProjectId, State = BootStates.Interrupted, RecoveredByBootId = Recovery, CreatedAt = Base, UpdatedAt = Base });
        boots.Save(new BootRecord { Id = Recovery, ProjectId = _h.ProjectId, State = BootStates.Completed, RecoversBootId = BootRef, CreatedAt = Base, UpdatedAt = Base });
        Opened(BootRef, _taskId);
        Tool(1, Cx, _taskId);

        var interrupted = Assert.Single(ReadWithBoots(5, boots).Traces);

        Assert.Equal(BootRef, interrupted.OriginBootId);
        Assert.Equal(Recovery, interrupted.OriginBootRecoveredById);
        Assert.Null(interrupted.OriginBootRecoversId);

        Opened(Recovery, _taskId);
        // O primeiro registro de abertura vale: a origem segue sendo o Boot interrompido, e a retomada aparece como quem o recuperou.
        Assert.Equal(BootRef, Assert.Single(ReadWithBoots(6, boots).Traces).OriginBootId);
    }

    [Fact]
    public void Tarefa_aberta_pela_retomada_diz_qual_Boot_interrompido_ela_recuperou()
    {
        const string Recovery = "boot-ba9876543210";
        var boots = new FileBootStore(_h.DataDir);
        boots.Save(new BootRecord { Id = Recovery, ProjectId = _h.ProjectId, State = BootStates.Completed, RecoversBootId = BootRef, CreatedAt = Base, UpdatedAt = Base });
        Opened(Recovery, _taskId);
        Tool(1, Cx, _taskId);

        var trace = Assert.Single(ReadWithBoots(5, boots).Traces);

        Assert.Equal(Recovery, trace.OriginBootId);
        Assert.Equal(BootRef, trace.OriginBootRecoversId);
        Assert.Null(trace.OriginBootRecoveredById);
    }

    [Fact]
    public void Sem_Boot_de_origem_forjado_ou_de_outra_tarefa_o_trace_nao_afirma_origem()
    {
        var boots = new FileBootStore(_h.DataDir);
        Opened(null, _taskId);
        Opened("boot-xyz; DROP", _taskId);
        Opened(BootRef, "tsk-ffffffffffff");
        Tool(1, Cx, _taskId);

        var trace = Assert.Single(ReadWithBoots(5, boots).Traces);

        Assert.Null(trace.OriginBootId);
        Assert.Null(trace.OriginBootFound);
        Assert.DoesNotContain("boot_record_not_found", trace.Gaps);
        // Sem o registro de Boot disponível, a origem vem do rastro e o achado fica sem dizer se o registro existe.
        Opened(BootRef, _taskId);
        var unread = Assert.Single(Read(6).Traces);
        Assert.Equal(BootRef, unread.OriginBootId);
        Assert.Null(unread.OriginBootFound);
    }

    [Fact]
    public void TraceId_forjado_na_auditoria_nao_vira_trace_nem_le_tarefa_alheia()
    {
        Tool(0, Cx, "tsk-ZZZZ; DROP TABLE");
        Tool(1, Cx, "../../etc/passwd");

        var trace = Assert.Single(Read(5).Traces);

        Assert.Null(trace.TraceId);
        Assert.Null(trace.HandoffRecorded);
    }
}
