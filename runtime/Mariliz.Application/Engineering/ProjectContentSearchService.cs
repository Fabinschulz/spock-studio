using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Engineering;

/// <param name="Path">Arquivo do projeto que tem o trecho.</param>
/// <param name="StartLine">Onde o trecho começa no arquivo.</param>
/// <param name="Heading">O título do trecho (a função, a classe, a seção) quando o índice o guarda.</param>
/// <param name="Stale">O arquivo mudou depois da indexação: o trecho pode já não existir como está.</param>
public sealed record ContentSearchHit(string Path, int StartLine, string Heading, bool Stale);

/// <param name="State"><c>read</c>, <c>unavailable</c> ou <c>notIndexed</c>, como em <see cref="ProjectKnowledgeMap"/>.</param>
/// <param name="Found">Quantos trechos de arquivo casaram e foram entregues.</param>
/// <param name="Withheld">Casaram e ficaram de fora: o arquivo saiu das regras de conhecimento, não existe mais ou é de fonte externa.</param>
/// <param name="LanguageNote">Aviso de que a pergunta parece estar num idioma e o código do projeto em outro; nulo quando não há o que avisar. Não muda o que a busca devolve.</param>
public sealed record ProjectContentSearch(string ProjectId, string State, int Found, int Withheld, IReadOnlyList<ContentSearchHit> Hits, string? LanguageNote = null);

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

    public async Task<ProjectContentSearch> SearchAsync(string projectId, string query, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        var text = query.Trim();
        if (text.Length is 0 or > MaxQueryLength)
            throw new EngineException("INVALID_ARGUMENT", $"A busca precisa ter de 1 a {MaxQueryLength} caracteres.");
        if (runtime.Probe() != "ready") return Empty(projectId, KnowledgeMapStates.Unavailable);

        var found = await search.SearchAsync(workspace, projectId, text, Limit, [], ct, origin: new SearchOrigin(SearchOrigins.AppSearch));
        if (!found.Indexed) return Empty(projectId, KnowledgeMapStates.NotIndexed);
        var hits = found.Delivered.Where(hit => hit.Kind == IndexedHitKind.File)
            .Select(hit => new ContentSearchHit(hit.Path, hit.StartLine, hit.Heading, hit.Stale)).ToList();
        return new ProjectContentSearch(projectId, KnowledgeMapStates.Read, hits.Count, found.Withheld, hits, CodeLanguages.MismatchNote(found.Language));
    }

    private static ProjectContentSearch Empty(string projectId, string state) => new(projectId, state, 0, 0, []);
}
