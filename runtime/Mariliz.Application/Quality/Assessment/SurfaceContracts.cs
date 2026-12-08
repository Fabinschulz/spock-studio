namespace Mariliz.Application.Quality.Assessment;

public static class SurfaceContract
{
    public const string Version = "quality.surface.v1";
}

public static class SurfaceKinds
{
    public const string Page = "page";
    public const string Redirect = "redirect";
    public const string Layout = "layout";
    public const string Endpoint = "endpoint";
    // Um link da aplicação aberta cujo destino respondeu erro ou não abriu.
    public const string BrokenLink = "broken_link";
}

// Cada afirmação do mapa diz de onde veio: do código ou da aplicação aberta. Um mapa não mistura as duas num item só.
public static class SurfaceOrigins
{
    public const string Code = "code";
    public const string Observed = "observed";
}

public static class SurfaceFrameworks
{
    public const string Browser = "browser";
}

/// <param name="Path">Nulo quando o código monta o caminho em tempo de execução: a expressão escrita fica em <paramref name="Expression"/>.</param>
/// <param name="File">Só no que veio do código. O que veio da aplicação aberta não tem arquivo.</param>
/// <param name="Partial">O prefixo pode estar num chamador que o mapa não viu (grupo recebido por parâmetro).</param>
/// <param name="Evidence">No código, a linha escrita (no máximo 160 caracteres). Na aplicação aberta, o que o navegador viu.</param>
/// <param name="Title">Só na aplicação aberta: o título que a página declara. É texto dela, tratado como dado.</param>
/// <param name="From">Só na aplicação aberta: a página em que o link foi achado.</param>
public sealed record SurfaceItem(
    string Kind, string Framework, string? Path, string? File, int Line, string Origin, string? Method, bool Resolved, string? Expression,
    string? Component, string? Module, string? Target, bool Partial, string Evidence, string? Title = null, string? From = null);

/// <param name="Observed">Telas e redirecionamentos vistos na aplicação aberta.</param>
public sealed record SurfaceCounts(int Pages, int Redirects, int Layouts, int Endpoints, int Unresolved, int Partial, int Observed = 0, int BrokenLinks = 0);

/// <param name="Truncated">O rastreio parou no teto de páginas com links ainda por visitar.</param>
/// <param name="Unreadable">Páginas que abriram mas não puderam ser lidas.</param>
/// <param name="OtherOrigins">Links para outras origens: não foram seguidos.</param>
public sealed record SurfaceObservation(DateTimeOffset At, int PagesVisited, int MaxPages, int MaxDepth, bool Truncated, int Unreadable, int OtherOrigins);

/// <summary>
/// O que o código declara contra o que a aplicação aberta mostrou. Não ver uma rota não prova que ela não funcione: o rastreio
/// segue só links, sem login, e rota com parâmetro não tem como ser aberta sem um valor.
/// </summary>
/// <param name="Confirmed">Declaradas no código e vistas na aplicação aberta.</param>
/// <param name="DeclaredNotSeen">Declaradas no código sem parâmetro e não vistas.</param>
/// <param name="SeenNotDeclared">Vistas na aplicação aberta e sem rota que as declare no código lido.</param>
/// <param name="NotComparable">Declaradas com parâmetro ou curinga que nenhuma página vista casou.</param>
public sealed record SurfaceComparison(
    IReadOnlyList<string> Confirmed, IReadOnlyList<string> DeclaredNotSeen, IReadOnlyList<string> SeenNotDeclared, IReadOnlyList<string> NotComparable);

/// <param name="FilesOffered">Arquivos de TypeScript, JavaScript e C# que passaram pelas regras de conhecimento do projeto.</param>
/// <param name="FilesRead">Os que o leitor de rotas abriu (testes ficam de fora).</param>
/// <param name="FilesOverBudget">Arquivos que passaram do teto de texto da leitura e nem foram enviados.</param>
public sealed record StoredSurface(
    string Contract, string AssessmentId, DateTimeOffset ScannedAt, int FilesOffered, int FilesRead, int FilesOverBudget,
    SurfaceCounts Counts, IReadOnlyList<SurfaceItem> Items, IReadOnlyList<string> Limitations,
    SurfaceObservation? Observation = null, SurfaceComparison? Comparison = null);
