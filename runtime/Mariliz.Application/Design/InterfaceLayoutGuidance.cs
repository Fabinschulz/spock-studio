using System.Text;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Design;

/// <summary>A análise lida de um projeto: a gravada no desenho aprovado ou, quando o projeto não a tem, a que o Spock calcula na hora.</summary>
/// <param name="Stored">A análise veio de <c>.spock/arquitetura/interface.json</c> (aprovada com o desenho); senão foi calculada agora dos artefatos e do código.</param>
public sealed record ResolvedLayout(InterfaceLayout Layout, bool Stored);

public static class InterfaceLayouts
{
    /// <summary>
    /// Devolve a análise do projeto sem a pessoa pedir: a que o desenho gravou ou, se não houver, a calculada agora a partir da especificação, do backlog, do
    /// contrato da API e do código. Nada é gravado aqui; a gravação acontece quando o desenho é aprovado ou o Harness é aplicado.
    /// </summary>
    public static ResolvedLayout Resolve(IProjectFiles files)
    {
        if (InterfaceLayout.Read(files) is { } stored) return new(stored, true);
        return new(InterfaceLayoutAnalyzer.Analyze(InterfaceSignalReader.FromProject(files)), false);
    }
}

/// <summary>
/// O que o agente de código recebe sobre o formato da interface: a regra do Harness (inglês, como as demais) e as restrições do brief da tarefa
/// (português). Os dois saem da mesma análise, e o juiz de interface cobra o que o texto pede.
/// </summary>
internal static class InterfaceLayoutGuidance
{
    public const string RuleCodes = "QR-UI-005 and QR-UI-006";

    private static readonly Dictionary<string, string> English = new()
    {
        [InteractionPatterns.Modal] = "a modal dialog",
        [InteractionPatterns.Drawer] = "a side drawer",
        [InteractionPatterns.Page] = "its own page (route)",
        [InteractionPatterns.Card] = "a form inside the screen's card"
    };

    /// <summary>A regra de formato para o Harness (React): o formato decidido, a casca, e o padrão de cada recurso.</summary>
    public static string RuleNote(ResolvedLayout resolved)
    {
        var layout = resolved.Layout;
        var text = new StringBuilder();
        text.Append("## Interface layout (decided from the project scope)\n\n");
        text.Append(resolved.Stored
            ? "The project's interface layout is recorded in `.spock/arquitetura/interface.json` (field `layout`), approved with the design. Follow it; do not improvise navigation, drawers, modals or forms.\n\n"
            : "The project has no recorded interface layout yet. The Spock analysed the project scope and recommends the layout below; follow it and tell the person if a screen needs a different one. " +
              "Do not improvise navigation, drawers, modals or forms.\n\n");
        text.Append($"- Type: {EnglishKind(layout.Kind)}. {layout.KindWhy}\n");
        text.Append($"- Navigation: {(layout.UsesSidebar ? "Side menu" : "Top bar")}. {layout.Navigation.Why}\n");
        text.Append(ShellLine(layout));
        text.Append("- Routes are organised by area (route groups with one layout per area; the public area has no auth guard). Every new route is registered in one place that also feeds the navigation");
        text.Append(layout.Navigation.Breadcrumb ? " and the breadcrumb.\n" : ".\n");
        if (layout.Resources.Count > 0)
        {
            text.Append("- Per resource (the reason is in the recorded analysis):\n");
            foreach (var resource in layout.Resources.Take(40)) text.Append("  - ").Append(ResourceLine(resource)).Append('\n');
        }
        text.Append("- Lists with a filter form keep the filter and the page in the URL (catalog `REF-R7`); a destructive action always asks for confirmation in a dialog; ");
        text.Append("a create/edit form shares its fields between create and edit; every screen handles loading, empty and error (`REF-R10`).\n");
        text.Append($"- Catalog patterns: `{InterfaceLayoutRules.PatternShell}` to `{InterfaceLayoutRules.PatternLayoutAnalysis}` (read them with `spock_architecture_reference`). The review flags a screen that leaves the decided pattern ({RuleCodes}); it only asks for a check.\n");
        if (layout.Questions.Count > 0)
        {
            text.Append("\n### Open layout questions (ask the person; never decide them silently)\n\n");
            foreach (var question in layout.Questions) text.Append("- ").Append(question.Text).Append(" Assumed meanwhile: ").Append(question.Assumption).Append('\n');
        }
        text.Append('\n');
        return text.ToString();
    }

    private static string EnglishKind(string kind) => kind switch
    {
        InterfaceKinds.Site => "multi-page site",
        InterfaceKinds.Hybrid => "hybrid (public pages plus an authenticated app)",
        _ => "single-page app (SPA)"
    };

    private static string ShellLine(InterfaceLayout layout)
    {
        var navigation = layout.Navigation;
        if (navigation.Kind == NavigationKinds.Sidebar)
            return "- Shell: one authenticated layout with a side menu" + (navigation.Collapsible ? " that collapses to icons" : "") + (navigation.Grouped ? ", grouped by area" : "") +
                   ", a header and the page content; a skip link to the content; on small screens the menu becomes a drawer" + (navigation.Breadcrumb ? "; a breadcrumb above the page title" : "") + ".\n";
        return "- Shell: one layout with a top bar" + (navigation.MobileDrawer ? " (a menu button opens a drawer on small screens)" : "") + " and the page content; a skip link to the content" +
               (navigation.Breadcrumb ? "; a breadcrumb above the page title" : "") + ".\n";
    }

    private static string ResourceLine(ResourceLayout resource)
    {
        var parts = new List<string>();
        if (resource.List != ListPresentations.None)
            parts.Add($"list as {resource.List}" + (resource.FilterForm == FilterForms.None ? "" : $" with a {(resource.FilterForm == FilterForms.Drawer ? "search bar plus a more-filters drawer" : "filter form above the list")}") +
                      (resource.Paginated ? ", server pagination" : ""));
        if (resource.Create is { } create) parts.Add("create in " + English[create]);
        if (resource.Edit is { } edit && edit != resource.Create) parts.Add("edit in " + English[edit]);
        if (resource.Detail is { } detail) parts.Add("detail in " + English[detail]);
        if (resource.ConfirmDelete) parts.Add("delete with a confirmation dialog");
        if (resource.Actions > 0)
            parts.Add($"{resource.Actions} action button(s) (not create or edit)" + (resource.ConfirmActions > 0 ? $", {resource.ConfirmActions} with a confirmation dialog before running" : ""));
        if (resource.Workspace) parts.Add("no list: an item page with sections and the action buttons");
        return $"{resource.Name} (`{resource.Route}`): {string.Join("; ", parts)}{(resource.Assumed ? " [field count assumed]" : "")}.";
    }

    /// <summary>As restrições do brief da tarefa: o formato decidido e, quando o pedido cita um recurso, o padrão da tela a implementar.</summary>
    public static IReadOnlyList<string> TaskConstraints(ResolvedLayout resolved, string request)
    {
        var layout = resolved.Layout;
        var lines = new List<string>
        {
            $"Formato da interface ({(resolved.Stored ? ".spock/arquitetura/interface.json" : "análise do Spock, ainda não gravada")}): {InterfaceKinds.Label(layout.Kind)}, " +
            $"{NavigationKinds.Label(layout.Navigation.Kind).ToLowerInvariant()}" + (layout.Navigation.Breadcrumb ? " com breadcrumb" : "") + ". Não invente navegação, gaveta, janela ou formulário: siga o padrão do recurso."
        };
        var screen = Mentioned(layout, request);
        if (screen is not null) lines.Add($"Tela do pedido: {Portuguese(screen)}");
        if (layout.Questions.Count > 0)
            lines.Add("Perguntas de formato em aberto (pergunte à pessoa, não decida em silêncio): " + string.Join(" ", layout.Questions.Take(3).Select(question => question.Text)));
        return lines;
    }

    /// <summary>O recurso que o pedido cita (pelo nome ou pelo plural).</summary>
    public static ResourceLayout? Mentioned(InterfaceLayout layout, string request)
    {
        var slug = Slugs.Of(request);
        return layout.Resources.Where(resource => resource.Slug.Length >= 3).Select(resource => (resource, hit: slug.Contains(Root(resource.Slug), StringComparison.Ordinal)))
            .Where(item => item.hit).OrderByDescending(item => item.resource.Slug.Length).Select(item => item.resource).FirstOrDefault();
    }

    private static string Root(string slug) => slug.EndsWith('s') && slug.Length > 4 ? slug[..^1] : slug;

    public static string Portuguese(ResourceLayout resource)
    {
        var parts = new List<string>();
        if (resource.List != ListPresentations.None)
            parts.Add($"{resource.Name}: lista em {(resource.List == ListPresentations.Cards ? "cartões" : "tabela")}" +
                      (resource.FilterForm == FilterForms.None ? "" : resource.FilterForm == FilterForms.Drawer ? " com busca e gaveta de mais filtros" : " com formulário de filtros acima") +
                      (resource.Paginated ? ", paginada no servidor" : "") + (resource.FiltersInUrl ? ", filtros e página na URL" : ""));
        else parts.Add(resource.Name);
        if (resource.Create is { } create) parts.Add("criar em " + InteractionPatterns.Label(create).ToLowerInvariant());
        if (resource.Edit is { } edit && edit != resource.Create) parts.Add("editar em " + InteractionPatterns.Label(edit).ToLowerInvariant());
        if (resource.Detail is { } detail) parts.Add("detalhe em " + InteractionPatterns.Label(detail).ToLowerInvariant());
        if (resource.ConfirmDelete) parts.Add("apagar com confirmação em janela");
        if (resource.Actions > 0)
            parts.Add($"{resource.Actions} ação(ões) em botão" + (resource.ConfirmActions > 0 ? $", {resource.ConfirmActions} com confirmação em janela antes de rodar" : ""));
        if (resource.Workspace) parts.Add("sem lista: página do item com seções e as ações");
        return string.Join("; ", parts) + $". Rota {resource.Route}.";
    }

    /// <summary>A seção "Formato da interface" do documento de arquitetura (português): o resumo para a pessoa conferir antes de aprovar.</summary>
    public static IReadOnlyList<string> ArchitectureLines(InterfaceLayout layout)
    {
        var lines = new List<string>
        {
            $"**Tipo:** {InterfaceKinds.Label(layout.Kind)}. {layout.KindWhy}",
            $"**Navegação:** {NavigationKinds.Label(layout.Navigation.Kind)}{(layout.Navigation.Collapsible ? ", recolhível" : "")}{(layout.Navigation.Grouped ? ", agrupada por área" : "")}{(layout.Navigation.Breadcrumb ? ", com breadcrumb" : "")}. {layout.Navigation.Why}"
        };
        lines.AddRange(layout.Resources.Take(40).Select(resource => $"**{resource.Name}:** {Portuguese(resource)} {resource.Why}"));
        lines.AddRange(layout.Divergences.Select(divergence => "**Decisão diferente da recomendação:** " + divergence));
        lines.AddRange(layout.Questions.Select(question => $"**Pergunta em aberto ({question.Id}):** {question.Text} Assumido por enquanto: {question.Assumption}"));
        return lines;
    }
}
