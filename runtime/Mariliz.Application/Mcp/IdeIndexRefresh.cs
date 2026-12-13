using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Mcp;

public enum IdeIndexState
{
    NotChecked,
    Current,
    Partial,
    Running,
    Failed
}

/// <summary>
/// A busca do processo que a IDE inicia, com o índice conferido antes. Sem isto, quem usa só a IDE lia o índice da última vez em que o
/// aplicativo esteve aberto. É a mesma atualização do aplicativo (a função que chega aqui usa a mesma lista de fontes e as mesmas regras de
/// conhecimento): duas listas diferentes fariam um processo apagar do índice o que o outro gravou.
/// </summary>
/// <param name="refresh">A atualização do índice de um projeto. Recebe o tempo de vida do processo, não o da busca que a pediu.</param>
/// <param name="lifetime">Encerra a atualização em curso quando o processo da IDE termina.</param>
public sealed class IdeIndexRefresh(
    IKnowledgeSearchRuntime inner,
    Func<string, CancellationToken, Task<KnowledgeRefresh>> refresh,
    IClock clock,
    IAuditLog? audit = null,
    CancellationToken lifetime = default) : IKnowledgeSearchRuntime
{
    public static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(20);
    // O processo da IDE vive enquanto a janela está aberta, às vezes por dias: conferir só na primeira busca deixaria o índice velho de novo.
    public static readonly TimeSpan DefaultRecheck = TimeSpan.FromMinutes(10);
    // O aplicativo aberto ou outra janela da IDE podem estar gravando o mesmo índice: a falha por disputa passa sozinha.
    public static readonly TimeSpan DefaultRetry = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly Dictionary<string, Task<Attempt>> _attempts = new(StringComparer.Ordinal);

    public TimeSpan Wait { get; init; } = DefaultWait;
    internal TimeSpan Recheck { get; init; } = DefaultRecheck;
    internal TimeSpan Retry { get; init; } = DefaultRetry;

    public async Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        if (request["projectId"] is JsonValue value && value.TryGetValue<string>(out var projectId) && projectId.Length > 0)
            await EnsureAsync(projectId, ct);
        return await inner.SearchKnowledgeAsync(request, ct);
    }

    /// <summary>Confere o índice sem buscar - hook de sessão e boot usam o mesmo caminho que a primeira busca MCP.</summary>
    public Task EnsureFreshAsync(string projectId, CancellationToken ct = default) => EnsureAsync(projectId, ct);

    public IdeIndexState State(string projectId)
    {
        Task<Attempt>? work;
        lock (_gate) _attempts.TryGetValue(projectId, out work);
        if (work is null) return IdeIndexState.NotChecked;
        if (!work.IsCompleted) return IdeIndexState.Running;
        if (!work.IsCompletedSuccessfully || work.Result.Last is not { } last) return IdeIndexState.Failed;
        return last.Pending > 0 ? IdeIndexState.Partial : IdeIndexState.Current;
    }

    /// <summary>Força a próxima busca a conferir o índice de novo (ex.: frescor git Behind depois de um fast refresh).</summary>
    public void Invalidate(string projectId)
    {
        lock (_gate) _attempts.Remove(projectId);
    }

    // A busca espera um tempo curto. Passado dele, a atualização continua em segundo plano e a busca responde com o índice que existe.
    private async Task EnsureAsync(string projectId, CancellationToken ct)
    {
        Task<Attempt> work;
        lock (_gate)
        {
            if (!_attempts.TryGetValue(projectId, out work!) || Expired(work))
                _attempts[projectId] = work = Task.Run(() => RunAsync(projectId), CancellationToken.None);
        }
        try
        {
            await work.WaitAsync(Wait, ct);
        }
        catch (TimeoutException)
        {
        }
    }

    private bool Expired(Task<Attempt> work)
    {
        if (!work.IsCompleted) return false;
        if (!work.IsCompletedSuccessfully) return true;
        var attempt = work.Result;
        return clock.UtcNow - attempt.FinishedAt >= (attempt.Last is null ? Retry : Recheck);
    }

    private async Task<Attempt> RunAsync(string projectId)
    {
        var detail = new JsonObject { ["projectId"] = projectId };
        KnowledgeRefresh? last = null;
        try
        {
            last = await refresh(projectId, lifetime);
            detail["outcome"] = last.Outcome;
            detail["documents"] = last.Documents;
            detail["updated"] = last.Updated;
            detail["removed"] = last.Removed;
            detail["pending"] = last.Pending;
        }
        catch (OperationCanceledException)
        {
            // O processo está encerrando: não há o que registrar nem quem leia o resultado.
            return new Attempt(null, clock.UtcNow);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
            detail["outcome"] = "failed";
            if (ex is EngineException engine) detail["errorCode"] = engine.Code;
        }
        audit?.Record(AuditActions.IdeIndexRefreshed, detail);
        return new Attempt(last, clock.UtcNow);
    }

    private sealed record Attempt(KnowledgeRefresh? Last, DateTimeOffset FinishedAt);
}
