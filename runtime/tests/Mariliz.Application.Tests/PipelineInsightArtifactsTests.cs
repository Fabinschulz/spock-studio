using Mariliz.Application.Boot;
using System.Text;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// EP-10: a leitura de um anexo vira artefato da tarefa do ciclo com a mesma chave. Pipeline e leituras são os arquivos de verdade; o modelo de visão é o falso.
public sealed class PipelineInsightArtifactsTests : IDisposable
{
    private readonly InsightFixture _f = new();
    private readonly FilePipelineStore _store;
    private readonly PipelineService _pipeline;
    private readonly AttachmentInsightService _service;

    public PipelineInsightArtifactsTests()
    {
        _store = new FilePipelineStore(_f.H.DataDir);
        _pipeline = new PipelineService(_f.H.Workspace, _store, _f.H.Clock, new PipelineEvidenceReader(hub: _f.Hub));
        var sink = new PipelineInsightArtifacts(_store, _f.Store, new PipelineAttachments(_store, _f.H.Clock));
        _service = new AttachmentInsightService(_f.H.Workspace, _f.Hub, _f.Storage, _f.Store, _f.Vision, _f.H.Clock, _f.H.Audit, sink);
    }

    public void Dispose() => _f.Dispose();

    private string Open(string key) =>
        _pipeline.Create(new PipelineCreateRequest(_f.ProjectId, key, [], TaskKinds.Feature, TaskRisks.Low, null, null, null, PipelineActors.Person)).View.Task.TaskId;

    private PipelineTask Task(string taskId) => _store.Find(_f.ProjectId, taskId)!;

    [Fact]
    public async Task A_leitura_vira_um_artefato_da_tarefa_so_com_hash_e_contagens()
    {
        await _f.Seed(("a1", "erro.txt", "text/plain", Encoding.UTF8.GetBytes("falhou ao salvar o pedido")));
        var taskId = Open(InsightFixture.Key);
        var before = Task(taskId).Steps.Select(step => (step.Id, step.State)).ToList();

        await _service.InterpretAsync(_f.ProjectId, InsightFixture.Key, "a1", false, null, CancellationToken.None);

        var artifact = Assert.Single(Task(taskId).Artifacts, item => item.Kind == AuxiliaryArtifactKinds.AttachmentInsight);
        Assert.Equal((ArtifactBasis.Observed, PipelineActors.Engine, false), (artifact.Basis, artifact.RegisteredBy, artifact.Superseded));
        Assert.Matches("^[0-9a-f]{64}$", artifact.Hash);
        Assert.Equal(("1", "1", "0"), (artifact.Facts["readings"], artifact.Facts["text"], artifact.Facts["vision"]));
        // Nada do conteúdo vai para o artefato, e os passos seguem como estavam.
        Assert.DoesNotContain("salvar o pedido", string.Join(' ', artifact.Facts.Values) + artifact.Ref);
        Assert.Equal(before, Task(taskId).Steps.Select(step => (step.Id, step.State)).ToList());
    }

    [Fact]
    public async Task Uma_segunda_leitura_substitui_o_artefato_com_o_hash_do_conjunto_e_repetir_nao_duplica()
    {
        await _f.Seed(("a1", "erro.txt", "text/plain", Encoding.UTF8.GetBytes("um")), ("a2", "outro.txt", "text/plain", Encoding.UTF8.GetBytes("dois")));
        var taskId = Open(InsightFixture.Key);

        await _service.InterpretAsync(_f.ProjectId, InsightFixture.Key, "a1", false, null, CancellationToken.None);
        var first = Assert.Single(Task(taskId).Artifacts, item => item.Kind == AuxiliaryArtifactKinds.AttachmentInsight && !item.Superseded);
        await _service.InterpretAsync(_f.ProjectId, InsightFixture.Key, "a2", false, null, CancellationToken.None);
        await _service.InterpretAsync(_f.ProjectId, InsightFixture.Key, "a2", false, null, CancellationToken.None);

        var live = Assert.Single(Task(taskId).Artifacts, item => item.Kind == AuxiliaryArtifactKinds.AttachmentInsight && !item.Superseded);
        Assert.NotEqual(first.Hash, live.Hash);
        Assert.Equal("2", live.Facts["readings"]);
        Assert.Equal(2, Task(taskId).Artifacts.Count(item => item.Kind == AuxiliaryArtifactKinds.AttachmentInsight));
    }

    [Fact]
    public async Task Sem_tarefa_aberta_para_a_chave_nada_e_registrado_e_a_leitura_continua_guardada()
    {
        await _f.Seed(("a1", "erro.txt", "text/plain", Encoding.UTF8.GetBytes("falhou")));
        var other = Open("APP-99");

        var result = await _service.InterpretAsync(_f.ProjectId, InsightFixture.Key, "a1", false, null, CancellationToken.None);

        Assert.NotNull(result.Insight);
        Assert.Empty(Task(other).Artifacts);
        Assert.Single(_f.Store.Read(_f.ProjectId, InsightFixture.Key));
    }
}
