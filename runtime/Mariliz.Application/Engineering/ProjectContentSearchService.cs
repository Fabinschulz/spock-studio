using System.Text.Json.Serialization;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Engineering;

/// <param name="Path">Arquivo do projeto que tem o trecho.</param>
/// <param name="StartLine">Onde o trecho começa no arquivo.</param>
/// <param name="Heading">O título do trecho (a função, a classe, a seção) quando o índice o guarda.</param>
/// <param name="Stale">O arquivo mudou depois da indexação: o trecho pode já não existir como está.</param>
/// <param name="Kind">A área de onde o trecho vem, como em <see cref="ProjectExcerpt"/>; <c>file</c> quando a busca não pediu outras áreas.</param>
public sealed record ContentSearchHit(string Path, int StartLine, string Heading, bool Stale, string Kind = "file");

/// <param name="State"><c>read</c>, <c>unavailable</c> ou <c>notIndexed</c>, como em <see cref="ProjectKnowledgeMap"/>.</param>
/// <param name="Found">Quantos trechos de arquivo casaram e foram entregues.</param>
/// <param name="Withheld">Casaram e ficaram de fora: o arquivo saiu das regras de conhecimento, não existe mais ou é de fonte externa.</param>
/// <param name="LanguageNote">Aviso de que a pergunta parece estar num idioma e o código do projeto em outro; nulo quando não há o que avisar. Não muda o que a busca devolve.</param>
/// <param name="Counts">Os candidatos de cada área; só vai na resposta de uma busca que pediu áreas e que o índice conseguiu contar.</param>
public sealed record ProjectContentSearch(string ProjectId, string State, int Found, int Withheld, IReadOnlyList<ContentSearchHit> Hits, string? LanguageNote = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentSearchCounts? Counts = null);

/// <param name="Area">A área, pelo nome que cada trecho leva em <c>kind</c>.</param>
/// <param name="Count">Quantos trechos a busca de texto do índice casa na área, contados até <see cref="ContentSearchCounts.Window"/>. É o que o índice contou, sem a conferência de cada trecho contra as regras de agora (<c>withheld</c>).</param>
/// <param name="AtLeast">O teto foi alcançado: há ao menos <paramref name="Count"/> trechos na área, e o índice parou de contar aí.</param>
public sealed record ContentAreaCount(string Area, int Count, bool AtLeast);

/// <param name="Window">O teto da contagem de cada área: o índice conta até <c>Window</c> trechos em cada uma.</param>
public sealed record ContentSearchCounts(int Window, IReadOnlyList<ContentAreaCount> Areas);

/// <param name="Kind">De onde o trecho vem: <c>file</c>, <c>decision</c>, <c>reference</c>, <c>analysis</c>, <c>activity</c>, <c>knowledge</c>, <c>shared</c> ou <c>work</c>.</param>
/// <param name="EndLine">Última linha do trecho no arquivo; nulo no que não é arquivo do projeto.</param>
/// <param name="Body">O texto do trecho, cortado em <see cref="ProjectContentSearchService.MaxExcerptChars"/> e sem linha com cara de segredo.</param>
public sealed record ProjectExcerpt(string Kind, string Path, int StartLine, int? EndLine, string Heading, bool Stale, string Body, bool Truncated);

/// <param name="State"><c>read</c> ou <c>notIndexed</c>.</param>
public sealed record ProjectExcerpts(string ProjectId, string Query, string State, int Found, int Withheld, IReadOnlyList<ProjectExcerpt> Excerpts, string? LanguageNote = null);

/// <summary>
/// A busca por conteúdo do mapa do projeto: os trechos de arquivo do índice que casam com o texto, para a tela marcar no mapa. É a mesma busca da IDE
/// (<see cref="ProjectIndexSearch"/>), com a mesma conferência de cada trecho contra as regras de conhecimento de agora; daqui só saem arquivos do
/// projeto, sem o corpo do trecho. Só lê o índice e não liga a inteligência local para responder.
/// </summary>
public sealed class ProjectContentSearchService(WorkspaceAuthorizer workspace, IAiRuntime runtime, ProjectIndexSearch search)
{
    public const int MaxQueryLength = 200;

    // O teto de trechos da busca do índice (SEARCH_MAX_LIMIT do Python): a tela recebe os melhores, não a lista inteira.
    public const int Limit = 10;

    // O que cabe no resultado de uma leitura da conversa (ConversationTurnService.MaxToolResultChars) sem cortar o último trecho no meio.
    public const int MaxExcerpts = 5;
    public const int MaxExcerptChars = 800;

    /// <summary>
    /// Áreas que a busca aceita, pelo nome que cada trecho leva em <c>kind</c>. Sem <paramref name="areas"/>, só arquivos do projeto (o que o mapa marca), escolhidos
    /// entre os <see cref="Limit"/> melhores do índice inteiro. Com elas, o índice filtra antes do corte: cada área pedida recebe os <see cref="Limit"/> melhores dela,
    /// e a resposta traz a contagem de cada área (<see cref="ProjectContentSearch.Counts"/>). Pedir todas as áreas é não filtrar: o topo do índice inteiro,
    /// sem os commits, que só aparecem quando a área de histórico é pedida sem as outras ou junto de alguma delas.
    /// </summary>
    public static readonly IReadOnlyList<string> Areas = [.. Enum.GetNames<IndexedHitKind>().Select(name => name.ToLowerInvariant())];

    public async Task<ProjectContentSearch> SearchAsync(string projectId, string query, CancellationToken ct, IReadOnlyList<string>? areas = null)
    {
        workspace.RequireRoot(projectId);
        var text = query.Trim();
        if (text.Length is 0 or > MaxQueryLength)
            throw new EngineException("INVALID_ARGUMENT", $"A busca precisa ter de 1 a {MaxQueryLength} caracteres.");
        var wanted = areas is { Count: > 0 } ? areas.Select(area => area.Trim().ToLowerInvariant()).ToHashSet(StringComparer.Ordinal) : ["file"];
        if (wanted.FirstOrDefault(area => !Areas.Contains(area)) is { } unknown)
            throw new EngineException("INVALID_ARGUMENT", $"A área '{unknown}' não existe na busca.");
        if (runtime.Probe() != "ready") return Empty(projectId, KnowledgeMapStates.Unavailable);

        var scope = areas is { Count: > 0 } ? new IndexAreaScope(wanted.Count == Areas.Count ? [] : [.. Enum.GetValues<IndexedHitKind>().Where(kind => wanted.Contains(AreaName(kind)))]) : null;
        var found = await search.SearchAsync(workspace, projectId, text, Limit, [], ct, origin: new SearchOrigin(SearchOrigins.AppSearch), areas: scope);
        if (!found.Indexed) return Empty(projectId, KnowledgeMapStates.NotIndexed);
        var hits = found.Delivered.Where(hit => wanted.Contains(AreaName(hit.Kind)))
            .Select(hit => new ContentSearchHit(hit.Path, hit.StartLine, hit.Heading, hit.Stale, AreaName(hit.Kind))).ToList();
        var counts = found.Counts is { } window
            ? new ContentSearchCounts(window.Window, [.. window.Areas.Select(item => new ContentAreaCount(AreaName(item.Area), item.Count, item.AtLeast))])
            : null;
        return new ProjectContentSearch(projectId, KnowledgeMapStates.Read, hits.Count, found.Withheld, hits, CodeLanguages.MismatchNote(found.Language), counts);
    }

    private static string AreaName(IndexedHitKind kind) => kind.ToString().ToLowerInvariant();

    /// <summary>
    /// A mesma busca, com o corpo dos trechos: é o que a conversa da Home lê para responder sobre o código, a documentação e as decisões.
    /// Diferente da busca do mapa, liga a inteligência local se preciso (quem pergunta espera a resposta) e traz também o que não é arquivo.
    /// </summary>
    public async Task<ProjectExcerpts> ExcerptsAsync(string projectId, string query, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        var text = query.Trim();
        if (text.Length is 0 or > MaxQueryLength)
            throw new EngineException("INVALID_ARGUMENT", $"A busca precisa ter de 1 a {MaxQueryLength} caracteres.");

        var found = await search.SearchAsync(workspace, projectId, text, MaxExcerpts, [], ct, origin: new SearchOrigin(SearchOrigins.AppConversation));
        if (!found.Indexed) return new ProjectExcerpts(projectId, text, KnowledgeMapStates.NotIndexed, 0, 0, []);
        var excerpts = found.Delivered.Select(hit =>
        {
            var body = SecretScanner.RedactLines(hit.Body.Trim());
            var cut = body.Length > MaxExcerptChars;
            return new ProjectExcerpt(hit.Kind.ToString().ToLowerInvariant(), hit.Path, hit.StartLine, hit.EndLine, hit.Heading, hit.Stale,
                cut ? body[..MaxExcerptChars] : body, cut);
        }).ToList();
        return new ProjectExcerpts(projectId, text, KnowledgeMapStates.Read, found.Found, found.Withheld, excerpts, CodeLanguages.MismatchNote(found.Language));
    }

    private static ProjectContentSearch Empty(string projectId, string state) => new(projectId, state, 0, 0, []);
}
