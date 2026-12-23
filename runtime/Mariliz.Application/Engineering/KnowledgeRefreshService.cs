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
    GitTrackedReader? git = null,
    GitHistoryReader? history = null)
{
    // O formato do índice no Python (SCHEMA_VERSION em intelligence/knowledge/store.py). Entra no resumo das fontes: quando o formato
    // muda, o Python recria as tabelas na próxima gravação, e o resumo antigo não pode dispensar essa gravação.
    public const int IndexSchema = 12;

    // O resumo dos extratores no Python (REVISION em intelligence/knowledge/extract/__init__.py). Também entra no resumo das fontes: quando
    // uma camada muda de versão, o índice extrai de novo só os arquivos da linguagem dela, e para isso precisa receber o texto deles, que
    // um projeto sem arquivo alterado não reenviaria.
    public const string ExtractorRevision = "6c10da83fa9a";

    // Cada rodada leva até KnowledgeSources.MaxTextChars de texto. Quem segura uma atualização longa é o tempo (BackgroundBudget); as
    // rodadas só impedem um laço sem fim. Um projeto que não cabe termina parcial e continua na seguinte, de onde o índice parou.
    public const int MaxRounds = 400;

    /// <summary>
    /// O orçamento da atualização em segundo plano. É dela, não de quem pediu: a primeira indexação de um projeto grande leva minutos,
    /// e antes só andava enquanto uma execução ou um pedido da tela esperava por ela.
    /// </summary>
    public TimeSpan BackgroundBudget { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Quanto um pedido com alguém esperando aguarda antes de responder que a atualização continua em segundo plano.</summary>
    public TimeSpan ForegroundWait { get; init; } = TimeSpan.FromSeconds(20);

    // O caminho rápido confia no git, que não vê tudo (um arquivo marcado para ele não conferir, um relógio que voltou). Passado este
    // tempo sem reler todos os arquivos, o caminho rápido vira a conferência completa.
    public static readonly TimeSpan ReconcileAfter = TimeSpan.FromHours(24);

    // Muda quando muda o que a leitura decide pelo conteúdo de um arquivo (o teto por arquivo, o detector de segredos) ou o formato do
    // registro: o que foi lido com a regra antiga não vale como "não mudou".
    // 2: o registro passou a dizer até que commit o histórico do git está no índice.
    private static readonly string ScanRules = $"2:{IndexSchema}:{KnowledgeSources.MaxChars}";

    // Quantos commits viajam por pedido ao índice, e quantos documentos um pedido pode mandar apagar.
    private const int ActivityBatch = 200;
    private const int ActivityRemoveBatch = 2_000;

    private const string SyncSchema = "ai.knowledge.sync.v1";
    private const string SyncAck = "ai.knowledge.sync.ack.v1";
    private static readonly IReadOnlyDictionary<string, string> NothingIndexed = new Dictionary<string, string>();

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Live> _live = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _latest = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Detached> _detached = new(StringComparer.Ordinal);

    private sealed record Detached(Task<KnowledgeRefresh> Work, KnowledgeRefreshMode Mode);

    // O que a atualização em curso sabe até agora. As contagens do índice são as da última resposta dele.
    private sealed record Live(DateTimeOffset StartedAt, string Stage, int Sources, int Written, int Pending, int Documents, int Chunks, int Truncated, bool Valid);

    public KnowledgeRefresh? Last(string projectId) => store.Read(projectId)?.Last;

    /// <summary>O que está rodando agora e a última atualização terminada. Não lê arquivo do projeto nem abre o índice.</summary>
    public KnowledgeRefreshStatus Status(string projectId)
    {
        workspace.RequireRoot(projectId);
        var progress = _live.TryGetValue(projectId, out var live)
            ? new KnowledgeRefreshProgress(live.StartedAt, live.Stage, live.Sources, live.Written, live.Pending)
            : null;
        return new KnowledgeRefreshStatus(projectId, progress, Last(projectId));
    }

    /// <summary>
    /// Começa a atualização em segundo plano, com o orçamento dela, ou devolve a que já está rodando. Quem chama decide quanto espera;
    /// desistir de esperar não interrompe o trabalho.
    /// </summary>
    public Task<KnowledgeRefresh> StartDetached(string projectId, KnowledgeRefreshMode mode)
    {
        workspace.RequireRoot(projectId);
        lock (_detached)
        {
            // A conferência completa em curso responde também por quem pediu o caminho rápido; o contrário não.
            if (_detached.TryGetValue(projectId, out var current) && !current.Work.IsCompleted
                && (current.Mode == mode || current.Mode == KnowledgeRefreshMode.Reconcile))
                return current.Work;

            var budget = new CancellationTokenSource(BackgroundBudget);
            var work = Task.Run(() => RefreshAsync(projectId, budget.Token, mode), CancellationToken.None);
            // Ninguém é obrigado a esperar o fim: a falha fica observada aqui.
            _ = work.ContinueWith(done =>
            {
                budget.Dispose();
                _ = done.Exception;
            }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            _detached[projectId] = new Detached(work, mode);
            return work;
        }
    }

    /// <summary>
    /// Para quem tem alguém esperando (a tela, uma rotina): espera a atualização por <see cref="ForegroundWait"/> e, se ela não terminou,
    /// responde com o estado daquela hora e o resultado <see cref="KnowledgeRefreshOutcomes.Running"/>. O trabalho continua.
    /// </summary>
    public async Task<KnowledgeRefresh> RefreshOrContinueAsync(string projectId, CancellationToken ct, KnowledgeRefreshMode mode = KnowledgeRefreshMode.Reconcile)
    {
        var work = StartDetached(projectId, mode);
        try
        {
            return await work.WaitAsync(ForegroundWait, ct);
        }
        catch (TimeoutException)
        {
            return Running(projectId);
        }
    }

    /// <summary>
    /// Para a execução num projeto grande, que não lê o projeto por conta própria: o caminho e o hash de cada fonte na leitura mais
    /// recente. Espera a atualização pelo caminho rápido até <paramref name="wait"/>; nulo quando este processo ainda não leu o projeto
    /// e não há registro de leitura que valha.
    /// </summary>
    public async Task<IReadOnlyDictionary<string, string>?> LatestSourcesAsync(string projectId, TimeSpan wait, CancellationToken ct)
    {
        try
        {
            await StartDetached(projectId, KnowledgeRefreshMode.Fast).WaitAsync(wait, ct);
        }
        catch (Exception ex) when (ex is TimeoutException or EngineException or IOException or UnauthorizedAccessException or HttpRequestException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            // A execução segue com a leitura mais recente que houver; a atualização, se ainda roda, continua.
        }
        return _latest.TryGetValue(projectId, out var latest) ? latest : Previous(projectId, store.Read(projectId))?.Sources;
    }

    private KnowledgeRefresh Running(string projectId)
    {
        var last = Last(projectId);
        return _live.TryGetValue(projectId, out var live)
            ? new KnowledgeRefresh(projectId, KnowledgeRefreshOutcomes.Running, clock.UtcNow, live.Sources, live.Written, 0, live.Pending,
                live.Documents, live.Chunks, live.Truncated, live.Valid)
            // Entre o fim da espera e esta leitura a atualização pode ter acabado ou ainda estar na fila do projeto.
            : new KnowledgeRefresh(projectId, KnowledgeRefreshOutcomes.Running, clock.UtcNow, last?.Sources ?? 0, 0, 0, last?.Pending ?? 0,
                last?.Documents ?? 0, last?.Chunks ?? 0, last?.Truncated ?? 0, last?.Valid ?? true);
    }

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
            _live.TryRemove(projectId, out _);
            gate.Release();
        }
    }

    private async Task<KnowledgeRefresh> RefreshLockedAsync(string projectId, string root, KnowledgeRefreshMode mode, CancellationToken ct)
    {
        var state = store.Read(projectId);
        var live = new Live(clock.UtcNow, KnowledgeRefreshStages.Reading, 0, 0, 0,
            state?.Last.Documents ?? 0, state?.Last.Chunks ?? 0, state?.Last.Truncated ?? 0, state?.Last.Valid ?? true);
        _live[projectId] = live;
        var previous = Previous(projectId, state);
        // Antes de abrir qualquer arquivo: o que mudar durante a leitura aparece como mudança na próxima atualização.
        var tree = git is null ? null : await git.ReadAsync(root, ct);
        var known = mode == KnowledgeRefreshMode.Fast ? await KnownAsync(root, previous, tree, ct) : null;
        var reconciledAt = known is null ? clock.UtcNow : previous!.ReconciledAt;
        var activityHead = previous?.ActivityHead;

        // A primeira lista sai sem abrir o índice: o registro da leitura anterior diz o que ele tem, e o texto só viaja do que mudou.
        // Assim, um projeto que não mudou não sobe o processo Python. Sem registro, a lista leva texto de tudo o que cabe na rodada; se
        // a última atualização parou no meio, o índice vai ser aberto de qualquer jeito e diz o que já tem.
        var indexed = previous?.Sources
            ?? (state is { Last.Pending: > 0 } ? await runtime.IndexedHashesAsync(projectId, indexRoot, ct) : NothingIndexed);
        var selection = feed.Scan(projectId, root, indexed, known);
        Publish(projectId, selection);
        var digest = Digest(selection.Sources);
        if (state is { Last.Pending: 0 } && state.Digest == digest)
        {
            var same = state.Last with { Outcome = KnowledgeRefreshOutcomes.UpToDate, RefreshedAt = clock.UtcNow, Updated = 0, Removed = 0 };
            activityHead = await SyncActivityAsync(projectId, root, tree, activityHead, ct);
            Remember(projectId, digest, reconciledAt, tree, selection, activityHead);
            store.Write(projectId, state with { Last = same });
            return same;
        }

        Directory.CreateDirectory(indexRoot);
        live = live with
        {
            Stage = KnowledgeRefreshStages.Writing,
            Sources = selection.Sources.Count,
            Pending = selection.Sources.Count(source => !indexed.TryGetValue(source.Path, out var hash) || hash != source.Hash)
        };
        _live[projectId] = live;
        var (updated, removed, rounds) = (0, 0, 0);
        JsonObject? ack = null;
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                var answer = await index.SyncKnowledgeAsync(Request(projectId, selection.Sources), ct);
                if (answer.Text("schema") != SyncAck) throw EngineErrors.AiRuntimeInvalidResponse();
                var written = Number(answer, "updated");
                var left = Number(answer, "pending");
                ack = answer;
                rounds++;
                updated += written;
                removed += Number(answer, "removed");
                live = live with
                {
                    Sources = selection.Sources.Count, Written = updated, Pending = left, Documents = Number(answer, "documents"),
                    Chunks = Number(answer, "chunks"), Truncated = Number(answer, "truncated"), Valid = answer["valid"]?.GetValue<bool>() is true
                };
                _live[projectId] = live;
                // A primeira rodada parte do que o registro diz; a partir da segunda a lista sai do que o índice tem, então uma rodada
                // sem gravar nada não vai melhorar na próxima.
                if (left == 0 || rounds >= MaxRounds || (rounds > 1 && written == 0)) break;
                // As rodadas seguintes partem do que a primeira leu: só abrem o arquivo cujo texto ainda falta no índice.
                selection = feed.Scan(projectId, root, await runtime.IndexedHashesAsync(projectId, indexRoot, ct),
                    new KnowledgeSources.Known(selection.Files.Hashes, selection.Files.Withheld, _ => true, selection.Analysis));
                Publish(projectId, selection);
            }
        }
        catch (Exception ex) when (ack is not null && ex is OperationCanceledException or EngineException or HttpRequestException or IOException)
        {
            // O orçamento acabou ou o índice falhou no meio: o que já foi gravado fica, e o estado diz que falta. A próxima atualização
            // parte do índice.
            store.Write(projectId, new KnowledgeRefreshState(Digest(selection.Sources), Result(projectId, selection, ack, updated, removed)));
            throw;
        }

        var result = Result(projectId, selection, ack!, updated, removed);
        digest = Digest(selection.Sources);
        // Com fonte pendente, o registro diria que o índice tem o que não tem. O anterior deixa de valer sozinho: o resumo não bate.
        activityHead = await SyncActivityAsync(projectId, root, tree, activityHead, ct);
        if (result.Pending == 0) Remember(projectId, digest, reconciledAt, tree, selection, activityHead);
        store.Write(projectId, new KnowledgeRefreshState(digest, result));
        return result;
    }

    private KnowledgeRefresh Result(string projectId, KnowledgeSelection selection, JsonObject ack, int updated, int removed)
    {
        var pending = Number(ack, "pending");
        var outcome = pending > 0 ? KnowledgeRefreshOutcomes.Partial
            : updated + removed > 0 ? KnowledgeRefreshOutcomes.Updated
            : KnowledgeRefreshOutcomes.UpToDate;
        return new KnowledgeRefresh(projectId, outcome, clock.UtcNow, selection.Sources.Count, updated, removed, pending,
            Number(ack, "documents"), Number(ack, "chunks"), Number(ack, "truncated"), ack["valid"]?.GetValue<bool>() is true);
    }

    // A leitura mais recente fica na mão para a execução num projeto grande, que não lê o projeto por conta própria.
    private void Publish(string projectId, KnowledgeSelection selection)
    {
        var sources = new Dictionary<string, string>(selection.Sources.Count, StringComparer.Ordinal);
        foreach (var source in selection.Sources) sources[source.Path] = source.Hash;
        _latest[projectId] = sources;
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

    // O histórico do git entra no índice por um escopo próprio, só com o que é novo desde o último commit lido: a lista de fontes dos
    // arquivos não o carrega, e por isso não o apaga. Se o último commit lido deixou de ser ancestral do HEAD (rebase, reset), o
    // histórico é lido de novo e o que sobrou do antigo sai. Quem lê é esta atualização: o ContextEngine só consulta o índice.
    private async Task<string?> SyncActivityAsync(string projectId, string root, GitTrackedState? tree, string? done, CancellationToken ct)
    {
        if (history is null || tree is null || done == tree.Head) return done;
        try
        {
            var incremental = done is not null && await history.IsAncestorAsync(root, done, tree.Head, ct) is true;
            if (await history.ReadAsync(root, tree.Head, incremental ? done : null, ct) is not { } read) return done;

            var documents = read.Commits.Select(ActivityDocuments.Render).ToList();
            var fresh = documents.Select(document => document.Path).ToHashSet(StringComparer.Ordinal);
            var remove = incremental
                ? []
                : (await runtime.IndexedHashesAsync(projectId, indexRoot, ct)).Keys
                    .Where(path => path.StartsWith(ActivityDocuments.Prefix, StringComparison.Ordinal) && !fresh.Contains(path)).Order(StringComparer.Ordinal).ToList();
            var requests = Math.Max((documents.Count + ActivityBatch - 1) / ActivityBatch, (remove.Count + ActivityRemoveBatch - 1) / ActivityRemoveBatch);
            for (var i = 0; i < requests; i++)
            {
                ct.ThrowIfCancellationRequested();
                var answer = await index.SyncKnowledgeAsync(ActivityRequest(projectId,
                    documents.Skip(i * ActivityBatch).Take(ActivityBatch), remove.Skip(i * ActivityRemoveBatch).Take(ActivityRemoveBatch)), ct);
                if (answer.Text("schema") != SyncAck) throw EngineErrors.AiRuntimeInvalidResponse();
            }
            return tree.Head;
        }
        catch (Exception ex) when (ex is EngineException or HttpRequestException or IOException)
        {
            // O histórico é um acréscimo: a atualização dos arquivos não falha por ele, e a próxima lê de onde parou.
            return done;
        }
    }

    private JsonObject ActivityRequest(string projectId, IEnumerable<ActivityDocument> documents, IEnumerable<string> remove)
    {
        var items = new JsonArray();
        foreach (var document in documents)
            items.Add(new JsonObject
            {
                ["path"] = document.Path,
                ["hash"] = document.Hash,
                ["text"] = document.Text,
                ["touches"] = new JsonArray([.. document.Touches.Select(file => (JsonNode)JsonValue.Create(file)!)])
            });
        return new JsonObject
        {
            ["schema"] = SyncSchema,
            ["projectId"] = projectId,
            ["knowledgeRoot"] = indexRoot,
            ["scope"] = "activity",
            ["keep"] = GitHistoryReader.MaxCommits,
            ["remove"] = new JsonArray([.. remove.Select(path => (JsonNode)JsonValue.Create(path)!)]),
            ["sources"] = items
        };
    }

    private void Remember(string projectId, string digest, DateTimeOffset reconciledAt, GitTrackedState? tree, KnowledgeSelection selection, string? activityHead)
    {
        if (scans is null) return;
        var sources = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var source in selection.Sources) sources[source.Path] = source.Hash;
        // A data da leitura só anda quando o histórico chegou a um commit novo: conferir que nada mudou não é ter lido.
        var before = scans.ReadScan(projectId);
        DateTimeOffset? readAt = activityHead is null ? null : before?.ActivityHead == activityHead && before.ActivityReadAt is { } kept ? kept : clock.UtcNow;
        scans.WriteScan(projectId, new KnowledgeScan(ScanRules, digest, reconciledAt, tree?.Head,
            tree is null ? [] : [.. tree.Dirty.Order(StringComparer.Ordinal)], sources, [.. selection.Files.Withheld.Order(StringComparer.Ordinal)], activityHead, readAt));
    }

    private JsonObject Request(string projectId, IReadOnlyList<KnowledgeSources.Source> sources)
    {
        var items = new JsonArray();
        foreach (var source in sources) items.Add(source.ToWire());
        return new JsonObject { ["schema"] = SyncSchema, ["projectId"] = projectId, ["knowledgeRoot"] = indexRoot, ["sources"] = items };
    }

    private static string Digest(IReadOnlyList<KnowledgeSources.Source> sources)
    {
        var text = new StringBuilder().Append(IndexSchema).Append(':').Append(ExtractorRevision).Append('\n');
        foreach (var source in sources.OrderBy(source => source.Path, StringComparer.Ordinal))
            text.Append(source.Path).Append('\0').Append(source.Hash).Append('\n');
        return Hashing.Sha256(text.ToString());
    }

    private static int Number(JsonObject ack, string name) =>
        ack[name] is JsonValue value && value.TryGetValue<int>(out var number) && number >= 0 ? number : throw EngineErrors.AiRuntimeInvalidResponse();
}
