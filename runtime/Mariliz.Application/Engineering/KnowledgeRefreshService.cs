using System.Collections.Concurrent;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Git;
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
    IClock clock,
    IKnowledgeScanStore? scans = null,
    GitTrackedReader? git = null)
{
    // O formato do índice no Python (SCHEMA_VERSION em intelligence/knowledge/index.py). Entra no resumo das fontes: quando o formato
    // muda, o Python recria as tabelas na próxima gravação, e o resumo antigo não pode dispensar essa gravação.
    public const int IndexSchema = 4;

    // Cada rodada leva até KnowledgeSources.MaxTextChars de texto. Um projeto que não cabe nas rodadas de uma atualização termina
    // parcial e continua na seguinte, de onde o índice parou.
    public const int MaxRounds = 40;

    // O caminho rápido confia no git, que não vê tudo (um arquivo marcado para ele não conferir, um relógio que voltou). Passado este
    // tempo sem reler todos os arquivos, o caminho rápido vira a conferência completa.
    public static readonly TimeSpan ReconcileAfter = TimeSpan.FromHours(24);

    // Muda quando muda o que a leitura decide pelo conteúdo de um arquivo (o teto por arquivo, o detector de segredos) ou o formato do
    // registro: o que foi lido com a regra antiga não vale como "não mudou".
    private static readonly string ScanRules = $"1:{IndexSchema}:{KnowledgeSources.MaxChars}";

    private const string SyncSchema = "ai.knowledge.sync.v1";
    private const string SyncAck = "ai.knowledge.sync.ack.v1";
    private static readonly IReadOnlyDictionary<string, string> NothingIndexed = new Dictionary<string, string>();

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    public KnowledgeRefresh? Last(string projectId) => store.Read(projectId)?.Last;

    public async Task<KnowledgeRefresh> RefreshAsync(string projectId, CancellationToken ct, KnowledgeRefreshMode mode = KnowledgeRefreshMode.Reconcile)
    {
        var root = workspace.RequireRoot(projectId);
        // Dois pedidos do mesmo projeto ao mesmo tempo mandariam o mesmo texto duas vezes; o segundo espera e cai no atalho.
        var gate = _gates.GetOrAdd(projectId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            return await RefreshLockedAsync(projectId, root, mode, ct);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<KnowledgeRefresh> RefreshLockedAsync(string projectId, string root, KnowledgeRefreshMode mode, CancellationToken ct)
    {
        var state = store.Read(projectId);
        var previous = Previous(projectId, state);
        // Antes de abrir qualquer arquivo: o que mudar durante a leitura aparece como mudança na próxima atualização.
        var tree = git is null ? null : await git.ReadAsync(root, ct);
        var known = mode == KnowledgeRefreshMode.Fast ? await KnownAsync(root, previous, tree, ct) : null;
        var reconciledAt = known is null ? clock.UtcNow : previous!.ReconciledAt;

        // A primeira lista sai sem abrir o índice: o registro da leitura anterior diz o que ele tem, e o texto só viaja do que mudou.
        // Assim, um projeto que não mudou não sobe o processo Python. Sem registro, a lista leva texto de tudo o que cabe na rodada; se
        // a última atualização parou no meio, o índice vai ser aberto de qualquer jeito e diz o que já tem.
        var indexed = previous?.Sources
            ?? (state is { Last.Pending: > 0 } ? await runtime.IndexedHashesAsync(projectId, indexRoot, ct) : NothingIndexed);
        var selection = feed.Scan(projectId, root, indexed, known);
        var digest = Digest(selection.Sources);
        if (state is { Last.Pending: 0 } && state.Digest == digest)
        {
            var same = state.Last with { Outcome = KnowledgeRefreshOutcomes.UpToDate, RefreshedAt = clock.UtcNow, Updated = 0, Removed = 0 };
            Remember(projectId, digest, reconciledAt, tree, selection);
            store.Write(projectId, state with { Last = same });
            return same;
        }

        Directory.CreateDirectory(indexRoot);
        var (updated, removed, rounds) = (0, 0, 0);
        JsonObject ack;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            ack = await index.SyncKnowledgeAsync(Request(projectId, selection.Sources), ct);
            if (ack.Text("schema") != SyncAck) throw EngineErrors.AiRuntimeInvalidResponse();
            rounds++;
            var written = Number(ack, "updated");
            updated += written;
            removed += Number(ack, "removed");
            // A primeira rodada parte do que o registro diz; a partir da segunda a lista sai do que o índice tem, então uma rodada sem
            // gravar nada não vai melhorar na próxima.
            if (Number(ack, "pending") == 0 || rounds >= MaxRounds || (rounds > 1 && written == 0)) break;
            // As rodadas seguintes partem do que a primeira leu: só abrem o arquivo cujo texto ainda falta no índice.
            selection = feed.Scan(projectId, root, await runtime.IndexedHashesAsync(projectId, indexRoot, ct),
                new KnowledgeSources.Known(selection.Files.Hashes, selection.Files.Withheld, _ => true, selection.Analysis));
        }

        var pending = Number(ack, "pending");
        var outcome = pending > 0 ? KnowledgeRefreshOutcomes.Partial
            : updated + removed > 0 ? KnowledgeRefreshOutcomes.Updated
            : KnowledgeRefreshOutcomes.UpToDate;
        var result = new KnowledgeRefresh(projectId, outcome, clock.UtcNow, selection.Sources.Count, updated, removed, pending,
            Number(ack, "documents"), Number(ack, "chunks"), Number(ack, "truncated"), ack["valid"]?.GetValue<bool>() is true);
        digest = Digest(selection.Sources);
        // Com fonte pendente, o registro diria que o índice tem o que não tem. O anterior deixa de valer sozinho: o resumo não bate.
        if (pending == 0) Remember(projectId, digest, reconciledAt, tree, selection);
        store.Write(projectId, new KnowledgeRefreshState(digest, result));
        return result;
    }

    // O registro só vale junto do estado que foi gravado com ele, com tudo dentro do índice e lido com as regras de hoje.
    private KnowledgeScan? Previous(string projectId, KnowledgeRefreshState? state) =>
        state is { Last.Pending: 0 } && scans?.ReadScan(projectId) is { } scan && scan.Rules == ScanRules && scan.Digest == state.Digest ? scan : null;

    // O caminho rápido: o git responde só pelos arquivos que rastreia. Um deles não mudou quando está limpo agora, estava limpo na
    // leitura anterior e nenhum commit entre os dois HEADs tocou nele. Todo o resto é relido, inclusive o que o git ignora e o índice
    // aceita. Nulo quando não dá para confiar: a atualização relê tudo.
    private async Task<KnowledgeSources.Known?> KnownAsync(string root, KnowledgeScan? previous, GitTrackedState? tree, CancellationToken ct)
    {
        if (previous?.Head is null || tree is null) return null;
        var age = clock.UtcNow - previous.ReconciledAt;
        if (age < TimeSpan.Zero || age >= ReconcileAfter) return null;
        if (await git!.ChangedBetweenAsync(root, previous.Head, tree.Head, ct) is not { } committed) return null;

        var dirtyBefore = previous.Dirty.ToHashSet(StringComparer.Ordinal);
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var analysis = new List<KnowledgeSources.Source>();
        foreach (var (path, hash) in previous.Sources)
        {
            if (!KnowledgeSources.EngineDocument(path)) files[path] = hash;
            else if (path.StartsWith(ArchitectureAnalysisDocuments.Prefix, StringComparison.Ordinal)) analysis.Add(new KnowledgeSources.Source(path, hash, null));
        }
        // A análise lê também arquivos que o índice não recebe. Só fica a anterior com a pasta de trabalho limpa nas duas leituras e
        // nenhum commit entre elas; com qualquer arquivo em edição, ela é refeita.
        var quiet = committed.Count == 0 && tree.Dirty.Count == 0 && dirtyBefore.Count == 0;
        return new KnowledgeSources.Known(
            files,
            previous.Withheld.ToHashSet(StringComparer.Ordinal),
            path => tree.Tracked.Contains(path) && !tree.Dirty.Contains(path) && !dirtyBefore.Contains(path) && !committed.Contains(path),
            quiet ? analysis : null);
    }

    private void Remember(string projectId, string digest, DateTimeOffset reconciledAt, GitTrackedState? tree, KnowledgeSelection selection)
    {
        if (scans is null) return;
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in selection.Sources) sources[source.Path] = source.Hash;
        scans.WriteScan(projectId, new KnowledgeScan(ScanRules, digest, reconciledAt, tree?.Head,
            tree is null ? [] : [.. tree.Dirty.Order(StringComparer.Ordinal)], sources, [.. selection.Files.Withheld.Order(StringComparer.Ordinal)]));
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
