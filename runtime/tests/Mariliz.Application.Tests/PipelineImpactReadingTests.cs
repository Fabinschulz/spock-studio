using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// O passo de impacto e o plano técnico do ciclo da tarefa deixam de entregar só contagens: levam a lista concreta de testes a rodar e os pontos cegos do mapa.
public sealed class PipelineImpactReadingTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly FakeMap _map = new();
    private readonly FilePipelineStore _store;
    private readonly FileContextDeliveryStore _deliveries;
    private readonly PipelineService _service;
    private readonly PipelineCycle _cycle;

    public PipelineImpactReadingTests()
    {
        _project.Write("src/frete.js", "export const calcular = (v) => v * 2;\n");
        _project.Write("src/pedido.js", "import { calcular } from './frete';\nexport const total = (v) => calcular(v);\n");
        _project.Write("tests/frete.test.js", "import { calcular } from '../src/frete';\n");
        _project.Git("init", "-q", "-b", "main");
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePipelineStore(_project.DataDir);
        _deliveries = new FileContextDeliveryStore(_project.DataDir);
        var reader = new PipelineEvidenceReader(_deliveries, null, null, null, null, null, workspace, null, new ProjectImpact(new TestFilesFactory(), _map, _project.DataDir), null);
        _service = new PipelineService(workspace, _store, _clock, reader);
        _cycle = new PipelineCycle(_service, new PipelineAttachments(_store, _clock), new PipelineTrail(new MemoryAudit()));
        _map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports"), ("tests/frete.test.js", "tests")], false);
    }

    public void Dispose() => _project.Dispose();

    private PipelineTaskView Create() =>
        _service.Create(new PipelineCreateRequest(_projectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View;

    private void Deliver(params string[] paths)
    {
        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        var at = _clock.UtcNow;
        _deliveries.Append(new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _projectId, ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.Cli),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1490, "tiktoken", at, false, "0123456789abcdef",
            [.. paths.Select(path => new ContextDeliverySource("evidence", "file", $"{path}#L1", "0123456789abcdef", ContextClassifications.Discovered, "current", null))], 0, TaskKey: "ABC-1"));
    }

    private async Task<CycleSyncItem> Sync(string taskId, string source) =>
        Assert.Single((await _cycle.SyncAsync(_projectId, taskId, null, [source], null, CancellationToken.None)).Items);

    private PipelineArtifact Live(string taskId, string kind) => Assert.Single(_service.Get(_projectId, taskId, null).Task.Artifacts, item => item.Kind == kind && !item.Superseded);

    [Fact]
    public async Task O_impacto_leva_os_testes_a_rodar_e_os_pontos_cegos_alem_das_contagens()
    {
        var view = Create();
        Deliver("src/frete.js");

        Assert.Equal("registered", (await Sync(view.Task.TaskId, ArtifactSources.ContextImpact)).Result);

        var artifact = Live(view.Task.TaskId, ArtifactKinds.ImpactMap);
        var detail = artifact.Impact!;
        Assert.Equal(["tests/frete.test.js"], detail.Tests.Select(file => file.Path));
        Assert.Equal(["src/pedido.js"], detail.Reach.Dependents.Select(file => file.Path));
        Assert.Contains(detail.BlindSpots, spot => spot.Kind == BlindSpotKinds.Approximation);
        Assert.Equal(("1", "1", detail.BlindSpots.Count.ToString(), "2"), (artifact.Facts["dependents"], artifact.Facts["tests"], artifact.Facts["blind_spots"], artifact.Facts["depth"]));
        Assert.Equal(2, Assert.Single(_map.Reaches)["depth"]!.GetValue<int>());
    }

    [Fact]
    public async Task Um_teste_novo_no_mapa_muda_o_hash_e_o_passo_registra_de_novo_e_sem_mudanca_nao_duplica()
    {
        var view = Create();
        Deliver("src/frete.js");
        await Sync(view.Task.TaskId, ArtifactSources.ContextImpact);
        var first = Live(view.Task.TaskId, ArtifactKinds.ImpactMap);

        Assert.Equal("unchanged", (await Sync(view.Task.TaskId, ArtifactSources.ContextImpact)).Result);

        _project.Write("tests/frete2.test.js", "import { calcular } from '../src/frete';\n");
        _map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports"), ("tests/frete.test.js", "tests"), ("tests/frete2.test.js", "tests")], false);
        Assert.Equal("registered", (await Sync(view.Task.TaskId, ArtifactSources.ContextImpact)).Result);
        var next = Live(view.Task.TaskId, ArtifactKinds.ImpactMap);
        Assert.NotEqual(first.Hash, next.Hash);
        Assert.Equal(2, next.Impact!.Tests.Count);
    }

    [Fact]
    public async Task O_plano_tecnico_copia_a_lista_do_mapa_e_diz_unknown_quando_nao_ha_mapa_em_vez_de_zero_teste()
    {
        var view = Create();
        Deliver("src/frete.js");

        await Sync(view.Task.TaskId, ArtifactSources.TechPlanRules);
        var blind = Live(view.Task.TaskId, ArtifactKinds.TechnicalPlan);
        Assert.Equal(("unknown", "unknown", PipelineEvidenceReader.TechPlanMethod), (blind.Facts["tests"], blind.Facts["blind_spots"], blind.Facts["rule"]));
        Assert.Null(blind.Impact);

        await Sync(view.Task.TaskId, ArtifactSources.ContextImpact);
        Assert.Equal("registered", (await Sync(view.Task.TaskId, ArtifactSources.TechPlanRules)).Result);

        var plan = Live(view.Task.TaskId, ArtifactKinds.TechnicalPlan);
        Assert.Equal("1", plan.Facts["tests"]);
        Assert.Equal(["tests/frete.test.js"], plan.Impact!.Tests.Select(file => file.Path));
        Assert.NotEmpty(plan.Impact.BlindSpots);
        Assert.NotEqual(blind.Hash, plan.Hash);
    }

    [Fact]
    public async Task Mapa_que_nao_responde_para_nenhum_alvo_deixa_o_passo_pendente_com_o_motivo_e_sem_artefato()
    {
        var view = Create();
        Deliver("src/frete.js");
        var silent = new FakeMap { ReachMissing = true };
        var reader = new PipelineEvidenceReader(_deliveries, null, null, null, null, null, new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)),
            null, new ProjectImpact(new TestFilesFactory(), silent, _project.DataDir), null);
        var cycle = new PipelineCycle(new PipelineService(new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)), _store, _clock, reader),
            new PipelineAttachments(_store, _clock), new PipelineTrail(new MemoryAudit()));

        var outcome = await cycle.SyncAsync(_projectId, view.Task.TaskId, null, [ArtifactSources.ContextImpact], null, CancellationToken.None);

        var item = Assert.Single(outcome.Items);
        Assert.Equal(("pending", PipelineErrors.SourceNotFound), (item.Result, item.Code));
        Assert.DoesNotContain(_service.Get(_projectId, view.Task.TaskId, null).Task.Artifacts, artifact => artifact.Kind == ArtifactKinds.ImpactMap);
    }
}
