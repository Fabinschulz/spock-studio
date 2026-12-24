using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Context;

public static class MapKinds
{
    public const string Imports = "imports";
    public const string Uses = "uses";
    public const string Tests = "tests";

    public static readonly IReadOnlyList<string> All = [Imports, Uses, Tests];
}

/// <param name="Direction"><c>out</c>: de quem o arquivo depende. <c>in</c>: quem depende dele.</param>
/// <param name="Kind"><c>imports</c>, <c>uses</c> ou <c>tests</c> (um teste que depende de um arquivo de produção).</param>
/// <param name="Confidence">A classe de confiança da relação (<see cref="MapConfidence"/>); vazia quando o índice não a disse.</param>
/// <param name="Candidates">Só em <see cref="MapConfidence.Ambiguous"/>: os arquivos que a mesma chave alcança (no máximo <see cref="MapConfidence.MaxCandidates"/>).</param>
/// <param name="Stale">Só quando a consulta conferiu o trecho no arquivo de hoje: <c>true</c> se ele já não é o que o índice leu. Nulo é "não conferido".</param>
public sealed record MapNeighbor(
    string Path, string Kind, string Direction, string Confidence = "", IReadOnlyList<string>? Candidates = null, bool? Stale = null);

/// <summary>As classes de confiança de uma relação, como o índice as grava (<c>ambiguous</c> é decidida na consulta e nunca vira <c>resolved</c>).</summary>
public static class MapConfidence
{
    public const string Extracted = "extracted";
    public const string Inferred = "inferred";
    public const string Declared = "declared";
    public const string Ambiguous = "ambiguous";
    public const string Broken = "broken";

    /// <summary>O mesmo teto da lista de candidatos no índice (knowledge.graph.MAX_CANDIDATES).</summary>
    public const int MaxCandidates = 5;
}

/// <param name="Hash">O que o índice guarda da dependência: diferente do arquivo de hoje, ela mudou depois da indexação.</param>
public sealed record MapDependency(string Path, string Kind, string Hash);

public sealed record MapLanguage(string Language, int Files);

/// <param name="Line">A primeira linha do trecho que declara o nome.</param>
/// <param name="Heading">O título do trecho (o nome do tipo ou do membro); vazio quando o índice não guardou.</param>
public sealed record MapDefinition(string Path, int Line, string Heading, DateTimeOffset? IndexedAt);

/// <param name="Items">Quem depende do arquivo (<see cref="MapNeighbor.Direction"/> sempre <c>in</c>), com o tipo da relação.</param>
/// <param name="Cut">O índice guarda só os primeiros <see cref="ProjectStructureMap.MaxDependents"/>: há mais do que a lista mostra.</param>
public sealed record MapDependents(IReadOnlyList<MapNeighbor> Items, bool Cut);

/// <param name="DependentsCut">Arquivos com dependentes demais: o índice mostra só os primeiros (<see cref="ProjectStructureMap.MaxDependents"/>).</param>
/// <param name="Links">As arestas dos documentos do motor, por tipo: <c>changes</c> (pull request), <c>violates</c> (análise), <c>anchors</c> (execução ou revisão) e <c>includes</c> (versão).</param>
/// <param name="EdgesCut">Arquivos que passaram do teto de arestas do extrator: o índice guarda só as primeiras.</param>
/// <param name="EdgesDropped">Quantas arestas esse corte tirou, somando os arquivos.</param>
/// <param name="Ambiguous">Relações cuja chave leva a mais de um arquivo (<see cref="MapConfidence.Ambiguous"/>).</param>
public sealed record MapSummary(
    int Files, int Imports, int Uses, int Tests, IReadOnlyList<MapLanguage> Unmapped, int DependentsCut, int Commits, int Touches,
    IReadOnlyDictionary<string, int> Links, int Runs, int Reviews, int Releases, int EdgesCut = 0, int EdgesDropped = 0, int Ambiguous = 0);

/// <param name="Id">A pasta de primeiro nível, como o índice guarda (<c>src/Loja</c>); <c>.</c> para os arquivos da raiz.</param>
/// <param name="Unmapped">Arquivos de linguagem de código que nenhum extrator liga: o mapa não vê as relações deles.</param>
/// <param name="Internal">Relações entre arquivos do próprio módulo.</param>
/// <param name="EdgesCut">Arquivos do módulo cujas arestas o extrator cortou.</param>
public sealed record MapModuleSummary(
    string Id, int Files, int Unmapped, int Internal, DateTimeOffset? IndexedAt, int Commits, int Violations, int Anchored, int PullRequests, int EdgesCut = 0);

/// <param name="Month">O mês no formato <c>aaaa-mm</c>.</param>
public sealed record MapSeriesMonth(string Month, int Commits);

/// <param name="Id">O módulo como no mapa (<c>.</c> para a raiz).</param>
public sealed record MapSeriesModule(string Id, int Total, IReadOnlyList<MapSeriesMonth> Months);

/// <summary>Só contagens: nenhum sha, mensagem, autor ou arquivo de commit sai do índice por aqui.</summary>
/// <param name="Commits">Commits com data, que entram nos meses.</param>
/// <param name="Undated">Commits do índice sem linha de data: ficam fora dos meses.</param>
/// <param name="Documents">Todos os commits do índice, com ou sem data: quem chama compara com o teto da leitura.</param>
/// <param name="ModulesCut">Módulos com commit que ficaram de fora da lista por passar do limite.</param>
public sealed record MapSeries(
    string? From, string? To, int Commits, int Undated, int Documents, IReadOnlyList<MapSeriesMonth> Project, IReadOnlyList<MapSeriesModule> Modules, int ModulesCut);

/// <param name="Count">Quantos pares de arquivos ligam um módulo ao outro por esse tipo de relação.</param>
/// <param name="Ambiguous">Quantos desses pares têm mais de um arquivo como destino possível.</param>
public sealed record MapModuleLink(string Source, string Target, string Kind, int Count, int Ambiguous = 0);

public sealed record MapOverview(IReadOnlyList<MapModuleSummary> Modules, IReadOnlyList<MapModuleLink> Links, int LinksCut);

/// <param name="Degree">Relações do arquivo dentro do módulo e para fora dele.</param>
/// <param name="EdgesDropped">Quantas arestas o teto do extrator tirou deste arquivo (0: nada cortado).</param>
public sealed record MapFile(
    string Path, string Language, DateTimeOffset? IndexedAt, int Degree, bool Test, bool Unmapped, int Commits, int Violations, int Anchored, int PullRequests,
    int EdgesDropped = 0);

/// <param name="Confidence">Como em <see cref="MapNeighbor.Confidence"/>.</param>
/// <param name="Candidates">Só quando <see cref="MapConfidence.Ambiguous"/>: os arquivos que a chave alcança; <paramref name="CandidatesTotal"/> é quantos são de verdade.</param>
public sealed record MapFileLink(
    string Source, string Target, string Kind, string Confidence = "", IReadOnlyList<string>? Candidates = null, int CandidatesTotal = 0);

/// <param name="File">O arquivo do módulo; <paramref name="Module"/> é o módulo do outro lado, e <paramref name="Direction"/> diz se ele depende (<c>out</c>) ou é dependido (<c>in</c>).</param>
public sealed record MapExternalLink(string File, string Module, string Kind, string Direction, int Count);

/// <param name="Members">Quantos arquivos o módulo tem; <paramref name="Files"/> traz só os de maior grau quando <paramref name="Truncated"/>.</param>
public sealed record MapModule(
    string Module, int Members, bool Truncated, IReadOnlyList<MapFile> Files, IReadOnlyList<MapFileLink> Links, IReadOnlyList<MapExternalLink> External);

/// <summary>
/// O mapa estrutural do índice (quem importa, usa ou testa quem), consultado pelo motor. Só lê o que o índice já tem: não sincroniza nem
/// reindexa. O mapa é opcional: sem índice, sem runtime ou com ele fora do ar, a resposta é nula e quem pergunta segue sem ele.
/// </summary>
public sealed class ProjectStructureMap(IKnowledgeSearchRuntime runtime, string indexRoot)
{
    // O mesmo corte do índice (knowledge.graph.MAX_INCOMING): um arquivo usado pelo projeto inteiro mostra só os primeiros.
    public const int MaxDependents = 200;
    private const string SearchSchema = "ai.knowledge.search.v1";
    private const string SearchAck = "ai.knowledge.search.ack.v1";
    /// <summary>Quantos caminhos uma pergunta ao mapa leva (o motor ignora o resto): quem tem mais, como um diff grande, escolhe antes de perguntar.</summary>
    public const int MaxPaths = 100;

    public static readonly IReadOnlyList<string> LinkKinds = ["changes", "violates", "anchors", "includes"];

    /// <param name="projectRoot">A pasta do projeto: com ela o índice confere o trecho de cada relação com o arquivo de hoje e <see cref="MapNeighbor.Stale"/> vem preenchido.</param>
    public async Task<IReadOnlyDictionary<string, IReadOnlyList<MapNeighbor>>?> NeighborsAsync(string projectId, IEnumerable<string> paths, CancellationToken ct, string? projectRoot = null)
    {
        if (await AskAsync(projectId, "neighbors", paths, ct, projectRoot) is not { } graph || graph["neighbors"] is not JsonObject byPath) return null;
        var found = new Dictionary<string, IReadOnlyList<MapNeighbor>>(StringComparer.Ordinal);
        foreach (var (path, node) in byPath)
            if (node is JsonArray items)
                found[path] = [.. items.OfType<JsonObject>().Select(item => new MapNeighbor(
                    item.Text("path"), item.Text("kind"), item.Text("direction"), item.Text("confidence"), Candidates(item), StaleOf(item))).Where(item => item.Path.Length > 0)];
        return found;
    }

    public async Task<IReadOnlyDictionary<string, IReadOnlyList<MapDependency>>?> DependsAsync(string projectId, IEnumerable<string> paths, CancellationToken ct)
    {
        if (await AskAsync(projectId, "depends", paths, ct) is not { } graph || graph["depends"] is not JsonObject byPath) return null;
        var found = new Dictionary<string, IReadOnlyList<MapDependency>>(StringComparer.Ordinal);
        foreach (var (path, node) in byPath)
            if (node is JsonArray items)
                found[path] = [.. items.OfType<JsonObject>().Select(item => new MapDependency(item.Text("path"), item.Text("kind"), item.Text("hash"))).Where(item => item.Path.Length > 0 && item.Hash.Length > 0)];
        return found;
    }

    /// <summary>Onde cada nome de código é declarado (arquivo e linha). Nulo sem índice, sem runtime ou fora do ar.</summary>
    public async Task<IReadOnlyList<MapDefinition>?> DefinitionsAsync(string projectId, IEnumerable<string> names, CancellationToken ct)
    {
        if (await AskAsync(projectId, "definitions", names, ct) is not { } graph || graph["definitions"] is not JsonArray items) return null;
        return [.. items.OfType<JsonObject>().Select(item => new MapDefinition(item.Text("path"), Math.Max(1, Count(item, "line")), item.Text("heading"), Date(item)))
            .Where(item => item.Path.Length > 0)];
    }

    /// <summary>Só quem depende de cada arquivo, sem o que o arquivo usa, e se o índice cortou a lista. Nulo sem índice, sem runtime ou fora do ar.</summary>
    public async Task<IReadOnlyDictionary<string, MapDependents>?> DependentsAsync(string projectId, IEnumerable<string> paths, CancellationToken ct)
    {
        if (await AskAsync(projectId, "dependents", paths, ct) is not { } graph || graph["dependents"] is not JsonObject byPath) return null;
        var found = new Dictionary<string, MapDependents>(StringComparer.Ordinal);
        foreach (var (path, node) in byPath)
            if (node is JsonObject entry && entry["dependents"] is JsonArray items)
                found[path] = new MapDependents(
                    [.. items.OfType<JsonObject>().Select(item => new MapNeighbor(item.Text("path"), item.Text("kind"), "in")).Where(item => item.Path.Length > 0)],
                    Flag(entry, "cut"));
        return found;
    }

    /// <summary>
    /// Quem depende das sementes, até <see cref="ReachQuery.Depth"/> saltos, com a força de cada caminho, as evidências, o que o corte tirou e os pontos
    /// cegos. Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do contrato, como as outras perguntas; sem sementes não pergunta.
    /// Semente ou opção fora do vocabulário lança <see cref="ArgumentException"/>: é erro de quem chama.
    /// </summary>
    /// <param name="projectRoot">A pasta do projeto: com ela a resposta confere cada relação com o arquivo de hoje e <see cref="ReachResult.Stale"/> diz o que mudou.</param>
    public async Task<ReachResult?> ReachAsync(string projectId, IEnumerable<string> seeds, CancellationToken ct, ReachQuery? query = null, string? projectRoot = null)
    {
        var wanted = ReachRequest.Seeds(seeds);
        var asked = query ?? new ReachQuery();
        var options = ReachRequest.Options(asked);
        if (await AskAsync(projectId, "reach", wanted, ct, projectRoot, options) is not { } graph || graph["reach"] is not JsonObject answer) return null;
        var read = ReachResponse.Read(answer);
        // Um motor que não conhece o sentido responderia só quem depende: aceitá-lo diria "não depende de nada".
        return asked.Direction != RelationDirections.In && read is { Dependencies: null } ? null : read;
    }

    /// <summary>
    /// Os caminhos curtos entre dois arquivos, nos sentidos de <see cref="PathsQuery.Direction"/>. Nulo sem índice, sem runtime, fora do ar ou com uma resposta
    /// que não é a do contrato, como as outras perguntas. Caminho fora do formato, os dois iguais ou opção fora do vocabulário lança <see cref="ArgumentException"/>.
    /// </summary>
    /// <param name="projectRoot">A pasta do projeto: com ela cada relação é conferida com o arquivo de hoje.</param>
    public async Task<PathsResult?> BetweenAsync(string projectId, string source, string target, CancellationToken ct, PathsQuery? query = null, string? projectRoot = null)
    {
        var wanted = ReachRequest.Seeds([source, target]);
        if (wanted.Count != 2) throw new ArgumentException("A origem e o destino são dois arquivos diferentes.", nameof(target));
        var options = PathsRequest.Options(query ?? new PathsQuery());
        return await AskAsync(projectId, "between", wanted, ct, projectRoot, options) is { } graph && graph["between"] is JsonObject answer ? PathsResponse.Read(answer) : null;
    }

    /// <summary>Os grupos em ciclo de dependência que contêm algum dos arquivos pedidos. Nulo sem índice, sem runtime, fora do ar ou fora do contrato; sem arquivos não pergunta.</summary>
    public async Task<CyclesResult?> CyclesAsync(string projectId, IEnumerable<string> files, CancellationToken ct)
    {
        var wanted = ReachRequest.Seeds(files);
        return await AskAsync(projectId, "cycles", wanted, ct) is { } graph && graph["cycles"] is JsonObject answer ? PathsResponse.ReadCycles(answer) : null;
    }

    /// <summary>
    /// O grafo de unidades do índice: os módulos (ou, com <see cref="BoundaryQuery.Under"/>, as pastas de uma feature), as ligações entre elas com a classe de
    /// confiança e o trecho de cada aresta de exemplo, os ciclos e os pontos cegos. Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do
    /// contrato, como as outras perguntas. Pasta fora do formato lança <see cref="ArgumentException"/>: é erro de quem chama.
    /// </summary>
    public async Task<BoundaryMap?> BoundariesAsync(string projectId, CancellationToken ct, BoundaryQuery? query = null)
    {
        var options = BoundaryRequest.Options(query ?? new BoundaryQuery());
        return await AskAsync(projectId, "boundaries", [], ct, options: options) is { } graph && graph["boundaries"] is JsonObject answer ? BoundaryResponse.Read(answer) : null;
    }

    /// <summary>
    /// O que pede atenção primeiro: os arquivos de código do projeto, de um módulo (<see cref="AttentionQuery.Module"/>) ou os <paramref name="paths"/> pedidos
    /// (mesmo sem sinal nenhum), do que mais ao que menos pede, com os sinais, a faixa e o texto da regra de cada um, os hubs, os ciclos, o corte e os pontos
    /// cegos. Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do contrato, como as outras perguntas. Sinal fora do vocabulário, módulo
    /// junto de arquivos ou caminho fora do formato lança <see cref="ArgumentException"/>: é erro de quem chama. Lista de arquivos vazia vale como sem lista.
    /// </summary>
    /// <remarks>O motor guarda a resposta por revisão (um pedido igual no mesmo índice não refaz o cálculo): <see cref="AttentionQuery.Top"/> entra na chave.</remarks>
    public async Task<AttentionMap?> AttentionAsync(string projectId, CancellationToken ct, AttentionQuery? query = null, IEnumerable<string>? paths = null)
    {
        IReadOnlyList<string> wanted = paths is null ? [] : ReachRequest.Seeds(paths);
        var options = AttentionRequest.Options(query ?? new AttentionQuery(), wanted.Count > 0);
        return await AskAsync(projectId, "attention", wanted, ct, options: options) is { } graph && graph["attention"] is JsonObject answer ? AttentionResponse.Read(answer) : null;
    }

    /// <summary>
    /// Do que cada módulo é feito: os arquivos de código por linguagem e as relações internas por classe de confiança. Nulo sem índice, sem runtime, fora do ar
    /// ou com uma resposta que não é a do contrato.
    /// </summary>
    public async Task<CompositionMap?> CompositionAsync(string projectId, CancellationToken ct) =>
        await AskAsync(projectId, "composition", [], ct) is { } graph && graph["composition"] is JsonObject answer ? BrainStateResponse.ReadComposition(answer) : null;

    /// <summary>
    /// A revisão atual do grafo, as camadas de extração e, com <paramref name="since"/>, o saldo de relações desde aquela revisão (até
    /// <paramref name="limit"/> em cada lista). Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do contrato.
    /// </summary>
    public async Task<RevisionState?> RevisionAsync(string projectId, int? since, CancellationToken ct, int limit = RevisionLimits.DefaultLimit)
    {
        var options = new JsonObject { ["limit"] = Math.Clamp(limit, 1, RevisionLimits.MaxLimit) };
        if (since is { } from) options["since"] = Math.Clamp(from, 0, RevisionLimits.MaxSince);
        return await AskAsync(projectId, "revision", [], ct, options: options) is { } graph && graph["revision"] is JsonObject answer ? BrainStateResponse.ReadRevision(answer) : null;
    }

    /// <summary>
    /// Os pontos de entrada que o código declara (telas, rotas e endpoints), do projeto ou só dos arquivos e pastas de <paramref name="paths"/>, com a
    /// evidência de cada um, o corte e os pontos cegos. Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do contrato, como as outras
    /// perguntas. Caminho fora do formato lança <see cref="ArgumentException"/>: é erro de quem chama.
    /// </summary>
    /// <param name="projectRoot">A pasta do projeto: com ela cada declaração é conferida com o arquivo de hoje e <see cref="EntryPointMap.Stale"/> diz o que mudou.</param>
    public async Task<EntryPointMap?> EntryPointsAsync(
        string projectId, CancellationToken ct, IEnumerable<string>? paths = null, int limit = EntryPointLimits.DefaultLimit, string? projectRoot = null)
    {
        IReadOnlyList<string> wanted = paths is null ? [] : ReachRequest.Seeds(paths);
        var options = new JsonObject { ["limit"] = Math.Clamp(limit, 1, EntryPointLimits.MaxLimit) };
        return await AskAsync(projectId, "entryPoints", wanted, ct, projectRoot, options) is { } graph && graph["entryPoints"] is JsonObject answer
            ? EntryPointResponse.Read(answer)
            : null;
    }

    /// <summary>
    /// As capacidades candidatas do projeto (uma por ponto de entrada que renderiza ou responde), ou só as de <paramref name="paths"/>: arquivos ou pastas que
    /// declaram o ponto de entrada ou de onde o fecho parte. Cada uma vem com as contagens do fecho e dos testes; os arquivos vêm em <see cref="CapabilityAsync"/>.
    /// Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do contrato, como as outras perguntas. Caminho fora do formato lança
    /// <see cref="ArgumentException"/>: é erro de quem chama.
    /// </summary>
    /// <param name="projectRoot">A pasta do projeto: com ela a declaração de cada ponto de entrada é conferida com o arquivo de hoje.</param>
    public async Task<CapabilityMap?> CapabilitiesAsync(
        string projectId, CancellationToken ct, IEnumerable<string>? paths = null, int limit = CapabilityLimits.DefaultLimit, string? projectRoot = null)
    {
        IReadOnlyList<string> wanted = paths is null ? [] : ReachRequest.Seeds(paths);
        var options = new JsonObject { ["limit"] = Math.Clamp(limit, 1, CapabilityLimits.MaxLimit) };
        return await AskAsync(projectId, "capabilities", wanted, ct, projectRoot, options) is { } graph && graph["capabilities"] is JsonObject answer
            ? CapabilityResponse.Read(answer)
            : null;
    }

    /// <summary>
    /// A capacidade de um ponto de entrada, com os arquivos do fecho (até <paramref name="maxFiles"/>) e os testes que o tocam. Ponto de entrada que o índice
    /// não tem devolve a lista vazia com o ponto cego que diz isso; nulo é só "sem mapa". Id que não é de ponto de entrada lança <see cref="ArgumentException"/>.
    /// </summary>
    /// <param name="projectRoot">A pasta do projeto: com ela a declaração e o trecho de cada relação listada são conferidos com o arquivo de hoje.</param>
    public async Task<CapabilityMap?> CapabilityAsync(
        string projectId, string entryPointId, CancellationToken ct, int maxFiles = CapabilityLimits.DefaultFiles, string? projectRoot = null)
    {
        var options = new JsonObject
        {
            ["entryPoint"] = CapabilityRequest.EntryPointId(entryPointId),
            ["maxFiles"] = Math.Clamp(maxFiles, 1, CapabilityLimits.MaxFiles)
        };
        return await AskAsync(projectId, "capabilities", [], ct, projectRoot, options) is { } graph && graph["capabilities"] is JsonObject answer
            ? CapabilityResponse.Read(answer)
            : null;
    }

    /// <summary>
    /// Para cada arquivo de <paramref name="files"/>, os pontos de entrada cujo fecho o contém (até <paramref name="limit"/> por arquivo) e a capacidade candidata
    /// de cada um: o fecho de <see cref="CapabilitiesAsync"/> lido ao contrário, sem travessia nova. Um arquivo do núcleo comum cuja lista passaria do teto vem só
    /// com a contagem. Nulo sem índice, sem runtime, fora do ar ou com uma resposta que não é a do contrato; sem arquivos não pergunta. Caminho fora do formato
    /// lança <see cref="ArgumentException"/>: é erro de quem chama.
    /// </summary>
    /// <param name="projectRoot">A pasta do projeto: com ela a declaração de cada ponto de entrada listado é conferida com o arquivo de hoje.</param>
    public async Task<EntryReachMap?> EntryReachAsync(
        string projectId, IEnumerable<string> files, CancellationToken ct, int limit = EntryReachLimits.DefaultLimit, string? projectRoot = null)
    {
        var wanted = ReachRequest.Seeds(files);
        var options = new JsonObject { ["limit"] = Math.Clamp(limit, 1, EntryReachLimits.MaxLimit) };
        return await AskAsync(projectId, "entryReach", wanted, ct, projectRoot, options) is { } graph && graph["entryReach"] is JsonObject answer
            ? EntryReachResponse.Read(answer)
            : null;
    }

    public async Task<MapSummary?> SummaryAsync(string projectId, CancellationToken ct)
    {
        if (await AskAsync(projectId, "summary", [], ct) is not { } graph || graph["relations"] is not JsonObject relations) return null;
        var unmapped = graph["unmapped"] is JsonArray items
            ? [.. items.OfType<JsonObject>().Select(item => new MapLanguage(item.Text("language"), Count(item, "files"))).Where(item => item.Language.Length > 0)]
            : new List<MapLanguage>();
        var links = graph["links"] as JsonObject ?? new JsonObject();
        return new MapSummary(Count(graph, "files"), Count(relations, MapKinds.Imports), Count(relations, MapKinds.Uses), Count(relations, MapKinds.Tests),
            unmapped, Count(graph, "dependentsCut"), Count(graph, "commits"), Count(graph, "touches"),
            LinkKinds.ToDictionary(kind => kind, kind => Count(links, kind), StringComparer.Ordinal),
            Count(graph, "runs"), Count(graph, "reviews"), Count(graph, "releases"),
            Count(graph, "edgesCut"), Count(graph, "edgesDropped"), Count(graph, "ambiguous"));
    }

    /// <summary>Os módulos do projeto e o que liga um ao outro. Nulo sem índice, sem runtime ou fora do ar.</summary>
    public async Task<MapOverview?> OverviewAsync(string projectId, CancellationToken ct)
    {
        if (await AskAsync(projectId, "snapshot", [], ct) is not { } graph || graph["modules"] is not JsonArray modules) return null;
        return new MapOverview(
            [.. modules.OfType<JsonObject>().Select(ModuleOf).Where(item => item.Id.Length > 0)],
            [.. Objects(graph, "links").Select(item => new MapModuleLink(item.Text("source"), item.Text("target"), item.Text("kind"), Count(item, "count"), Count(item, "ambiguous"))).Where(item => item.Source.Length > 0 && item.Target.Length > 0)],
            Count(graph, "linksCut"));
    }

    /// <summary>Commits por mês, do projeto e de cada módulo. Nulo sem índice, sem runtime ou fora do ar.</summary>
    public async Task<MapSeries?> SeriesAsync(string projectId, CancellationToken ct)
    {
        if (await AskAsync(projectId, "series", [], ct) is not { } graph || graph["project"] is not JsonArray project) return null;
        return new MapSeries(
            graph.Text("from") is { Length: > 0 } from ? from : null, graph.Text("to") is { Length: > 0 } to ? to : null,
            Count(graph, "commits"), Count(graph, "undated"), Count(graph, "documents"), Months(project),
            [.. Objects(graph, "modules").Select(item => new MapSeriesModule(item.Text("id"), Count(item, "total"), Months(item["months"] as JsonArray))).Where(item => item.Id.Length > 0)],
            Count(graph, "modulesCut"));
    }

    private static IReadOnlyList<MapSeriesMonth> Months(JsonArray? items) =>
        items is null ? [] : [.. items.OfType<JsonObject>().Select(item => new MapSeriesMonth(item.Text("month"), Count(item, "commits"))).Where(item => item.Month.Length > 0)];

    /// <summary>Os arquivos de um módulo (<c>.</c> é a raiz) e as relações deles. Módulo que o índice não conhece volta sem arquivos.</summary>
    public async Task<MapModule?> ModuleAsync(string projectId, string module, CancellationToken ct)
    {
        if (await AskAsync(projectId, "snapshot", [module], ct) is not { } graph || graph["files"] is not JsonArray files) return null;
        return new MapModule(
            module, Count(graph, "members"), graph["truncated"] is JsonValue truncated && truncated.TryGetValue<bool>(out var cut) && cut,
            [.. files.OfType<JsonObject>().Select(FileOf).Where(item => item.Path.Length > 0)],
            [.. Objects(graph, "links").Select(item => new MapFileLink(item.Text("source"), item.Text("target"), item.Text("kind"), item.Text("confidence"), Candidates(item), Count(item, "candidatesTotal")))
                .Where(item => item.Source.Length > 0 && item.Target.Length > 0)],
            [.. Objects(graph, "external").Select(item => new MapExternalLink(item.Text("file"), item.Text("module"), item.Text("kind"), item.Text("direction"), Count(item, "count"))).Where(item => item.File.Length > 0 && item.Module.Length > 0)]);
    }

    private static MapModuleSummary ModuleOf(JsonObject item) =>
        new(item.Text("id"), Count(item, "files"), Count(item, "unmapped"), Count(item, "internal"), Date(item), Count(item, "commits"), Count(item, "violations"), Count(item, "anchored"), Count(item, "pullRequests"),
            Count(item, "edgesCut"));

    private static MapFile FileOf(JsonObject item) =>
        new(item.Text("path"), item.Text("language"), Date(item), Count(item, "degree"), Flag(item, "test"), Flag(item, "unmapped"), Count(item, "commits"), Count(item, "violations"), Count(item, "anchored"), Count(item, "pullRequests"),
            Count(item, "edgesDropped"));

    // Só quando a relação é ambígua; o índice já limita a lista, e o motor não repassa mais do que o teto do contrato.
    private static IReadOnlyList<string> Candidates(JsonObject item) =>
        item["candidates"] is JsonArray list
            ? [.. list.Select(node => node is JsonValue value && value.TryGetValue<string>(out var path) ? path : "").Where(path => path.Length > 0).Take(MapConfidence.MaxCandidates)]
            : [];

    private static bool? StaleOf(JsonObject item) => item["stale"] is JsonValue value && value.TryGetValue<bool>(out var stale) ? stale : null;

    private static IEnumerable<JsonObject> Objects(JsonObject node, string name) => node[name] is JsonArray items ? items.OfType<JsonObject>() : [];

    private static bool Flag(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static DateTimeOffset? Date(JsonObject node) => DateTimeOffset.TryParse(node.Text("indexedAt"), out var at) ? at : null;

    /// <param name="options">As opções da operação, no objeto que o contrato nomeia como ela (<c>graph.reach</c>).</param>
    private async Task<JsonObject?> AskAsync(
        string projectId, string op, IEnumerable<string> paths, CancellationToken ct, string? projectRoot = null, JsonObject? options = null)
    {
        var wanted = paths.Distinct(StringComparer.Ordinal).Take(MaxPaths).ToList();
        if (op is not ("summary" or "snapshot" or "series" or "boundaries" or "attention" or "composition" or "revision" or "entryPoints" or "capabilities") && wanted.Count == 0) return null;
        var graph = new JsonObject { ["op"] = op };
        if (wanted.Count > 0) graph["paths"] = new JsonArray([.. wanted.Select(path => (JsonNode)JsonValue.Create(path)!)]);
        if (op is "neighbors" or "reach" or "between" or "entryPoints" or "capabilities" or "entryReach" && projectRoot is { Length: > 0 and <= 1000 }) graph["root"] = projectRoot;
        if (options is not null) graph[op] = options;
        try
        {
            var reply = await runtime.SearchKnowledgeAsync(new JsonObject
            {
                ["schema"] = SearchSchema, ["projectId"] = projectId, ["query"] = "mapa", ["knowledgeRoot"] = indexRoot, ["limit"] = 1, ["graph"] = graph
            }, ct);
            // Quem perguntou não confia numa resposta que não é a do contrato, nem num índice que ainda não existe.
            return reply.Text("schema") == SearchAck && reply["indexed"]?.GetValue<bool>() is true && reply["graph"] is JsonObject answer ? answer : null;
        }
        catch (Exception ex) when (ex is EngineException or HttpRequestException or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    private static int Count(JsonObject node, string name) =>
        node[name] is JsonValue value && value.TryGetValue<int>(out var number) && number >= 0 ? number : 0;
}
