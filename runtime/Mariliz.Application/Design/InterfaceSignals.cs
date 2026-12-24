namespace Mariliz.Application.Design;

/// <summary>De onde veio o que se sabe de um recurso: o contrato da API, o texto da especificação e do backlog, ou o código que já existe.</summary>
public static class SignalSources
{
    public const string Contract = "contract";
    public const string Text = "text";
    public const string Code = "code";
}

/// <summary>
/// O que o projeto diz sobre um recurso (uma entidade que a pessoa lista, cria, edita ou apaga).
/// <paramref name="Fields"/> é nulo quando nada diz quantos campos o formulário tem: o analisador assume e marca como premissa.
/// </summary>
public sealed record ResourceSignal(
    string Name,
    bool List = true,
    bool Detail = false,
    bool Create = false,
    bool Update = false,
    bool Delete = false,
    int? Fields = null,
    int Filters = 0,
    bool Paginated = false,
    int Relations = 0,
    int ChildCollections = 0,
    bool Singleton = false,
    string? Area = null,
    string Source = SignalSources.Text,
    int ReadViews = 0,
    int Actions = 0,
    int ImpactActions = 0,
    int ActionFields = 0,
    bool Workspace = false,
    IReadOnlyList<string>? Aliases = null,
    string? Label = null)
{
    /// <summary>Criar, editar e apagar: o que a análise chama de CRUD completo.</summary>
    public bool FullCrud => Create && Update && Delete;

    public bool HasForm => Create || Update;

    /// <summary>Lista que só lê: o contrato não cria, edita nem apaga registro desse recurso (ações à parte não mudam isso).</summary>
    public bool ReadOnly => List && !Create && !Update && !Delete;

    /// <summary>Vira destino do menu: tem lista, é tela única da pessoa ou é uma área de trabalho sem lista (itens escolhidos por identificador, com ações).</summary>
    public bool Navigable => List || Singleton || Workspace;

    public string Slug => Slugs.Of(Name);
}

/// <summary>A interface que o projeto já tem em código: rotas e a navegação detectada. Nula quando o projeto ainda não tem frontend.</summary>
public sealed record ExistingInterface(int Routes, string? Navigation, int NavigationItems);

/// <summary>
/// Os sinais objetivos do escopo de interface: tudo o que o analisador usa para decidir. Cada número vem de um artefato do projeto (especificação,
/// backlog, escopo, contrato da API, código) e fica registrado em <c>.spock/arquitetura/interface.json</c> ao lado da recomendação.
/// </summary>
public sealed record InterfaceSignals(
    IReadOnlyList<ResourceSignal> Resources,
    IReadOnlyList<string> AreaNames,
    int Roles,
    bool Authenticated,
    bool PublicContent,
    bool Realtime,
    bool ContractRead,
    bool ContractExpected,
    bool SsrStack,
    int PlannedScreens,
    ExistingInterface? Existing = null,
    IReadOnlyList<string>? IntegrationRoutes = null,
    string? UiFramework = null)
{
    /// <summary>Recursos que têm lista: cada um é um destino de navegação. Singletons (conta, configurações) e áreas de trabalho sem lista também.</summary>
    public int Destinations => Resources.Count(resource => resource.Navigable);

    public int Areas => Math.Max(AreaNames.Count, Resources.Select(resource => resource.Area ?? "").Where(area => area.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    public int CrudResources => Resources.Count(resource => resource.FullCrud);

    public int FilteredLists => Resources.Count(resource => resource.List && resource.Filters > 0);

    public int PaginatedLists => Resources.Count(resource => resource.List && resource.Paginated);

    public static readonly InterfaceSignals Empty = new([], [], 0, false, false, false, false, false, false, 0);
}

internal static class Slugs
{
    public static string Of(string text)
    {
        var normalized = text.Normalize(System.Text.NormalizationForm.FormD);
        var builder = new System.Text.StringBuilder();
        foreach (var character in normalized)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-');
        }
        return System.Text.RegularExpressions.Regex.Replace(builder.ToString(), "-+", "-").Trim('-');
    }
}
