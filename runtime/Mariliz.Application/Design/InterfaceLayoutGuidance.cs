using System.Text;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Design;

/// <summary>A análise lida de um projeto: a gravada no desenho aprovado ou, quando o projeto não a tem, a que o Spock calcula na hora.</summary>
/// <param name="Stored">A análise veio de <c>.spock/arquitetura/interface.json</c> (aprovada com o desenho); senão foi calculada agora dos artefatos e do código.</param>
public sealed record ResolvedLayout(InterfaceLayout Layout, bool Stored)
{
    /// <summary>A estrutura de pastas do código: a gravada com o desenho ou, em projeto aprovado antes dela existir, a que o Spock recomenda agora (ainda não gravada).</summary>
    public CodeStructure Structure => Layout.Structure ?? CodeStructureAnalyzer.Recommend(UiFrameworks.React, Layout.Resources, namesFromContract: Layout.Signals.ContractRead);

    public bool StructureRecorded => Layout.Structure is not null;
}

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
    public const string StructureRuleCodes = "QR-UI-007 to QR-UI-010";
    public const string SourceLayoutRuleCodes = "QR-UI-021 to QR-UI-023";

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
            if (layout.Resources.Any(resource => resource.Label is not null))
                text.Append("- Screen names: menu, page titles and buttons use the name shown to the person, never the contract identifier; routes and folders keep the contract name.\n");
            text.Append("- Per resource (the reason is in the recorded analysis):\n");
            foreach (var resource in layout.Resources.Take(40)) text.Append("  - ").Append(ResourceLine(resource)).Append('\n');
        }
        text.Append("- Lists with a filter form keep the filter and the page in the URL (catalog `REF-R7`); a destructive action always asks for confirmation in a dialog; ");
        text.Append("a create/edit form shares its fields between create and edit; every screen handles loading, empty and error (`REF-R10`).\n");
        text.Append($"- Catalog patterns: `{InterfaceLayoutRules.PatternShell}` to `{InterfaceLayoutRules.PatternLayoutAnalysis}` (read them with `spock_architecture_reference`). The review flags a screen that leaves the decided pattern ({RuleCodes}); it only asks for a check.\n");
        text.Append('\n').Append(StructureNote(resolved));
        if (layout.Questions.Count > 0)
        {
            text.Append("\n### Open layout questions (ask the person; never decide them silently)\n\n");
            foreach (var question in layout.Questions) text.Append("- ").Append(question.Text).Append(" Assumed meanwhile: ").Append(question.Assumption).Append('\n');
        }
        text.Append('\n');
        return text.ToString();
    }

    /// <summary>A estrutura de pastas do código para o Harness (inglês): o estilo, a tela, o service, o shared e o que o agente nunca faz.</summary>
    public static string StructureNote(ResolvedLayout resolved)
    {
        var structure = resolved.Structure;
        var vue = structure.Framework == UiFrameworks.Vue;
        var text = new StringBuilder();
        text.Append("## Code structure (decided with the interface layout)\n\n");
        if (!structure.UsesFeatureFolders)
        {
            text.Append($"The design chose another folder style ({CodeStyles.Label(structure.Style)}): {structure.Why} Follow it; the feature-folder judges ({StructureRuleCodes}) do not apply.\n\n");
            AppendSourceLayout(text);
            return text.ToString();
        }
        text.Append(resolved.StructureRecorded
            ? "The code structure is recorded in `.spock/arquitetura/interface.json` (field `layout.codeStructure`), approved with the design. Follow it; do not create one flat folder per area that mixes screen, dialog, form, list, hook, API call, schema and test.\n\n"
            : "The project has no recorded code structure yet. The Spock recommends the structure below from the stack and the interface layout; follow it and tell the person if a screen needs a different one. Do not create one flat folder per area.\n\n");
        text.Append($"- Style: feature folders ({UiFrameworks.Label(structure.Framework)}). One folder per domain under `{structure.FeaturesFolder}/<domain>/`, one subfolder per screen (route) when the domain has more than one.\n");
        text.Append($"- Screen folder: `{structure.ScreenFile}` is the page; beside it only what belongs to that screen: ");
        text.Append(vue
            ? "`*-form.vue` with `*-form-schema.ts`, `*-filter-fields.vue` with `*-filter-schema.ts`, list columns, `use-*.ts` composables, dialogs and subcomponents (own subfolder when they grow). "
            : "`*-form.tsx` with `*-form-schema.ts`, `*-filter-fields.tsx` with `*-filter-schema.ts`, list columns, `use-*.ts` hooks, dialogs and subcomponents (own subfolder when they grow, like `candidate-card/`). ");
        text.Append("Use `list/`, `form/`, `detail/`, `new/` and `edit/` folders when the screen needs them, `domain/` for enums and domain rules, and `<feature>-routes.ts` when the feature has inner routes.\n");
        if (structure.Framework == UiFrameworks.Next)
            text.Append("- Next.js: the files under `src/app/**/page.tsx` stay thin; they only render the screen from `src/features/...`.\n");
        text.Append($"- Service: `{structure.FeaturesFolder}/<domain>/service/`, one file per responsibility: `*-api.ts` (the calls; the response is validated with the response schema), `*-keys.ts`, ");
        text.Append($"`*-queries.ts` ({(vue ? "TanStack Vue Query" : "TanStack Query")} hooks; a mutation is pure: no toast, no navigation, no JSX, UI effects stay in the screen container), `*-request-schema.ts`, `*-response-schema.ts` and `index.ts` (a barrel with only what the screen uses). ");
        text.Append("Only the service imports `@/shared/api`.\n");
        text.Append($"- A component that is part of one layout stays beside it. Promote it to `{structure.SourceRoot}/shared/` only when {structure.SharedMinUses} or more features use it, and when promoting remove the duplicates: one function, one schema, one component (`{CodeStructureRules.PatternLocalOrShared}`).\n");
        text.Append($"- `{structure.SourceRoot}/shared/` by responsibility, each folder with a barrel (`index.ts`): {string.Join(", ", structure.SharedFolders.Select(folder => $"`{folder}`"))}. `shared` never imports from `features`.\n");
        text.Append("- No feature imports internal files of another feature; reuse goes through `shared/`.\n");
        text.Append($"- `{structure.ArchitectureTest}` checks these imports and the service naming. Keep it green; when you add a feature or a shared folder it must still pass, and do not weaken it.\n");
        if (structure.Features.Count > 0)
        {
            text.Append("- Domains of this project (screen folder; the service folder is beside it):\n");
            foreach (var feature in structure.Features.Take(40))
                text.Append($"  - `{feature.Path}/`: {string.Join(", ", feature.Screens.Select(screen => $"{screen.Resource} (`{screen.Path}`)"))}; service `{feature.ServicePath}/`.\n");
        }
        text.Append($"- Catalog patterns: `{CodeStructureRules.PatternFeatureFolders}` to `{CodeStructureRules.PatternNoDuplication}`. The review flags a flat area folder, a service hook with a UI effect, a cross-feature import and a duplicated helper ({StructureRuleCodes}); it only asks for a check.\n\n");
        AppendSourceLayout(text);
        return text.ToString();
    }

    private static void AppendSourceLayout(StringBuilder text)
    {
        text.Append("### Where files and tests go\n\n");
        foreach (var line in SourceLayoutRules.EnglishLines) text.Append("- ").Append(line).Append('\n');
        text.Append($"- Catalog pattern `{SourceLayoutRules.Pattern}`. The review flags a loose or misplaced test, a file named after a work round and an oversized new file ({SourceLayoutRuleCodes}).\n\n");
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
        var shown = resource.Label is null ? "" : $", shown to the person as \"{resource.Label}\"";
        return $"{resource.Name}{shown} (`{resource.Route}`): {string.Join("; ", parts)}{(resource.Assumed ? " [field count assumed]" : "")}.";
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
        lines.AddRange(StructureConstraints(resolved, screen));
        if (layout.Questions.Count > 0)
            lines.Add("Perguntas de formato em aberto (pergunte à pessoa, não decida em silêncio): " + string.Join(" ", layout.Questions.Take(3).Select(question => question.Text)));
        return lines;
    }

    /// <summary>As restrições de estrutura de pastas do brief: onde a tela e o service moram, e as regras de service puro e de shared.</summary>
    public static IReadOnlyList<string> StructureConstraints(ResolvedLayout resolved, ResourceLayout? screen)
    {
        var structure = resolved.Structure;
        if (!structure.UsesFeatureFolders) return [$"Organização dos arquivos: {SourceLayoutRules.PortugueseLine} (QR-UI-021 a QR-UI-023)"];
        var source = resolved.StructureRecorded ? ".spock/arquitetura/interface.json" : "recomendação do Spock, ainda não gravada";
        var where = screen is not null && structure.FeatureOf(screen.Name) is { } feature && CodeStructureAnalyzer.ScreenPath(structure, screen.Name) is { } path
            ? $" A tela de {screen.Title} fica em {path}/{structure.ScreenFile}, e o service do domínio em {feature.ServicePath}/."
            : $" Cada domínio fica em {structure.FeaturesFolder}/<domínio>/ (uma pasta por tela, com o que é só dela) e tem um service/ ao lado.";
        return
        [
            $"Estrutura de pastas do código ({source}): {CodeStyles.Label(structure.Style).ToLowerInvariant()}.{where} O service tem um arquivo por responsabilidade (*-api, *-keys, *-queries, *-request-schema, *-response-schema e index); " +
            "a mutation é pura (sem toast, navegação nem JSX: o efeito de interface fica na tela) e só o service chama a API. Componente de uma tela fica ao lado dela; " +
            $"promova para shared só o que {structure.SharedMinUses} ou mais features usam, removendo a duplicação. Uma feature nunca importa arquivo interno de outra, e {structure.ArchitectureTest} tem de continuar verde (QR-UI-007 a QR-UI-010).",
            $"Organização dos arquivos: {SourceLayoutRules.PortugueseLine} (QR-UI-021 a QR-UI-023)"
        ];
    }

    /// <summary>O recurso que o pedido cita (pelo nome ou pelo plural).</summary>
    public static ResourceLayout? Mentioned(InterfaceLayout layout, string request)
    {
        var slug = Slugs.Of(request);
        return layout.Resources.Where(resource => resource.Slug.Length >= 3).Select(resource => (resource,
                hit: slug.Contains(Root(resource.Slug), StringComparison.Ordinal) || resource.Label is { Length: >= 3 } label && slug.Contains(Root(Slugs.Of(label)), StringComparison.Ordinal)))
            .Where(item => item.hit).OrderByDescending(item => item.resource.Slug.Length).Select(item => item.resource).FirstOrDefault();
    }

    private static string Root(string slug) => slug.EndsWith('s') && slug.Length > 4 ? slug[..^1] : slug;

    public static string Portuguese(ResourceLayout resource)
    {
        var parts = new List<string>();
        if (resource.List != ListPresentations.None)
            parts.Add($"{resource.Title}: lista em {(resource.List == ListPresentations.Cards ? "cartões" : "tabela")}" +
                      (resource.FilterForm == FilterForms.None ? "" : resource.FilterForm == FilterForms.Drawer ? " com busca e gaveta de mais filtros" : " com formulário de filtros acima") +
                      (resource.Paginated ? ", paginada no servidor" : "") + (resource.FiltersInUrl ? ", filtros e página na URL" : ""));
        else parts.Add(resource.Title);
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
        lines.AddRange(layout.Resources.Take(40).Select(resource =>
            $"**{resource.Title}:**{(resource.Label is null ? "" : $" (`{resource.Name}` no contrato)")} {Portuguese(resource)} {resource.Why}"));
        if (layout.Structure is { } structure) lines.AddRange(StructureLines(structure));
        lines.AddRange(layout.Divergences.Select(divergence => "**Decisão diferente da recomendação:** " + divergence));
        lines.AddRange(layout.Questions.Select(question => $"**Pergunta em aberto ({question.Id}):** {question.Text} Assumido por enquanto: {question.Assumption}"));
        return lines;
    }

    /// <summary>A estrutura de pastas na seção "Formato da interface" do documento de arquitetura: o estilo, o que vai em cada pasta e onde cada tela mora.</summary>
    public static IReadOnlyList<string> StructureLines(CodeStructure structure)
    {
        var lines = new List<string> { $"**Estrutura de pastas do código:** {CodeStyles.Label(structure.Style)} ({UiFrameworks.Label(structure.Framework)}). {structure.Why}" };
        lines.Add($"**Arquivos e testes:** {SourceLayoutRules.PortugueseLine}");
        if (!structure.UsesFeatureFolders) return lines;
        lines.Add($"**Service por domínio:** em `{structure.FeaturesFolder}/<domínio>/service/`, um arquivo por responsabilidade ({string.Join(", ", structure.ServiceFiles.Select(file => $"`{file}`"))}); a mutation é pura e só o service chama a API.");
        lines.Add($"**Compartilhamento:** componente de uma tela fica ao lado dela; só sobe para `{structure.SourceRoot}/shared/` ({string.Join(", ", structure.SharedFolders)}) o que {structure.SharedMinUses} ou mais features usam, sem duplicar; feature nenhuma importa arquivo interno de outra. O teste `{structure.ArchitectureTest}` confere.");
        lines.AddRange(structure.Features.Take(40).Select(feature => $"**{feature.Domain}:** `{feature.Path}/` com {string.Join(", ", feature.Screens.Select(screen => $"{screen.Resource} (`{screen.Path}`)"))}; service em `{feature.ServicePath}/`."));
        return lines;
    }
}
