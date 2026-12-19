using System.Text.Json.Nodes;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Execution;

/// <param name="files">Com <paramref name="workspace"/>, deixa o retrato dizer se cada evidência ainda bate com o arquivo do projeto. Sem os dois, o retrato sai sem esse dado.</param>
public sealed class RunQueries(RunTracker tracker, IRunStore store, RunCatalog catalog, IProjectFilesFactory? files = null, WorkspaceAuthorizer? workspace = null)
{
    // Os eventos que a memória já descartou vêm do histórico em disco, para a interface recuperar o que perdeu numa reconexão.
    public JsonObject Snapshot(string runId, int? sinceSeq = null, string? projectId = null)
    {
        var run = tracker.Find(runId);
        // Depois de reiniciar o motor a memória está vazia, mas o diário e os eventos continuam em disco.
        if (run is null) return FromDisk(runId, sinceSeq, projectId);
        // Uma execução de outro projeto, ou de um projeto que não está autorizado, é "não encontrada": o motor não confirma
        // que ela existe para quem não deveria vê-la.
        if (!Visible(run.ProjectId, projectId)) throw EngineErrors.RunNotFound();
        var snapshot = run.Snapshot(sinceSeq);
        WithEvidenceFreshness(snapshot, run.ProjectId);
        if (sinceSeq is not { } since || snapshot["firstSeq"]!.GetValue<int>() <= since + 1) return snapshot;

        var retained = snapshot["events"]!.AsArray();
        var firstRetained = snapshot["firstSeq"]!.GetValue<int>();
        var older = store.LoadEvents(run.ProjectId, run.RunId)
            .Where(e => e["seq"] is JsonValue seq && seq.GetValue<int>() > since && seq.GetValue<int>() < firstRetained);
        snapshot["events"] = new JsonArray([.. older.Select(e => (JsonNode)e.DeepClone()), .. retained.Select(e => e!.DeepClone())]);
        return snapshot;
    }

    private JsonObject FromDisk(string runId, int? sinceSeq, string? projectId)
    {
        var journal = catalog.FindStored(runId, projectId) ?? throw EngineErrors.RunNotFound();
        var snapshot = StoredRunSnapshot.Of(journal, store.LoadEvents(journal.ProjectId, journal.RunId), sinceSeq);
        WithEvidenceFreshness(snapshot, journal.ProjectId);
        return snapshot;
    }

    // O hash da evidência é o da indexação; a conferência é feita na hora de ler, na cópia que sai, e nunca fica gravada.
    private void WithEvidenceFreshness(JsonObject snapshot, string projectId)
    {
        if (files is null || workspace is null) return;
        if (snapshot["kind"]?.GetValue<string>() != WorkflowService.Kind || snapshot["result"] is not JsonObject result) return;
        if (result["evidence"] is not JsonArray { Count: > 0 }) return;
        IProjectFiles? open = null;
        try
        {
            if (workspace.TryGetRoot(projectId, out var root)) open = files.Open(root);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Sem acesso à pasta, a evidência fica "não deu para conferir", nunca "igual".
        }
        EvidenceFreshness.Apply(result, open);
    }

    public bool Cancel(string runId, string? projectId = null) =>
        tracker.Find(runId) is { } run && !Visible(run.ProjectId, projectId) ? false : tracker.Cancel(runId);

    // O projeto também precisa estar autorizado: a regra não é opcional.
    private bool Visible(string runProjectId, string? expectedProjectId) =>
        (expectedProjectId is null || expectedProjectId == runProjectId) && catalog.CanAccess(runProjectId);

    public RunCatalog Catalog => catalog;
}
