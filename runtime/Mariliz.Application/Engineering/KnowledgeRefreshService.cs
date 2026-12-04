using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Engineering;

// Atualiza o índice do projeto sem depender de um fluxo: antes, o índice só mudava de carona quando uma execução começava, e um
// projeto recém-aberto ou mudado com o aplicativo fechado respondia buscas com o que tinha (ou com nada).
public sealed class KnowledgeRefreshService(
    WorkspaceAuthorizer workspace,
    KnowledgeFeed feed,
    IAiRuntime runtime,
    IKnowledgeIndexRuntime index,
    IKnowledgeRefreshStore store,
    string indexRoot,
    IClock clock)
{
    // O formato do índice no Python (SCHEMA_VERSION em intelligence/knowledge/index.py). Entra no resumo das fontes: quando o formato
    // muda, o Python recria as tabelas na próxima gravação, e o resumo antigo não pode dispensar essa gravação.
    public const int IndexSchema = 3;

    // Cada rodada leva até KnowledgeSources.MaxTextChars de texto. O teto cobre o maior projeto aceito (MaxFiles x MaxChars) com folga.
    public const int MaxRounds = 40;

    private const string SyncSchema = "ai.knowledge.sync.v1";
    private const string SyncAck = "ai.knowledge.sync.ack.v1";
    private static readonly IReadOnlyDictionary<string, string> NothingIndexed = new Dictionary<string, string>();

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    public KnowledgeRefresh? Last(string projectId) => store.Read(projectId)?.Last;

    public async Task<KnowledgeRefresh> RefreshAsync(string projectId, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        // Dois pedidos do mesmo projeto ao mesmo tempo mandariam o mesmo texto duas vezes; o segundo espera e cai no atalho.
        var gate = _gates.GetOrAdd(projectId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            return await RefreshLockedAsync(projectId, root, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<KnowledgeRefresh> RefreshLockedAsync(string projectId, string root, CancellationToken ct)
    {
        // A primeira lista sai sem consultar o índice: serve para o resumo e, se algo mudou, já é a primeira rodada. Assim, abrir um
        // projeto que não mudou não sobe o processo Python.
        var sources = feed.Select(projectId, root, NothingIndexed);
        var digest = Digest(sources);
        if (store.Read(projectId) is { Last.Pending: 0 } known && known.Digest == digest)
        {
            var same = known.Last with { Outcome = KnowledgeRefreshOutcomes.UpToDate, RefreshedAt = clock.UtcNow, Updated = 0, Removed = 0 };
            store.Write(projectId, known with { Last = same });
            return same;
        }

        Directory.CreateDirectory(indexRoot);
        var (updated, removed, rounds) = (0, 0, 0);
        JsonObject ack;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            ack = await index.SyncKnowledgeAsync(Request(projectId, sources), ct);
            if (ack.Text("schema") != SyncAck) throw EngineErrors.AiRuntimeInvalidResponse();
            rounds++;
            var written = Number(ack, "updated");
            updated += written;
            removed += Number(ack, "removed");
            // A primeira rodada pode gastar o orçamento com texto que o índice já tinha; a partir da segunda a lista sai do que o
            // índice tem, então uma rodada sem gravar nada não vai melhorar na próxima.
            if (Number(ack, "pending") == 0 || rounds >= MaxRounds || (rounds > 1 && written == 0)) break;
            sources = feed.Select(projectId, root, await runtime.IndexedHashesAsync(projectId, indexRoot, ct));
        }

        var pending = Number(ack, "pending");
        var outcome = pending > 0 ? KnowledgeRefreshOutcomes.Partial
            : updated + removed > 0 ? KnowledgeRefreshOutcomes.Updated
            : KnowledgeRefreshOutcomes.UpToDate;
        var result = new KnowledgeRefresh(projectId, outcome, clock.UtcNow, sources.Count, updated, removed, pending,
            Number(ack, "documents"), Number(ack, "chunks"), Number(ack, "truncated"), ack["valid"]?.GetValue<bool>() is true);
        store.Write(projectId, new KnowledgeRefreshState(Digest(sources), result));
        return result;
    }

    private JsonObject Request(string projectId, IReadOnlyList<KnowledgeSources.Source> sources)
    {
        var items = new JsonArray();
        foreach (var source in sources)
        {
            var item = new JsonObject { ["path"] = source.Path, ["hash"] = source.Hash };
            if (source.Text is not null) item["text"] = source.Text;
            items.Add(item);
        }
        return new JsonObject { ["schema"] = SyncSchema, ["projectId"] = projectId, ["knowledgeRoot"] = indexRoot, ["sources"] = items };
    }

    private static string Digest(IReadOnlyList<KnowledgeSources.Source> sources)
    {
        var text = new StringBuilder().Append(IndexSchema).Append('\n');
        foreach (var source in sources.OrderBy(source => source.Path, StringComparer.Ordinal))
            text.Append(source.Path).Append('\0').Append(source.Hash).Append('\n');
        return Hashing.Sha256(text.ToString());
    }

    private static int Number(JsonObject ack, string name) =>
        ack[name] is JsonValue value && value.TryGetValue<int>(out var number) && number >= 0 ? number : throw EngineErrors.AiRuntimeInvalidResponse();
}
