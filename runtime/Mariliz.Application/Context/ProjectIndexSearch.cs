using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

/// <param name="Path">Arquivo do projeto, ou o nome virtual de uma decisão, de uma referência da Organização ou da análise de arquitetura.</param>
/// <param name="Stale">O arquivo mudou depois da indexação.</param>
/// <param name="IndexedAt">Quando o Spock indexou o arquivo; nulo se o índice não disse.</param>
/// <param name="StaleVia">Arquivos de que este depende (pelo mapa do índice) e que mudaram depois da indexação: o trecho em si não mudou, mas o que ele descreve pode ter mudado. Nada é reindexado por isso.</param>
/// <param name="Score">A nota que a busca deu ao trecho; só se compara com as outras da mesma resposta. Nulo quando o índice não disse.</param>
/// <param name="Channel">O que achou o trecho: <c>lexical</c> (palavras), <c>symbol</c> (declara o nome), <c>fused</c> (os dois) ou <c>relation</c> (puxado pelo mapa). Nulo quando o índice não disse.</param>
public sealed record IndexedHit(IndexedHitKind Kind, string Path, int StartLine, string Heading, bool Stale, string Body, DateTimeOffset? IndexedAt,
    IReadOnlyList<string>? StaleVia = null, double? Score = null, string? Channel = null)
{
    /// <summary>Última linha do trecho no arquivo, contada pelo texto entregue. Nulo nos documentos virtuais (decisão, referência, análise), que não têm linhas de arquivo.</summary>
    public int? EndLine => Kind == IndexedHitKind.File ? StartLine + Body.TrimEnd().Count(letter => letter == '\n') : null;
}

/// <param name="Found">Quantos trechos casaram, antes de conferir cada um contra as regras de agora.</param>
/// <param name="Withheld">Casaram e ficaram de fora: o arquivo saiu das regras de conhecimento, não existe mais ou vem de fonte externa.</param>
/// <param name="Language">O idioma do código e o da pergunta, quando o índice os estimou; nulo sem índice. Nunca muda o que a busca devolve.</param>
/// <param name="Counts">Os candidatos por área, só quando a busca pediu áreas (<see cref="IndexAreaScope"/>) e o índice os contou.</param>
public sealed record IndexSearchResult(bool Indexed, int Found, IReadOnlyList<IndexedHit> Delivered, int Withheld, SearchLanguage? Language = null,
    IndexAreaCounts? Counts = null);

/// <summary>
/// As áreas em que a busca procura. O índice aplica o filtro antes do corte dos melhores: cada área pedida recebe os melhores dela, não o que
/// sobrou do topo do índice inteiro. Pedir as áreas também faz o índice contar os candidatos de cada uma (<see cref="IndexAreaCounts"/>).
/// </summary>
/// <param name="Only">As áreas em que procurar; vazio: o índice inteiro, como na busca de sempre, mas com a contagem por área.</param>
public sealed record IndexAreaScope(IReadOnlyList<IndexedHitKind> Only);

/// <param name="Count">Quantos trechos a busca de texto do índice casa na área, contados até o teto (<see cref="IndexAreaCounts.Window"/>). Exato quando <paramref name="AtLeast"/> é falso.</param>
/// <param name="AtLeast">O teto foi alcançado: há ao menos <paramref name="Count"/> trechos, e o índice parou de contar aí.</param>
public sealed record IndexAreaCount(IndexedHitKind Area, int Count, bool AtLeast);

/// <param name="Window">Até onde o índice conta em cada área; é o teto de <see cref="IndexAreaCount.Count"/>.</param>
public sealed record IndexAreaCounts(int Window, IReadOnlyList<IndexAreaCount> Areas);

/// <param name="Direction"><c>in</c>: o vizinho depende do foco. <c>out</c>: o foco depende do vizinho.</param>
/// <param name="Via">Quantos arquivos do módulo falam com este vizinho.</param>
public sealed record IndexedRelation(string Path, string Kind, string Direction, int Via);

/// <param name="Members">Quantos arquivos o foco tem no índice (um arquivo é um módulo de um só).</param>
/// <param name="Withheld">Vizinhos que ficaram de fora: saíram das regras de conhecimento ou não existem mais.</param>
public sealed record IndexRelations(bool Indexed, int Members, bool Truncated, IReadOnlyList<IndexedRelation> Relations, int Withheld, DateTimeOffset? IndexedAt);

/// <param name="Path">O nome virtual da versão (<c>@release/v1.2.0.md</c>).</param>
/// <param name="Commits">Os commits mais recentes da versão, o mais recente primeiro.</param>
public sealed record IndexedVersion(string Path, string Body, DateTimeOffset? IndexedAt, IReadOnlyList<IndexedHit> Commits);

/// <param name="Total">Quantas versões o índice tem, para dizer o que ficou de fora.</param>
public sealed record IndexVersions(bool Indexed, int Total, IReadOnlyList<IndexedVersion> Versions);

/// <summary>
/// A busca no índice do projeto que a IDE enxerga. O índice pode ter texto de quando as regras eram outras: cada trecho é conferido de novo
/// contra as regras de conhecimento de agora antes de sair. Fontes externas (Jira, GitHub) ficam de fora: a política delas vale para os
/// agentes do Spock, não para a IDE. É a regra única de search_project e da evidência por foco do Context Engine.
/// </summary>
public sealed class ProjectIndexSearch(
    IProjectFilesFactory files, IDecisionStore decisions, IKnowledgeSearchRuntime runtime, string indexRoot, IKnowledgeStore? registry = null,
    SharedKnowledgeAccess? shared = null, SearchExecutionRecorder? executions = null)
{
    private const string SearchSchema = "ai.knowledge.search.v1";
    private const string SearchAck = "ai.knowledge.search.ack.v1";
    // Quantas dependências distintas se conferem contra o disco numa busca: o teto de 10 trechos vezes o corte das dependências de cada um.
    private const int MaxPropagated = 300;

    /// <param name="stacks">As stacks do perfil: uma referência da Organização marcada para outra stack não chega à IDE. Vazio: nada é filtrado.</param>
    /// <param name="touching">Um arquivo do projeto: em vez de buscar pelo texto, devolve os commits indexados que o tocaram (o mais recente primeiro). O índice é o único lido; o git não.</param>
    /// <param name="origin">Quem pediu, para o registro das buscas.</param>
    /// <param name="areas">As áreas em que procurar, com a contagem de candidatos por área na resposta. Nulo: a busca de sempre, sem contagem.</param>
    public async Task<IndexSearchResult> SearchAsync(WorkspaceAuthorizer workspace, string projectId, string query, int limit, IReadOnlyList<string> stacks,
        CancellationToken ct, string? touching = null, SearchOrigin? origin = null, IndexAreaScope? areas = null)
    {
        // Os commits que tocaram um arquivo não são busca por texto: não há canal, posição nem nota para registrar. E um projeto que não foi
        // autorizado não ganha pasta de registro: a recusa sai sem deixar nada no disco.
        if (executions is null || touching is not null || !workspace.IsAuthorized(projectId))
            return (await RunAsync(workspace, projectId, query, limit, stacks, touching, true, ct, areas)).Result;

        var started = Stopwatch.GetTimestamp();
        SearchExecutionDraft Draft(string outcome, string? error, SearchRun? run) => new(projectId, origin ?? SearchOrigin.Unspecified, query, limit, stacks,
            outcome, error, Stopwatch.GetElapsedTime(started), run?.Runtime, run?.Result.Found ?? 0, run?.Result.Withheld ?? 0, run?.Results ?? [], run?.Trace);
        SearchRun done;
        try
        {
            done = await RunAsync(workspace, projectId, query, limit, stacks, touching, true, ct, areas);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            executions.Record(Draft(SearchOutcomes.Failed, ex is EngineException engine ? engine.Code : ex.GetType().Name, null));
            throw;
        }
        var outcome = !done.Result.Indexed ? SearchOutcomes.NotIndexed
            : done.Result.Found == 0 ? SearchOutcomes.Empty
            : done.Result.Delivered.Count == 0 ? SearchOutcomes.Withheld
            : SearchOutcomes.Delivered;
        executions.Record(Draft(outcome, null, done));
        return done.Result;
    }

    /// <summary>
    /// A mesma busca de <see cref="SearchAsync"/>, sem entrar no histórico de buscas nem na trilha de leitura do compartilhado: é a que a
    /// medição do gabarito do projeto usa. As perguntas do gabarito não são uso da busca, e o corpo dos trechos não chega a ninguém.
    /// </summary>
    public async Task<IndexSearchResult> ProbeAsync(WorkspaceAuthorizer workspace, string projectId, string query, int limit, IReadOnlyList<string> stacks,
        CancellationToken ct) =>
        (await RunAsync(workspace, projectId, query, limit, stacks, null, false, ct)).Result;

    /// <param name="Results">O que a conferência fez de cada trecho que o índice devolveu, na ordem dele.</param>
    /// <param name="Runtime">Quanto do tempo foi a ida e a volta ao índice.</param>
    private sealed record SearchRun(IndexSearchResult Result, IReadOnlyList<SearchExecutionResult> Results, JsonObject? Trace, TimeSpan Runtime);

    private async Task<SearchRun> RunAsync(WorkspaceAuthorizer workspace, string projectId, string query, int limit, IReadOnlyList<string> stacks,
        string? touching, bool delivers, CancellationToken ct, IndexAreaScope? areas = null)
    {
        var root = workspace.RequireRoot(projectId);
        var request = new JsonObject
        {
            ["schema"] = SearchSchema,
            ["projectId"] = projectId,
            ["query"] = query,
            ["knowledgeRoot"] = indexRoot,
            ["limit"] = limit
        };
        if (touching is not null) request["touching"] = touching;
        if (stacks.Count > 0)
            request["filters"] = new JsonObject { ["technologies"] = new JsonArray(stacks.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()) };
        if (areas is not null) request["scope"] = ScopeOf(areas);
        var asked = Stopwatch.GetTimestamp();
        var reply = await runtime.SearchKnowledgeAsync(request, ct);
        var runtimeTime = Stopwatch.GetElapsedTime(asked);
        if (reply.Text("schema") != SearchAck || reply["hits"] is not JsonArray rawHits)
            throw EngineErrors.AiRuntimeInvalidResponse();

        // A posição é a do índice, mesmo quando um item vem fora do formato: é por ela que o registro casa cada trecho com o rastro.
        var hits = rawHits.Select((raw, at) => raw is JsonObject item ? Hit.From(item, at + 1) : null).OfType<Hit>().ToList();
        var indexed = reply["indexed"]?.GetValue<bool>() is true;
        var trace = reply["trace"] as JsonObject;
        var language = SearchLanguage.From(reply["language"]);
        var counts = areas is null ? null : AreaCounts(reply["areaCounts"]);
        if (hits.Count == 0) return new SearchRun(new IndexSearchResult(indexed, 0, [], 0, language, counts), [], trace, runtimeTime);

        // Decisões, referências da Organização e a análise de arquitetura não são arquivos do projeto: valem pelo documento que o
        // motor monta hoje. A análise lê o projeto inteiro, então só roda quando um trecho dela veio na busca.
        var analysis = hits.Any(hit => hit.Path.StartsWith(ArchitectureAnalysisDocuments.Prefix, StringComparison.Ordinal))
            ? ArchitectureAnalysisDocuments.For(files.Open(root))
            : [];
        var approved = registry is null ? [] : new ApprovedKnowledgeMemory(workspace, registry, files).Documents(projectId);
        // A biblioteca só vale se o projeto ligou o consumo e a stack bate: o que o índice guarda de antes de desligar ou de despromover é retido.
        var library = shared is null ? null : new SharedKnowledgeMemory(workspace, shared);
        var libraryDocuments = library is not null && hits.Any(hit => hit.Path.StartsWith(SharedKnowledgeMemory.Prefix, StringComparison.Ordinal))
            ? library.Documents(projectId)
            : [];
        var memory = new DecisionMemory(workspace, decisions).Documents(projectId).Concat(approved).Concat(libraryDocuments).Concat(OrganizationReferences.Documents).Concat(analysis)
            .ToDictionary(item => item.Path, item => item.Hash, StringComparer.Ordinal);
        var current = KnowledgeSources.EvaluatePaths(files.Open(root),
                hits.Select(hit => hit.Path).Where(path => !IsVirtual(path) && !path.StartsWith(ExternalKnowledge.Prefix, StringComparison.Ordinal)))
            .Where(item => item.Reason == KnowledgeSources.Exclusion.None)
            .ToDictionary(item => item.Path, item => item.Hash!, StringComparer.Ordinal);

        var delivered = new List<IndexedHit>();
        var positions = new List<int>();
        var results = new List<SearchExecutionResult>();
        var withheld = 0;
        foreach (var hit in hits)
        {
            string? hash;
            // Um commit é imutável: vale o que o índice tem, até a próxima atualização ler o git de novo.
            if (hit.Path.StartsWith(ActivityDocuments.Prefix, StringComparison.Ordinal) || SpockWorkMemory.IsWork(hit.Path)) hash = hit.Hash;
            else if (IsVirtual(hit.Path)) hash = memory.GetValueOrDefault(hit.Path);
            else if (hit.Path.StartsWith(ExternalKnowledge.Prefix, StringComparison.Ordinal)) hash = null;
            else hash = current.GetValueOrDefault(hit.Path);
            if (hash is null)
            {
                withheld++;
                results.Add(new SearchExecutionResult(hit.Position, KindOf(hit.Path), false, null, null, null, false, 0));
                continue;
            }
            delivered.Add(new IndexedHit(KindOf(hit.Path), hit.Path, hit.StartLine, hit.Heading, hash != hit.Hash, hit.Body, hit.IndexedAt, Score: hit.Score, Channel: hit.Channel));
            positions.Add(hit.Position);
        }
        // Cada conhecimento compartilhado que chega a quem perguntou fica na trilha do projeto que perguntou.
        if (delivers) library?.RecordReads(projectId, delivered.Where(hit => hit.Kind == IndexedHitKind.Shared).Select(hit => hit.Path));
        var final = await WithStaleDependenciesAsync(projectId, root, delivered, ct);
        results.AddRange(final.Select((hit, at) =>
            new SearchExecutionResult(positions[at], hit.Kind, true, hit.Path, hit.StartLine, hit.Heading, hit.Stale, hit.StaleVia?.Count ?? 0)));
        return new SearchRun(new IndexSearchResult(indexed, hits.Count, final, withheld, language, counts), [.. results.OrderBy(result => result.Position)], trace, runtimeTime);
    }

    // Mudou um arquivo: quem depende dele (pelo mapa) fica marcado como possivelmente defasado na resposta. Só olha os dependentes diretos dos
    // trechos entregues, e só o que o índice já sabe: nada é reindexado, e sem mapa a resposta sai como estava.
    private async Task<IReadOnlyList<IndexedHit>> WithStaleDependenciesAsync(string projectId, string root, List<IndexedHit> delivered, CancellationToken ct)
    {
        var candidates = delivered.Where(hit => hit.Kind == IndexedHitKind.File && !hit.Stale).Select(hit => hit.Path).Distinct(StringComparer.Ordinal).ToList();
        if (candidates.Count == 0) return delivered;
        if (await new ProjectStructureMap(runtime, indexRoot).DependsAsync(projectId, candidates, ct) is not { Count: > 0 } depends) return delivered;

        var dependencies = depends.Values.SelectMany(items => items).Select(item => item.Path).Distinct(StringComparer.Ordinal).Take(MaxPropagated).ToList();
        var current = KnowledgeSources.EvaluatePaths(files.Open(root), dependencies)
            .Where(item => item.Reason == KnowledgeSources.Exclusion.None).ToDictionary(item => item.Path, item => item.Hash!, StringComparer.Ordinal);
        return [.. delivered.Select(hit =>
        {
            if (hit.Kind != IndexedHitKind.File || hit.Stale || !depends.TryGetValue(hit.Path, out var items)) return hit;
            var changed = items.Where(item => current.TryGetValue(item.Path, out var hash) && hash != item.Hash).Select(item => item.Path).Order(StringComparer.Ordinal).ToList();
            return changed.Count == 0 ? hit : hit with { StaleVia = changed };
        })];
    }

    /// <summary>
    /// As versões do projeto (as tags do git que o índice guarda) e os commits de cada uma, sem arquivo em foco. Só lê o índice. Uma tag e um commit
    /// são registros imutáveis do git, sem autor: valem o que o índice tem até a próxima atualização, como em <see cref="SearchAsync"/>.
    /// </summary>
    /// <param name="question">Vai no pedido só porque o contrato exige um texto; a busca por versão não o usa.</param>
    /// <param name="match">O número que a pergunta nomeia ("1.2"); nulo pede as mais recentes.</param>
    public async Task<IndexVersions> VersionsAsync(WorkspaceAuthorizer workspace, string projectId, string question, string? match, int limit, int commits,
        CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        var releases = new JsonObject { ["commits"] = commits };
        if (match is not null) releases["match"] = match;
        var reply = await runtime.SearchKnowledgeAsync(new JsonObject
        {
            ["schema"] = SearchSchema,
            ["projectId"] = projectId,
            ["query"] = question,
            ["knowledgeRoot"] = indexRoot,
            ["limit"] = limit,
            ["releases"] = releases
        }, ct);
        if (reply.Text("schema") != SearchAck || reply["hits"] is not JsonArray rawHits)
            throw EngineErrors.AiRuntimeInvalidResponse();

        var versions = new List<IndexedVersion>();
        var byRelease = new Dictionary<string, List<IndexedHit>>(StringComparer.Ordinal);
        foreach (var raw in rawHits.OfType<JsonObject>())
        {
            if (Hit.From(raw) is not { } hit) continue;
            if (hit.Path.StartsWith(ReleaseDocuments.Prefix, StringComparison.Ordinal))
            {
                var commitsOf = new List<IndexedHit>();
                byRelease[hit.Path] = commitsOf;
                versions.Add(new IndexedVersion(hit.Path, hit.Body, hit.IndexedAt, commitsOf));
            }
            else if (hit.Path.StartsWith(ActivityDocuments.Prefix, StringComparison.Ordinal) && byRelease.TryGetValue(raw.Text("release"), out var list))
                list.Add(new IndexedHit(IndexedHitKind.Activity, hit.Path, hit.StartLine, hit.Heading, false, hit.Body, hit.IndexedAt));
        }
        var total = reply["versionsTotal"] is JsonValue count && count.TryGetValue<int>(out var number) ? number : versions.Count;
        return new IndexVersions(reply["indexed"]?.GetValue<bool>() is true, total, versions);
    }

    /// <summary>
    /// O mapa estrutural em volta de um arquivo ou pasta: quem depende dele e do que ele depende, do lado de fora do módulo. Só lê o índice. Cada
    /// vizinho é conferido contra as regras de conhecimento de agora (um arquivo que saiu delas, ou que não existe mais, não aparece).
    /// </summary>
    public async Task<IndexRelations> RelationsAsync(WorkspaceAuthorizer workspace, string projectId, string path, CancellationToken ct)
    {
        var root = workspace.RequireRoot(projectId);
        var reply = await runtime.SearchKnowledgeAsync(new JsonObject
        {
            ["schema"] = SearchSchema,
            ["projectId"] = projectId,
            ["query"] = path.Length > 300 ? path[..300] : path,
            ["knowledgeRoot"] = indexRoot,
            ["limit"] = 1,
            ["around"] = path
        }, ct);
        if (reply.Text("schema") != SearchAck || reply["relations"] is not JsonArray raw || reply["members"] is not JsonValue members)
            throw EngineErrors.AiRuntimeInvalidResponse();

        var indexed = reply["indexed"]?.GetValue<bool>() is true;
        var found = raw.OfType<JsonObject>().Select(item => (Path: item.Text("path"), Kind: item.Text("kind"), Direction: item.Text("direction"),
            Via: item["via"] is JsonValue via && via.TryGetValue<int>(out var count) ? count : 1)).Where(item => item.Path.Length > 0).ToList();
        var allowed = KnowledgeSources.EvaluatePaths(files.Open(root), found.Select(item => item.Path))
            .Where(item => item.Reason == KnowledgeSources.Exclusion.None).Select(item => item.Path).ToHashSet(StringComparer.Ordinal);
        var relations = found.Where(item => allowed.Contains(item.Path)).Select(item => new IndexedRelation(item.Path, item.Kind, item.Direction, item.Via)).ToList();
        var stamp = reply.Text("indexedAt");
        DateTimeOffset? indexedAt = stamp.Length > 0 && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
        return new IndexRelations(indexed, members.TryGetValue<int>(out var total) ? total : 0, reply["truncated"]?.GetValue<bool>() is true,
            relations, found.Count - relations.Count, indexedAt);
    }

    public static bool IsVirtual(string path) =>
        path.StartsWith(DecisionMemory.Prefix, StringComparison.Ordinal) || path.StartsWith(OrganizationReferences.Prefix, StringComparison.Ordinal)
        || path.StartsWith(ApprovedKnowledgeMemory.Prefix, StringComparison.Ordinal) || path.StartsWith(SharedKnowledgeMemory.Prefix, StringComparison.Ordinal)
        || path.StartsWith(ArchitectureAnalysisDocuments.Prefix, StringComparison.Ordinal)
        || path.StartsWith(ActivityDocuments.Prefix, StringComparison.Ordinal) || SpockWorkMemory.IsWork(path);

    // O prefixo de caminho de cada área que não é arquivo: o que decide a área de um trecho (KindOf) e o que o índice recebe para filtrar antes do corte.
    private static readonly (IndexedHitKind Kind, string[] Prefixes)[] AreaPrefixes =
    [
        (IndexedHitKind.Decision, [DecisionMemory.Prefix]),
        (IndexedHitKind.Reference, [OrganizationReferences.Prefix]),
        (IndexedHitKind.Knowledge, [ApprovedKnowledgeMemory.Prefix]),
        (IndexedHitKind.Shared, [SharedKnowledgeMemory.Prefix]),
        (IndexedHitKind.Analysis, [ArchitectureAnalysisDocuments.Prefix]),
        (IndexedHitKind.Activity, [ActivityDocuments.Prefix]),
        (IndexedHitKind.Work, [SpockWorkMemory.RunPrefix, SpockWorkMemory.ReviewPrefix, ReleaseDocuments.Prefix])
    ];

    private static IndexedHitKind KindOf(string path)
    {
        foreach (var (kind, prefixes) in AreaPrefixes)
            if (prefixes.Any(prefix => path.StartsWith(prefix, StringComparison.Ordinal))) return kind;
        return IndexedHitKind.File;
    }

    private static string AreaName(IndexedHitKind kind) => kind.ToString().ToLowerInvariant();

    // Arquivo é o que nenhum prefixo reclama: não tem prefixo para mandar, e o índice o conhece pelo nome.
    private static JsonObject ScopeOf(IndexAreaScope scope) => new()
    {
        ["areas"] = new JsonObject(AreaPrefixes.Select(area =>
            KeyValuePair.Create(AreaName(area.Kind), (JsonNode?)new JsonArray(area.Prefixes.Select(prefix => (JsonNode)JsonValue.Create(prefix)!).ToArray())))),
        ["only"] = new JsonArray(scope.Only.Select(kind => (JsonNode)JsonValue.Create(AreaName(kind))!).ToArray())
    };

    private static IndexAreaCounts? AreaCounts(JsonNode? raw)
    {
        if (raw is not JsonObject counts || counts["window"] is not JsonValue window || !window.TryGetValue<int>(out var size) || counts["areas"] is not JsonObject byArea)
            return null;
        var found = new List<IndexAreaCount>();
        foreach (var kind in Enum.GetValues<IndexedHitKind>())
        {
            if (byArea[AreaName(kind)] is not JsonObject item || item["count"] is not JsonValue count || !count.TryGetValue<int>(out var number)) continue;
            found.Add(new IndexAreaCount(kind, number, item["atLeast"]?.GetValue<bool>() is true));
        }
        return new IndexAreaCounts(size, found);
    }

    private sealed record Hit(string Path, string Hash, string Heading, int StartLine, string Body, DateTimeOffset? IndexedAt, int Position, double? Score = null, string? Channel = null)
    {
        public static Hit? From(JsonObject item, int position = 0)
        {
            var path = item.Text("filePath");
            var body = item.Text("body");
            if (path.Length == 0 || body.Length == 0) return null;
            var line = item["startLine"] is JsonValue value && value.TryGetValue<int>(out var number) ? number : 1;
            var stamp = item.Text("indexedAt");
            DateTimeOffset? indexedAt = stamp.Length > 0 && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at) ? at : null;
            var score = item["score"] is JsonValue found && found.TryGetValue<double>(out var rated) && double.IsFinite(rated) ? rated : (double?)null;
            return new Hit(path, item.Text("hash"), item.Text("heading"), line, body, indexedAt, position, score, item.Text("channel") is { Length: > 0 } channel ? channel : null);
        }
    }
}
