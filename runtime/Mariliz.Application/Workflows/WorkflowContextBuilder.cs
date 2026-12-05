using System.Text.Json.Nodes;
using Mariliz.Application.Discovery;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Workflows;

public interface IWorkflowContext
{
    string DataRoot { get; }

    Task<JsonObject> BuildAsync(string projectId, CancellationToken ct);

    /// <summary>O contexto de um pedido com objetivo: além do índice e das stacks, leva o pacote do ContextEngine para aquela pergunta.</summary>
    Task<JsonObject> BuildAsync(string projectId, string? goal, CancellationToken ct) => BuildAsync(projectId, ct);
}

/// <summary>Um fato do pacote do ContextEngine a caminho do runtime de IA: o texto já traz a classificação e o enquadramento.</summary>
public sealed record ProjectFact(string Id, string Text);

public interface IWorkflowProjectFacts
{
    Task<IReadOnlyList<ProjectFact>> ForAsync(string projectId, string goal, CancellationToken ct);
}

// Sem projeto, o runtime recebe só "contexto indisponível" e não consegue pausar para aprovação.
internal sealed class EmptyWorkflowContext : IWorkflowContext
{
    public string DataRoot => "";

    public Task<JsonObject> BuildAsync(string projectId, CancellationToken ct) => Task.FromResult(Unavailable());

    public static JsonObject Unavailable() => new() { ["available"] = false, ["stacks"] = new JsonArray() };
}

public sealed class WorkflowContextBuilder : IWorkflowContext
{
    private readonly WorkspaceAuthorizer _workspace;
    private readonly IAiRuntime _runtime;
    private readonly IProjectFilesFactory _files;
    private readonly ProjectDiscoverer _discoverer;
    private readonly KnowledgeFeed _feed;
    private readonly KnowledgeRefreshService? _refresh;
    private readonly IWorkflowProjectFacts? _facts;

    // Num projeto grande a execução espera a atualização em segundo plano só por este tempo; passado dele, busca no índice como está.
    public static readonly TimeSpan LargeProjectWait = TimeSpan.FromSeconds(5);

    internal TimeSpan LargeWait { get; init; } = LargeProjectWait;

    public WorkflowContextBuilder(
        WorkspaceAuthorizer workspace, IAiRuntime runtime, IProjectFilesFactory files, IProcessRunner runner, string dataRoot,
        ExternalKnowledge? external = null, DecisionMemory? memory = null, KnowledgeRefreshService? refresh = null,
        Registry.ApprovedKnowledgeMemory? registry = null, Registry.SharedKnowledgeMemory? shared = null, SpockWorkMemory? work = null,
        ReleaseDocuments? releases = null, IWorkflowProjectFacts? facts = null)
    {
        _facts = facts;
        _feed = new KnowledgeFeed(files, external, memory, registry, shared, work, releases);
        _refresh = refresh;
        _workspace = workspace;
        _runtime = runtime;
        _files = files;
        _discoverer = new ProjectDiscoverer(runner);
        DataRoot = dataRoot;
    }

    public static IWorkflowContext WithoutProject { get; } = new EmptyWorkflowContext();

    public string DataRoot { get; }

    public Task<JsonObject> BuildAsync(string projectId, CancellationToken ct) => BuildAsync(projectId, null, ct);

    public async Task<JsonObject> BuildAsync(string projectId, string? goal, CancellationToken ct)
    {
        var context = await StacksAsync(projectId, ct);
        await AttachKnowledgeAsync(projectId, context, ct);
        await AttachFactsAsync(projectId, goal, context, ct);
        if (DataRoot.Length > 0) context["executionRoot"] = DataRoot;
        return context;
    }

    // Só com projeto disponível e objetivo: sem eles não há pergunta para o pacote, e o fluxo segue só com a busca.
    private async Task AttachFactsAsync(string projectId, string? goal, JsonObject context, CancellationToken ct)
    {
        if (_facts is null || string.IsNullOrWhiteSpace(goal) || context["available"]?.GetValue<bool>() is not true) return;
        var facts = await _facts.ForAsync(projectId, goal, ct);
        if (facts.Count == 0) return;
        context["projectFacts"] = new JsonArray(facts.Select(fact => (JsonNode)new JsonObject { ["id"] = fact.Id, ["text"] = fact.Text }).ToArray());
    }

    private async Task<JsonObject> StacksAsync(string projectId, CancellationToken ct)
    {
        if (!_workspace.TryGetRoot(projectId, out var root))
            return EmptyWorkflowContext.Unavailable();

        try
        {
            var report = await _discoverer.DiscoverAsync(projectId, root, _files.Open(root), ct);
            return new JsonObject
            {
                ["available"] = true,
                ["stacks"] = new JsonArray(report.Stacks.Select(stack => stack.Id).Distinct().Take(8).Select(id => (JsonNode)JsonValue.Create(id)!).ToArray())
            };
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
            // Descoberta é um extra: a pasta ilegível não impede o pedido, só tira as stacks do contexto. Um defeito na
            // descoberta não entra aqui: ele derruba o pedido em vez de sumir do contexto da IA sem aviso.
            return EmptyWorkflowContext.Unavailable();
        }
    }

    private async Task AttachKnowledgeAsync(string projectId, JsonObject context, CancellationToken ct)
    {
        if (DataRoot.Length == 0) return;
        if (!_workspace.TryGetRoot(projectId, out var root)) return;

        // Antes de ler o índice: o que a atualização gravar durante a espera precisa estar na lista, ou a execução o apagaria.
        var large = KnowledgeSources.Large(_files.Open(root));
        var latest = large && _refresh is not null ? await _refresh.LatestSourcesAsync(projectId, LargeWait, ct) : null;

        IReadOnlyDictionary<string, string> indexed;
        try
        {
            Directory.CreateDirectory(DataRoot);
            indexed = await _runtime.IndexedHashesAsync(projectId, DataRoot, ct);
        }
        catch (Exception ex) when (ex is EngineException or HttpRequestException or IOException)
        {
            indexed = new Dictionary<string, string>();
        }

        context["knowledgeRoot"] = DataRoot;
        var sources = new JsonArray();
        if (large)
        {
            foreach (var (path, hash) in WithoutWriting(indexed, latest)) sources.Add(new JsonObject { ["path"] = path, ["hash"] = hash });
            // Lista vazia apagaria o que a atualização gravar nesse meio-tempo. Sem lista, a execução diz que o índice não está pronto.
            if (sources.Count == 0) return;
        }
        else
        {
            foreach (var source in _feed.Select(projectId, root, indexed)) sources.Add(source.ToWire());
        }
        context["sources"] = sources;
    }

    /// <summary>
    /// A lista de um projeto grande, que a execução manda sem texto: ela não grava nem apaga documento, só confere e busca. Tudo o que
    /// o índice tem fica na lista, então nada é apagado; o que a leitura mais recente viu de diferente vai com o hash novo e o índice
    /// conta como pendente, que é o que falta à atualização em segundo plano.
    /// </summary>
    internal static IEnumerable<(string Path, string Hash)> WithoutWriting(
        IReadOnlyDictionary<string, string> indexed, IReadOnlyDictionary<string, string>? latest)
    {
        foreach (var (path, hash) in indexed)
            yield return (path, latest is not null && latest.TryGetValue(path, out var current) ? current : hash);
        if (latest is null) yield break;
        foreach (var (path, hash) in latest)
            if (!indexed.ContainsKey(path)) yield return (path, hash);
    }
}
