using System.Text.Json;
using Mariliz.Application.Design;

namespace Mariliz.Application.Scaffold;

// Telas que funcionam, para o agente copiar: só dos padrões que o desenho pede (lista, formulário, gaveta de detalhe e confirmação),
// cada um no primeiro recurso que o tem. Um recurso que cobre vários vale por todos; os demais nascem com a tela de partida.
internal static partial class ScaffoldScreens
{
    public const string ConfirmFolder = "src/shared/ui/confirm";
    public const string ActionBarFile = ConfirmFolder + "/action-bar.tsx";
    public const string ConfirmDialogFile = ConfirmFolder + "/confirm-dialog.tsx";
    public const string FieldErrorsFile = "src/shared/utils/field-errors.ts";

    /// <summary>Um recurso escolhido como exemplo, com os trechos do modelo que ele pede.</summary>
    public sealed record Example(ResourceLayout Resource, FeatureFolder Feature, ScaffoldLayout.Screen Screen, IReadOnlySet<string> Flags);

    /// <summary>
    /// Com contrato ou API que já existe, o exemplo chamaria um caminho que ninguém publica: nada de tela de exemplo nem de service de
    /// exemplo. Sem nenhum dos dois, o exemplo propõe o formato da API que ainda vai nascer.
    /// </summary>
    public static bool Invents(InterfaceLayout layout, bool existingApi) => !existingApi && !layout.Signals.ContractRead;

    public static IReadOnlyList<Example> Examples(InterfaceLayout layout, bool existingApi = false)
    {
        var structure = ScaffoldStructure.Of(layout);
        if (!structure.UsesFeatureFolders || !Invents(layout, existingApi)) return [];
        var candidates = new List<Example>();
        foreach (var screen in ScaffoldLayout.Screens(layout))
        {
            var resource = layout.Resources.FirstOrDefault(item => item.Slug == screen.Slug);
            var feature = structure.Features.FirstOrDefault(item => item.Screens.Any(folder => string.Equals(folder.Resource, screen.Resource, StringComparison.OrdinalIgnoreCase)));
            // O exemplo parte de uma lista: a tela de um item só (configuração, painel de um identificador) fica com a partida.
            if (resource is null || feature is null || resource.List == ListPresentations.None) continue;
            candidates.Add(new(resource, feature, screen, FlagsOf(resource)));
        }

        var covered = new HashSet<string>(StringComparer.Ordinal);
        var chosen = new List<Example>();
        while (true)
        {
            var best = candidates.Select(candidate => (candidate, New: Patterns(candidate.Flags).Count(pattern => !covered.Contains(pattern)), Total: candidate.Flags.Count))
                .Where(item => item.New > 0).OrderByDescending(item => item.New).ThenByDescending(item => item.Total).Select(item => item.candidate).FirstOrDefault();
            if (best is null) return chosen;
            chosen.Add(best);
            covered.UnionWith(Patterns(best.Flags));
            candidates.Remove(best);
        }
    }

    private static IEnumerable<string> Patterns(IReadOnlySet<string> flags) =>
        new[] { "table", "cards", "create", "detail", "delete" }.Where(flags.Contains).Select(flag => flag == "cards" ? "table" : flag);

    private static IReadOnlySet<string> FlagsOf(ResourceLayout resource)
    {
        var flags = new HashSet<string>(StringComparer.Ordinal) { resource.List == ListPresentations.Cards ? "cards" : "table" };
        if (resource.Paginated) flags.Add("paginated");
        if (resource.FilterForm == FilterForms.Inline) flags.UnionWith(["filter", "filterInline"]);
        if (resource.FilterForm == FilterForms.Drawer) flags.UnionWith(["filter", "filterDrawer"]);
        if (resource.Paginated || flags.Contains("filter")) flags.Add("url");
        var create = resource.Create switch
        {
            InteractionPatterns.Modal => "createModal",
            InteractionPatterns.Drawer => "createDrawer",
            InteractionPatterns.Page => "createPage",
            InteractionPatterns.Card => "createCard",
            _ => null
        };
        if (create is not null) flags.UnionWith(["create", create]);
        if (resource.Detail == InteractionPatterns.Drawer) flags.Add("detail");
        if (resource.ConfirmDelete) flags.Add("delete");
        if (flags.Contains("detail") || flags.Contains("delete")) flags.Add("rowActions");
        if (flags.Overlaps(["createModal", "createDrawer", "detail", "delete"])) flags.Add("overlay");
        if (flags.Contains("table") && !flags.Contains("paginated")) flags.Add("localPage");
        if (flags.Contains("cards") && flags.Contains("rowActions")) flags.Add("cardActions");
        if (flags.Overlaps(["overlay", "paginated", "filter", "createCard", "localPage"])) flags.Add("react");
        return flags;
    }

    /// <summary>A rota da tela de criação, quando o desenho pede uma página para isso.</summary>
    public static IReadOnlyList<(string Route, string Component, string Import)> Routes(InterfaceLayout layout, bool existingApi = false) =>
    [
        .. Examples(layout, existingApi).Where(example => example.Flags.Contains("createPage"))
            .Select(example => ($"{example.Screen.Route}/novo", Pascal(example.Resource.Slug) + "NewPage", $"{example.Screen.Import}/new"))
    ];

    public static IReadOnlyList<(string File, string Title, string Content)> Files(InterfaceLayout layout, bool existingApi = false)
    {
        var examples = Examples(layout, existingApi);
        var files = new List<(string File, string Title, string Content)>();
        if (examples.Count == 0) return files;

        if (examples.Any(example => example.Flags.Overlaps(["create", "delete"])))
            files.Add((ActionBarFile, "Gravar a fileira de botões que empilha em tela estreita", ActionBar));
        if (examples.Any(example => example.Flags.Contains("delete")))
            files.Add((ConfirmDialogFile, "Gravar a janela de confirmação", ConfirmDialog));

        foreach (var example in examples) files.AddRange(FilesOf(example));
        foreach (var service in examples.GroupBy(example => example.Feature.ServicePath))
            files.Add(($"{service.Key}/index.ts", $"Gravar o índice do service de {service.First().Feature.Domain}", string.Concat(service.Select(ServiceIndex))));
        return files;
    }

    private static IEnumerable<(string File, string Title, string Content)> FilesOf(Example example)
    {
        var slug = example.Resource.Slug;
        var pascal = Pascal(slug);
        var label = example.Screen.Label.Replace("*/", "* /").Replace('\r', ' ').Replace('\n', ' ');
        var service = example.Feature.ServicePath;
        var folder = example.Screen.File[..example.Screen.File.LastIndexOf('/')];
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Pascal"] = pascal,
            ["camel"] = char.ToLowerInvariant(pascal[0]) + pascal[1..],
            ["slug"] = slug,
            ["label"] = label,
            ["title"] = Literal(example.Screen.Label),
            ["createTitle"] = Literal($"Criar em {example.Screen.Label}"),
            ["route"] = Literal(example.Screen.Route),
            ["newRoute"] = Literal($"{example.Screen.Route}/novo"),
            ["service"] = "@/" + service[4..],
            // Buscar de novo volta à primeira página.
            ["resetPage"] = example.Flags.Contains("paginated") ? ", page: 1" : "",
            // Sem paginação não há página para voltar: o teste parte do endereço vazio.
            ["startUrl"] = example.Flags.Contains("paginated") ? "'/?page=2'" : "",
            ["firstPage"] = example.Flags.Contains("paginated") ? " e volta à primeira página" : ""
        };
        string Render(string template) => ScaffoldTemplate.Render(template, example.Flags, values);

        yield return ($"{service}/{slug}-response-schema.ts", $"Gravar o schema da resposta do service de {label}", Render(ResponseSchema));
        yield return ($"{service}/{slug}-request-schema.ts", $"Gravar o schema do pedido do service de {label}", Render(RequestSchema));
        yield return ($"{service}/{slug}-api.ts", $"Gravar a chamada da API do service de {label}", Render(Api));
        yield return ($"{service}/{slug}-keys.ts", $"Gravar as chaves de consulta do service de {label}", Render(Keys));
        yield return ($"{service}/{slug}-queries.ts", $"Gravar os hooks do TanStack Query de {label}", Render(Queries));

        // A tela de partida dá lugar à que funciona, no mesmo arquivo: a rota e o menu não mudam.
        yield return (example.Screen.File, $"Gravar a tela de {label}, com a lista", Render(Screen));
        yield return ($"{folder}/index.test.tsx", $"Gravar o teste da tela de {label}", Render(ScreenTest));
        if (example.Flags.Contains("create")) yield return ($"{folder}/{slug}-form.tsx", $"Gravar o formulário de {label}", Render(Form));
        if (example.Flags.Contains("createModal")) yield return ($"{folder}/{slug}-create-modal.tsx", $"Gravar a janela de criação de {label}", Render(CreateModal));
        if (example.Flags.Contains("createDrawer")) yield return ($"{folder}/{slug}-create-drawer.tsx", $"Gravar a gaveta de criação de {label}", Render(CreateDrawer));
        if (example.Flags.Contains("createPage")) yield return ($"{folder}/new/index.tsx", $"Gravar a página de criação de {label}", Render(CreatePage));
        if (example.Flags.Contains("delete")) yield return ($"{folder}/{slug}-delete-dialog.tsx", $"Gravar a confirmação de exclusão de {label}", Render(DeleteDialog));
        if (example.Flags.Contains("detail")) yield return ($"{folder}/{slug}-detail-drawer.tsx", $"Gravar a gaveta de detalhe de {label}", Render(DetailDrawer));
    }

    private static string ServiceIndex(Example example)
    {
        var slug = example.Resource.Slug;
        var pascal = Pascal(slug);
        var camel = char.ToLowerInvariant(pascal[0]) + pascal[1..];
        var hooks = new List<string> { $"use{pascal}List" };
        if (example.Flags.Contains("create")) hooks.Add($"useCreate{pascal}");
        if (example.Flags.Contains("delete")) hooks.Add($"useRemove{pascal}");
        if (example.Flags.Contains("detail")) hooks.Add($"use{pascal}Detail");
        var text = $"export {{ {string.Join(", ", hooks.Order(StringComparer.Ordinal))} }} from './{slug}-queries'\n";
        if (example.Flags.Contains("create")) text += $"export {{ {camel}SaveRequestSchema, type {pascal}SaveRequest }} from './{slug}-request-schema'\n";
        return text + $"export type {{ {pascal}Item, {pascal}ListResponse }} from './{slug}-response-schema'\n";
    }

    private static string Literal(string text) => JsonSerializer.Serialize(text, Relaxed);

    private static readonly JsonSerializerOptions Relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Pascal(string slug)
    {
        var name = string.Concat(slug.Split('-', StringSplitOptions.RemoveEmptyEntries).Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        return name.Length == 0 || char.IsDigit(name[0]) ? "Screen" + name : name;
    }
}
