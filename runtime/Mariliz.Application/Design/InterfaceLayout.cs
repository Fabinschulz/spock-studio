using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Core.Policy;
using Mariliz.Application.Ideas;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Design;

/// <summary>Uma pergunta objetiva que o analisador não consegue responder sozinho; vem com o que ele assumiu enquanto a pessoa não responde.</summary>
public sealed record LayoutQuestion(string Id, string Text, string Assumption);

/// <summary>Como um recurso aparece e se comporta: a lista, o filtro, criar, editar, detalhe e apagar, cada um com o padrão decidido.</summary>
/// <param name="Create">Janela, gaveta, página ou cartão; nulo quando o recurso não cria.</param>
/// <param name="Assumed">O número de campos foi assumido (sem contrato de API): a decisão fica marcada como premissa.</param>
/// <param name="Actions">Ações do contrato que não são cadastro (ativar, reprocessar, sincronizar): botões na lista ou na página do item.</param>
/// <param name="ConfirmActions">Quantas das ações abrem uma janela de confirmação antes de rodar.</param>
/// <param name="Workspace">Sem lista no contrato: a tela é a página de um item escolhido por identificador, com seções e ações.</param>
/// <param name="Label">O nome que a pessoa lê, quando difere de <paramref name="Name"/> (que segue o contrato e dá a rota e a pasta).</param>
public sealed record ResourceLayout(string Name, string Slug, string? Area, string List, string FilterForm, bool Paginated, bool FiltersInUrl,
    string? Create, string? Edit, string? Detail, bool ConfirmDelete, string Route, bool Assumed, string Why, int Actions = 0, int ConfirmActions = 0, bool Workspace = false,
    string? Label = null)
{
    /// <summary>O nome de tela: menu, atalhos, títulos e botões.</summary>
    public string Title => Label ?? Name;
}

public sealed record NavigationArea(string Name, IReadOnlyList<string> Items, bool Submenu);

public sealed record NavigationLayout(string Kind, bool Collapsible, bool Grouped, bool Breadcrumb, bool MobileDrawer, string Why, IReadOnlyList<NavigationArea> Areas);

/// <summary>O que a pessoa ou o agente decidiu de modo diferente da recomendação. Vale quando traz o motivo; a divergência fica registrada.</summary>
/// <remarks>
/// O nome de tela (<paramref name="Label"/>) e a tela pedida que reúne recursos (<paramref name="Covers"/>) não mudam o padrão de cada recurso: valem
/// sem motivo.
/// </remarks>
public sealed record DeclaredResource(string Name, string? Create, string? Edit, string? Detail, string? Label = null, IReadOnlyList<string>? Covers = null)
{
    public bool ComposesScreen => Covers is { Count: > 0 };

    public bool ChoosesPattern => (Create ?? Edit ?? Detail) is not null;
}

public sealed record DeclaredLayout(string? Kind, string? Navigation, string? Reason, IReadOnlyList<DeclaredResource> Resources, string? Structure = null)
{
    public bool IsEmpty => Kind is null && Navigation is null && Resources.Count == 0 && Structure is null;

    /// <summary>Muda o formato recomendado (e não só nomeia telas): é o que precisa de motivo.</summary>
    public bool Decides => Kind is not null || Navigation is not null || Structure is not null || Resources.Any(resource => resource.ChoosesPattern);

    public JsonObject ToJson()
    {
        var node = new JsonObject();
        if (Kind is not null) node["kind"] = Kind;
        if (Navigation is not null) node["navigation"] = Navigation;
        if (Structure is not null) node["structure"] = Structure;
        if (Reason is not null) node["reason"] = Reason;
        if (Resources.Count > 0)
            node["resources"] = new JsonArray(Resources.Select(resource =>
            {
                var item = new JsonObject { ["name"] = resource.Name };
                if (resource.Create is not null) item["create"] = resource.Create;
                if (resource.Edit is not null) item["edit"] = resource.Edit;
                if (resource.Detail is not null) item["detail"] = resource.Detail;
                if (resource.Label is not null) item["label"] = resource.Label;
                if (resource.ComposesScreen) item["covers"] = new JsonArray(resource.Covers!.Select(name => (JsonNode)JsonValue.Create(name)!).ToArray());
                return (JsonNode)item;
            }).ToArray());
        return node;
    }

    /// <summary>Lê as escolhas que o modelo escreveu na arquitetura ou que a pessoa corrigiu no arquivo gravado. Valor desconhecido é ignorado; o motivo vira a justificativa.</summary>
    public static DeclaredLayout? From(JsonObject? node)
    {
        if (node is null) return null;
        var kind = Known(IdeaChecks.Text(node, "kind"), InterfaceKinds.All);
        var navigation = Known(IdeaChecks.Text(node, "navigation"), NavigationKinds.All);
        var resources = IdeaChecks.Objects(node, "resources")
            .Select(item => new DeclaredResource(IdeaChecks.Text(item, "name"), Known(IdeaChecks.Text(item, "create"), InteractionPatterns.All),
                Known(IdeaChecks.Text(item, "edit"), InteractionPatterns.All), Known(IdeaChecks.Text(item, "detail"), InteractionPatterns.All), ResourceLabels.Clean(IdeaChecks.Text(item, "label")),
                IdeaChecks.Strings(item, "covers")))
            .Where(resource => resource.Name.Length > 0 && (resource.ChoosesPattern || resource.Label is not null || resource.ComposesScreen)).ToList();
        var reason = IdeaChecks.Text(node, "reason");
        var structure = Known(IdeaChecks.Text(node, "structure"), CodeStyles.All);
        var declared = new DeclaredLayout(kind, navigation, reason.Length == 0 ? null : reason, resources, structure);
        return declared.IsEmpty ? null : declared;
    }

    private static string? Known(string value, IReadOnlyList<string> allowed) =>
        allowed.FirstOrDefault(option => string.Equals(option, value, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Os números que a recomendação usou, gravados ao lado dela para a pessoa conferir (e para o agente ler sem refazer a conta).</summary>
public sealed record LayoutSignals(int Resources, int Areas, int Destinations, int CrudResources, int FilteredLists, int PaginatedLists, int Roles,
    bool Authenticated, bool PublicContent, bool Realtime, bool ContractRead, int PlannedScreens, int ExistingRoutes)
{
    public static LayoutSignals From(InterfaceSignals signals) => new(signals.Resources.Count, signals.Areas, signals.Destinations, signals.CrudResources,
        signals.FilteredLists, signals.PaginatedLists, signals.Roles, signals.Authenticated, signals.PublicContent, signals.Realtime, signals.ContractRead,
        signals.PlannedScreens, signals.Existing?.Routes ?? 0);
}

/// <summary>
/// A análise do formato da interface: o tipo do projeto, a navegação e o padrão de cada recurso, com a justificativa de cada decisão, os sinais
/// que a sustentam e as perguntas que o analisador não conseguiu resolver. Grava-se em <c>.spock/arquitetura/interface.json</c> (campo "layout").
/// </summary>
/// <param name="Origin">"recommended" (tudo veio dos sinais) ou "declared" (a pessoa ou o agente decidiu algo diferente e deu o motivo).</param>
public sealed record InterfaceLayout(string Kind, string KindWhy, NavigationLayout Navigation, IReadOnlyList<ResourceLayout> Resources, LayoutSignals Signals,
    IReadOnlyList<LayoutQuestion> Questions, DeclaredLayout? Declared, IReadOnlyList<string> Divergences, string Origin, CodeStructure? Structure = null)
{
    public const string Recommended = "recommended";
    public const string DeclaredOrigin = "declared";

    public bool UsesSidebar => Navigation.Kind == NavigationKinds.Sidebar;

    public ResourceLayout? Find(string text)
    {
        var slug = Slugs.Of(text);
        return slug.Length == 0 ? null : Resources.FirstOrDefault(resource => resource.Slug == slug || Slugs.Of(resource.Title) == slug)
            ?? Resources.FirstOrDefault(resource => slug.Contains(resource.Slug, StringComparison.Ordinal) || resource.Slug.Contains(slug, StringComparison.Ordinal));
    }

    public JsonObject ToJson()
    {
        var node = new JsonObject
        {
            ["version"] = InterfaceLayoutRules.Version,
            ["origin"] = Origin,
            ["kind"] = Kind,
            ["kindReason"] = KindWhy,
            ["navigation"] = new JsonObject
            {
                ["kind"] = Navigation.Kind,
                ["collapsible"] = Navigation.Collapsible,
                ["grouped"] = Navigation.Grouped,
                ["breadcrumb"] = Navigation.Breadcrumb,
                ["mobileDrawer"] = Navigation.MobileDrawer,
                ["reason"] = Navigation.Why,
                ["areas"] = new JsonArray(Navigation.Areas.Select(area => (JsonNode)new JsonObject
                {
                    ["name"] = area.Name,
                    ["submenu"] = area.Submenu,
                    ["items"] = new JsonArray(area.Items.Select(item => (JsonNode)JsonValue.Create(item)!).ToArray())
                }).ToArray())
            },
            ["resources"] = new JsonArray(Resources.Select(resource => (JsonNode)new JsonObject
            {
                ["name"] = resource.Name,
                ["slug"] = resource.Slug,
                ["area"] = resource.Area,
                ["list"] = resource.List,
                ["filterForm"] = resource.FilterForm,
                ["paginated"] = resource.Paginated,
                ["filtersInUrl"] = resource.FiltersInUrl,
                ["create"] = resource.Create,
                ["edit"] = resource.Edit,
                ["detail"] = resource.Detail,
                ["confirmDelete"] = resource.ConfirmDelete,
                ["route"] = resource.Route,
                ["assumed"] = resource.Assumed,
                ["reason"] = resource.Why,
                ["actions"] = resource.Actions,
                ["confirmActions"] = resource.ConfirmActions,
                ["workspace"] = resource.Workspace
            }).ToArray()),
            ["signals"] = new JsonObject
            {
                ["resources"] = Signals.Resources,
                ["areas"] = Signals.Areas,
                ["destinations"] = Signals.Destinations,
                ["crudResources"] = Signals.CrudResources,
                ["filteredLists"] = Signals.FilteredLists,
                ["paginatedLists"] = Signals.PaginatedLists,
                ["roles"] = Signals.Roles,
                ["authenticated"] = Signals.Authenticated,
                ["publicContent"] = Signals.PublicContent,
                ["realtime"] = Signals.Realtime,
                ["contractRead"] = Signals.ContractRead,
                ["plannedScreens"] = Signals.PlannedScreens,
                ["existingRoutes"] = Signals.ExistingRoutes
            },
            ["questions"] = new JsonArray(Questions.Select(question => (JsonNode)new JsonObject
            {
                ["id"] = question.Id, ["text"] = question.Text, ["assumption"] = question.Assumption
            }).ToArray()),
            ["divergences"] = new JsonArray(Divergences.Select(item => (JsonNode)JsonValue.Create(item)!).ToArray())
        };
        // Só quando há nome de tela próprio: sem ele, o nome é o do contrato.
        for (var index = 0; index < Resources.Count; index++)
            if (Resources[index].Label is { } label) node["resources"]![index]!["label"] = label;
        if (Structure is not null) node["codeStructure"] = Structure.ToJson();
        if (Declared is not null) node["declared"] = Declared.ToJson();
        return node;
    }

    public static InterfaceLayout? From(JsonObject? node)
    {
        if (node is null || IdeaChecks.Text(node, "kind").Length == 0 || node["navigation"] is not JsonObject navigation) return null;
        var kind = IdeaChecks.Text(node, "kind");
        var navigationLayout = new NavigationLayout(IdeaChecks.Text(navigation, "kind"), Flag(navigation, "collapsible"), Flag(navigation, "grouped"),
            Flag(navigation, "breadcrumb"), Flag(navigation, "mobileDrawer"), IdeaChecks.Text(navigation, "reason"),
            [.. IdeaChecks.Objects(navigation, "areas").Select(area => new NavigationArea(IdeaChecks.Text(area, "name"), IdeaChecks.Strings(area, "items"), Flag(area, "submenu")))]);
        var resources = IdeaChecks.Objects(node, "resources").Select(item => new ResourceLayout(
            IdeaChecks.Text(item, "name"), IdeaChecks.Text(item, "slug"), Optional(item, "area"), IdeaChecks.Text(item, "list"), IdeaChecks.Text(item, "filterForm"),
            Flag(item, "paginated"), Flag(item, "filtersInUrl"), Optional(item, "create"), Optional(item, "edit"), Optional(item, "detail"), Flag(item, "confirmDelete"),
            IdeaChecks.Text(item, "route"), Flag(item, "assumed"), IdeaChecks.Text(item, "reason"), Count(item, "actions"), Count(item, "confirmActions"), Flag(item, "workspace"),
            ResourceLabels.Clean(IdeaChecks.Text(item, "label")))).ToList();
        var signals = node["signals"] as JsonObject ?? new JsonObject();
        var layoutSignals = new LayoutSignals(Count(signals, "resources"), Count(signals, "areas"), Count(signals, "destinations"), Count(signals, "crudResources"),
            Count(signals, "filteredLists"), Count(signals, "paginatedLists"), Count(signals, "roles"), Flag(signals, "authenticated"), Flag(signals, "publicContent"),
            Flag(signals, "realtime"), Flag(signals, "contractRead"), Count(signals, "plannedScreens"), Count(signals, "existingRoutes"));
        var questions = IdeaChecks.Objects(node, "questions").Select(item => new LayoutQuestion(IdeaChecks.Text(item, "id"), IdeaChecks.Text(item, "text"), IdeaChecks.Text(item, "assumption"))).ToList();
        var origin = IdeaChecks.Text(node, "origin");
        // O nome que a pessoa escreveu em "declared" no arquivo vale já, sem refazer o desenho.
        var declared = DeclaredLayout.From(node["declared"] as JsonObject);
        var stored = resources.Select(resource => resource.Label).ToList();
        resources = InterfaceLayoutAnalyzer.ApplyLabels(resources, declared, []);
        // Só a tela que ganhou outro nome muda de endereço: as demais ficam como o esqueleto já as criou.
        var labeled = resources;
        resources = InterfaceLayoutAnalyzer.AssignRoutes(resources, layoutSignals.Areas, index => labeled[index].Label != stored[index]);
        if (resources.All(resource => resource.Label is not null || ResourceLabels.IsPortuguese(resource.Name)))
            questions.RemoveAll(question => question.Id == InterfaceLayoutAnalyzer.NamesQuestion);
        return new InterfaceLayout(kind, IdeaChecks.Text(node, "kindReason"), navigationLayout, resources, layoutSignals, questions, declared,
            IdeaChecks.Strings(node, "divergences"), origin.Length == 0 ? Recommended : origin, CodeStructure.From(node["codeStructure"] as JsonObject));
    }

    private static bool Flag(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<bool>(out var flag) && flag;

    private static int Count(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<int>(out var count) ? count : 0;

    private static string? Optional(JsonObject node, string name)
    {
        var text = IdeaChecks.Text(node, name);
        return text.Length == 0 ? null : text;
    }

    /// <summary>Lê a análise gravada na pasta de arquitetura do projeto; nula quando ainda não existe.</summary>
    public static InterfaceLayout? Read(IProjectFiles files) => Parse(files.ReadText(InterfaceDecision.FileIn(files.Naming())));

    public static InterfaceLayout? ReadFrom(string root)
    {
        try
        {
            var naming = HarnessNaming.Detect(path => File.Exists(Path.Combine(root, path)), path => Directory.Exists(Path.Combine(root, path)));
            var file = Path.Combine(root, InterfaceDecision.FileIn(naming).Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(file) ? Parse(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static InterfaceLayout? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return From((JsonNode.Parse(json) as JsonObject)?["layout"] as JsonObject);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
