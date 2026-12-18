using static Mariliz.Application.Design.InterfaceLayoutRules;

namespace Mariliz.Application.Design;

/// <summary>
/// Decide o formato da interface a partir dos sinais do escopo: o tipo do projeto, a navegação e, por recurso, a lista, o filtro, criar, editar,
/// detalhe e apagar. Determinístico e sem modelo: o mesmo escopo dá a mesma análise. Toda decisão cita uma regra de <see cref="InterfaceLayoutRules"/>
/// e o número que a sustenta; o que o escopo não diz vira pergunta objetiva com o que foi assumido, nunca silêncio.
/// </summary>
public static class InterfaceLayoutAnalyzer
{
    private const string DefaultArea = "Principal";

    public static InterfaceLayout Analyze(InterfaceSignals signals, DeclaredLayout? declared = null)
    {
        var questions = new List<LayoutQuestion>();
        var divergences = new List<string>();
        var resources = signals.Resources.Select(resource => Resource(resource, signals)).ToList();

        var (kind, kindWhy) = Kind(signals, questions);
        var navigation = Navigation(signals, kind, resources);
        AskOpenQuestions(signals, kind, questions);

        var origin = InterfaceLayout.Recommended;
        var usable = declared is { Reason: { Length: > 0 } } ? declared : null;
        if (declared is not null && usable is null)
            divergences.Add("A decisão do desenho (tipo, navegação ou padrões) não traz o motivo, então não foi aplicada: a recomendação do Spock continua valendo. Escreva \"reason\" para registrá-la.");
        if (usable is not null)
        {
            if (usable.Kind is { } declaredKind && declaredKind != kind)
            {
                divergences.Add($"Tipo: o desenho decidiu {InterfaceKinds.Label(declaredKind)} no lugar de {InterfaceKinds.Label(kind)}. Motivo: {usable.Reason}");
                kind = declaredKind;
                kindWhy = $"Decidido no desenho: {usable.Reason}";
                origin = InterfaceLayout.DeclaredOrigin;
            }
            if (usable.Navigation is { } declaredNavigation && declaredNavigation != navigation.Kind)
            {
                divergences.Add($"Navegação: o desenho decidiu {NavigationKinds.Label(declaredNavigation)} no lugar de {NavigationKinds.Label(navigation.Kind)}. Motivo: {usable.Reason}");
                navigation = navigation with
                {
                    Kind = declaredNavigation,
                    Collapsible = declaredNavigation == NavigationKinds.Sidebar && signals.Destinations >= CollapsibleMinDestinations,
                    Grouped = declaredNavigation == NavigationKinds.Sidebar && navigation.Areas.Count >= 2,
                    MobileDrawer = declaredNavigation == NavigationKinds.Sidebar || signals.Destinations > 3,
                    Why = $"Decidido no desenho: {usable.Reason}"
                };
                origin = InterfaceLayout.DeclaredOrigin;
            }
            resources = ApplyResourceChoices(resources, usable, divergences, ref origin);
        }

        // A estrutura de pastas do código sai do framework e dos recursos já decididos; a escolha de outro estilo só vale com o motivo.
        var framework = signals.UiFramework ?? (signals.SsrStack ? UiFrameworks.Next : UiFrameworks.React);
        var structure = CodeStructureAnalyzer.Recommend(framework, resources, usable?.Structure, usable?.Reason);
        if (structure.Origin == CodeStructure.DeclaredOrigin)
        {
            divergences.Add($"Estrutura de pastas: o desenho decidiu {CodeStyles.Label(structure.Style).ToLowerInvariant()} no lugar de {CodeStyles.Label(CodeStyles.FeatureFolders).ToLowerInvariant()}. Motivo: {usable!.Reason}");
            origin = InterfaceLayout.DeclaredOrigin;
        }

        // A profundidade da rota depende do que ficou decidido por recurso (página própria e subcoleções empurram uma camada).
        var breadcrumb = Depth(resources, signals) >= BreadcrumbMinDepth;
        navigation = navigation with { Breadcrumb = breadcrumb };

        return new InterfaceLayout(kind, kindWhy, navigation, resources, LayoutSignals.From(signals), questions, declared, divergences, origin, structure);
    }

    private static (string Kind, string Why) Kind(InterfaceSignals signals, List<LayoutQuestion> questions)
    {
        var realtime = signals.Realtime ? " Há atualização em tempo real: as telas precisam de um canal de atualização, e o estado de conexão é parte do formato." : "";
        if (signals.PublicContent && signals.Authenticated)
            return (InterfaceKinds.Hybrid, "Há conteúdo público (páginas que qualquer pessoa abre) e uma área autenticada. A área pública pede endereço e HTML próprios por página; o painel vive atrás do login." + realtime);
        if (signals.PublicContent)
            return (InterfaceKinds.Site, "O conteúdo é público e sem login: cada página tem endereço, título e HTML próprios (site de várias páginas)." + realtime);

        if (!signals.Authenticated && signals.Resources.Any(resource => resource.HasForm))
            questions.Add(new("auth", "O painel exige login ou o acesso é aberto? Sem esse dado a análise assumiu painel autenticado.", "Painel autenticado (SPA) com guarda de rota."));
        return (InterfaceKinds.Spa, (signals.Authenticated ? "Painel autenticado: " : "Sem sinal de conteúdo público: ") +
            "as telas são trocadas no cliente depois do login, os dados vêm por consulta e nenhuma página precisa ser lida por buscador." + realtime);
    }

    private static NavigationLayout Navigation(InterfaceSignals signals, string kind, IReadOnlyList<ResourceLayout> resources)
    {
        var destinations = signals.Destinations;
        var areas = Areas(signals);
        var grouped = areas.Count >= 2;

        string navigation, why;
        if (kind == InterfaceKinds.Site)
        {
            navigation = NavigationKinds.TopBar;
            why = $"Site público: barra superior com as {Math.Max(destinations, 1)} seções e rodapé; o menu lateral é de painel.";
        }
        else if (destinations <= TopBarMaxDestinations && signals.Areas < SidebarMinAreas)
        {
            navigation = NavigationKinds.TopBar;
            why = $"{destinations} destino(s) em {Math.Max(signals.Areas, 1)} área(s): cabe numa barra superior (até {TopBarMaxDestinations} destinos e menos de {SidebarMinAreas} áreas).";
        }
        else
        {
            navigation = NavigationKinds.Sidebar;
            why = destinations > TopBarMaxDestinations
                ? $"{destinations} destinos passam de {TopBarMaxDestinations}: o menu lateral comporta a lista inteira, agrupada por área."
                : $"{signals.Areas} áreas (a partir de {SidebarMinAreas}) pedem o agrupamento do menu lateral.";
        }
        if (kind == InterfaceKinds.Hybrid) why += " A área pública mantém a própria barra superior, sem o menu do painel.";

        var sidebar = navigation == NavigationKinds.Sidebar;
        return new NavigationLayout(navigation, sidebar && destinations >= CollapsibleMinDestinations, sidebar && grouped, false, sidebar || destinations > 3, why, areas);
    }

    // O menu agrupa pelas áreas; um recurso sem área vai para "Principal". Singletons da mesma área viram submenu a partir de SubmenuMinChildren.
    private static List<NavigationArea> Areas(InterfaceSignals signals)
    {
        var groups = new List<(string Name, List<ResourceSignal> Items)>();
        foreach (var resource in signals.Resources.Where(resource => resource.List || resource.Singleton))
        {
            var name = string.IsNullOrWhiteSpace(resource.Area) ? DefaultArea : resource.Area!;
            var group = groups.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            if (group.Items is null) groups.Add(group = (name, []));
            group.Items.Add(resource);
        }
        return [.. groups.Select(group => new NavigationArea(group.Name, [.. group.Items.Select(item => item.Name)], group.Items.Count(item => item.Singleton) >= SubmenuMinChildren))];
    }

    private static ResourceLayout Resource(ResourceSignal resource, InterfaceSignals signals)
    {
        var assumed = resource.Fields is null && !signals.ContractRead;
        var fields = resource.Fields ?? AssumedFields;
        var reasons = new List<string>();

        var list = !resource.List ? ListPresentations.None
            : (signals.PublicContent && !resource.HasForm && !resource.Delete) ? ListPresentations.Cards : ListPresentations.Table;
        var paginated = resource.List && (resource.Paginated || (!signals.ContractRead && fields >= PagedListMinFields && !resource.Singleton && list == ListPresentations.Table));
        var filterForm = !resource.List ? FilterForms.None
            : resource.Filters > InlineFiltersMax ? FilterForms.Drawer
            : resource.Filters > 0 || paginated ? FilterForms.Inline : FilterForms.None;
        if (resource.List)
            reasons.Add(list == ListPresentations.Cards ? "Lista em cartões (conteúdo público somente leitura)." : "Lista em tabela.");
        if (filterForm == FilterForms.Drawer)
            reasons.Add($"{resource.Filters} filtros passam de {InlineFiltersMax}: a barra traz a busca e o resto fica numa gaveta de \"mais filtros\".");
        else if (filterForm == FilterForms.Inline)
            reasons.Add(resource.Filters > 0
                ? $"{resource.Filters} filtro(s), até {InlineFiltersMax}: formulário de filtros na barra acima da lista."
                : "Lista paginada sem filtros declarados: pelo menos a busca na barra acima.");
        if (paginated) reasons.Add("Paginada no servidor, com o estado na URL.");

        string? create = null, edit = null;
        if (resource.HasForm)
        {
            string pattern, reason;
            if (resource.Singleton && fields <= ModalMaxFields)
            {
                (pattern, reason) = (InteractionPatterns.Card, $"{fields} campo(s) numa tela de conta: o formulário fica no cartão da própria tela, com a ação no rodapé.");
            }
            else
            {
                (pattern, reason) = FormPattern(fields, resource.Relations, assumed);
            }
            create = resource.Create ? pattern : null;
            edit = resource.Update ? pattern : null;
            reasons.Add(reason + (resource.Create && resource.Update ? " Criar e editar usam o mesmo formulário." : ""));
        }

        string? detail = null;
        if (resource.Detail)
        {
            detail = fields >= DetailPageMinFields || resource.ChildCollections > 0 ? InteractionPatterns.Page : InteractionPatterns.Drawer;
            reasons.Add(detail == InteractionPatterns.Page
                ? (resource.ChildCollections > 0 ? $"Detalhe com {resource.ChildCollections} subcoleção(ões): página própria com abas." : $"Detalhe com {fields} campos (a partir de {DetailPageMinFields}): página própria.")
                : $"Detalhe de {fields} campos, sem subcoleções: gaveta de leitura ao lado da lista.");
        }
        if (resource.Delete) reasons.Add("Apagar sempre pede confirmação numa janela, e a ação só aparece para quem tem a permissão.");

        var area = string.IsNullOrWhiteSpace(resource.Area) ? null : resource.Area;
        var route = area is not null && Slugs.Of(area) != Slugs.Of(DefaultArea) && signals.Areas >= 2 ? $"/{Slugs.Of(area)}/{resource.Slug}" : $"/{resource.Slug}";
        return new ResourceLayout(resource.Name, resource.Slug, area, list, filterForm, paginated, filterForm != FilterForms.None, create, edit, detail, resource.Delete, route, assumed, string.Join(" ", reasons));
    }

    private static List<ResourceLayout> ApplyResourceChoices(List<ResourceLayout> resources, DeclaredLayout declared, List<string> divergences, ref string origin)
    {
        var result = new List<ResourceLayout>(resources);
        foreach (var choice in declared.Resources)
        {
            var slug = Slugs.Of(choice.Name);
            var index = result.FindIndex(resource => resource.Slug == slug);
            if (index < 0)
            {
                divergences.Add($"\"{choice.Name}\" não é um recurso reconhecido; a escolha foi ignorada.");
                continue;
            }
            var current = result[index];
            var updated = current with
            {
                Create = current.Create is not null && choice.Create is not null ? choice.Create : current.Create,
                Edit = current.Edit is not null && choice.Edit is not null ? choice.Edit : current.Edit,
                Detail = current.Detail is not null && choice.Detail is not null ? choice.Detail : current.Detail
            };
            if (updated == current) continue;
            divergences.Add($"{current.Name}: o desenho decidiu {Describe(updated)} no lugar de {Describe(current)}. Motivo: {declared.Reason}");
            result[index] = updated with { Why = updated.Why + $" Decidido no desenho: {declared.Reason}" };
            origin = InterfaceLayout.DeclaredOrigin;
        }
        return result;
    }

    private static string Describe(ResourceLayout resource) =>
        string.Join(", ", new[] { Part("criar", resource.Create), Part("editar", resource.Edit), Part("detalhe", resource.Detail) }.Where(text => text is not null));

    private static string? Part(string name, string? pattern) => pattern is null ? null : $"{name} em {InteractionPatterns.Label(pattern).ToLowerInvariant()}";

    private static int Depth(IReadOnlyList<ResourceLayout> resources, InterfaceSignals signals)
    {
        var depth = resources.Count > 0 ? 2 : 1;
        if (resources.Any(resource => resource.Create == InteractionPatterns.Page || resource.Edit == InteractionPatterns.Page || resource.Detail == InteractionPatterns.Page)) depth++;
        if (signals.Resources.Any(resource => resource.ChildCollections > 0 && resource.Detail)) depth++;
        return depth;
    }

    private static void AskOpenQuestions(InterfaceSignals signals, string kind, List<LayoutQuestion> questions)
    {
        if (signals.Resources.Count == 0)
        {
            questions.Add(new("resources", "O Spock não achou recursos nem telas nos artefatos do projeto. Quais são as áreas e as telas de lista, cadastro e detalhe?",
                "Uma tela de partida e a navegação por barra superior, até a pessoa listar as telas."));
            return;
        }
        if (signals.ContractExpected && !signals.ContractRead)
            questions.Add(new("contract", "O contrato da API foi indicado, mas o Spock não o leu (endereço remoto ou arquivo fora do projeto). Coloque o OpenAPI numa pasta do projeto para a análise contar campos, filtros e paginação.",
                "Campos, filtros e paginação assumidos pelo texto da especificação."));

        var assumed = signals.Resources.Where(resource => resource.HasForm && resource.Fields is null).Select(resource => resource.Name).ToList();
        if (assumed.Count > 0 && !signals.ContractRead)
            questions.Add(new("fields", $"Quantos campos têm os formulários de {string.Join(", ", assumed.Take(5))}{(assumed.Count > 5 ? " e outros" : "")}? Sem contrato de API, a análise assumiu {AssumedFields} campos por formulário.",
                $"{AssumedFields} campos: gaveta lateral para criar e editar."));
        if (signals.Resources.Count > ConfirmResourcesAbove)
            questions.Add(new("resources-confirm", $"A análise reconheceu {signals.Resources.Count} recursos pelo texto, mais que {ConfirmResourcesAbove}. Confirme quais têm tela própria.",
                "Todos os reconhecidos têm uma entrada no menu."));
        if (kind != InterfaceKinds.Spa && !signals.SsrStack)
            questions.Add(new("seo", "O conteúdo público precisa aparecer em buscadores e ao compartilhar links? Com uma SPA em Vite o HTML sai vazio; com Next.js cada página sai pronta.",
                "A stack atual (SPA em Vite) com título e metadados definidos no cliente; sem indexação garantida."));

        if (signals.Existing is { Navigation: { } existing } current && existing == NavigationKinds.TopBar && signals.Destinations >= ExistingTopBarOverflow)
            questions.Add(new("existing-navigation", $"O projeto tem barra superior com {current.NavigationItems} itens e a análise conta {signals.Destinations} destinos. Migrar para o menu lateral ou manter a barra superior?",
                "Manter a navegação existente nas telas já criadas; telas novas seguem a recomendação."));
    }
}
