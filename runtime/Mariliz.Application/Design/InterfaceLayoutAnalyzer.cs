using static Mariliz.Application.Design.InterfaceLayoutRules;

namespace Mariliz.Application.Design;

/// <summary>
/// Decide o formato da interface a partir dos sinais do escopo: o tipo do projeto, a navegação e, por recurso, a lista, o filtro, criar, editar,
/// detalhe e apagar. Determinístico e sem modelo: o mesmo escopo dá a mesma análise. Toda decisão cita uma regra de <see cref="InterfaceLayoutRules"/>
/// e o número que a sustenta; o que o escopo não diz vira pergunta objetiva com o que foi assumido, nunca silêncio.
/// </summary>
public static class InterfaceLayoutAnalyzer
{
    /// <summary>O grupo do recurso que nenhum épico explica: o nome não diz nada e não aparece na tela.</summary>
    internal const string DefaultArea = "Principal";

    internal const string NamesQuestion = "names";

    public static InterfaceLayout Analyze(InterfaceSignals signals, DeclaredLayout? declared = null)
    {
        var questions = new List<LayoutQuestion>();
        var divergences = new List<string>();
        var resources = signals.Resources.Select(resource => Resource(resource, signals)).ToList();

        var (kind, kindWhy) = Kind(signals, questions);
        var navigation = Navigation(signals, kind);

        var origin = InterfaceLayout.Recommended;
        var usable = declared is { Reason: { Length: > 0 } } ? declared : null;
        if (declared is { Decides: true } && usable is null)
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
            resources = ApplyResourceChoices(resources, signals, usable, divergences, ref origin);
        }

        (resources, navigation) = ComposeScreens(resources, navigation, signals, declared, divergences);
        resources = ApplyLabels(resources, declared, divergences);
        resources = AssignRoutes(resources, signals.Areas, _ => true);
        AskOpenQuestions(signals, kind, resources, questions);

        // A estrutura de pastas do código sai do framework e dos recursos já decididos; a escolha de outro estilo só vale com o motivo.
        var framework = signals.UiFramework ?? (signals.SsrStack ? UiFrameworks.Next : UiFrameworks.React);
        var fromContract = signals.Resources.Count > 0 && signals.Resources.All(resource => resource.Source == SignalSources.Contract);
        var structure = CodeStructureAnalyzer.Recommend(framework, resources, usable?.Structure, usable?.Reason, fromContract);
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

    private static NavigationLayout Navigation(InterfaceSignals signals, string kind)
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
        foreach (var resource in signals.Resources.Where(resource => resource.Navigable))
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
        if (resource.ReadViews > 1)
            reasons.Add($"{resource.ReadViews} consultas de leitura no mesmo recurso: cada uma é uma aba ou seção da tela, com o formulário de filtros dela.");
        if (resource.ReadOnly)
            reasons.Add("Somente leitura: o contrato não cria, edita nem apaga registro deste recurso, então a tela não tem botão de criar nem de apagar.");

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
        if (resource.Workspace)
        {
            detail = InteractionPatterns.Page;
            reasons.Add($"Sem lista no contrato: os itens são escolhidos por identificador (ou vêm de outra tela) e a tela é a página do item" +
                        (resource.ChildCollections > 0 ? $", com {resource.ChildCollections} seção(ões) de leitura" : "") + " e as ações.");
        }
        else if (resource.Detail)
        {
            detail = fields >= DetailPageMinFields || resource.ChildCollections > 0 ? InteractionPatterns.Page : InteractionPatterns.Drawer;
            reasons.Add(detail == InteractionPatterns.Page
                ? (resource.ChildCollections > 0 ? $"Detalhe com {resource.ChildCollections} subcoleção(ões): página própria com abas." : $"Detalhe com {fields} campos (a partir de {DetailPageMinFields}): página própria.")
                : $"Detalhe de {fields} campos, sem subcoleções: gaveta de leitura ao lado da lista.");
        }
        if (resource.Delete) reasons.Add("Apagar sempre pede confirmação numa janela, e a ação só aparece para quem tem a permissão.");
        if (resource.Actions > 0) reasons.Add(ActionReason(resource));

        var area = string.IsNullOrWhiteSpace(resource.Area) ? null : resource.Area;
        // O endereço só é decidido no fim (AssignRoutes), com os nomes de tela e as telas compostas já no lugar.
        return new ResourceLayout(resource.Name, resource.Slug, area, list, filterForm, paginated, filterForm != FilterForms.None, create, edit, detail, resource.Delete, "", assumed, string.Join(" ", reasons), resource.Actions, resource.ImpactActions, resource.Workspace, resource.Label);
    }

    // As ações do contrato (POST/PUT/DELETE que não são cadastro): as de impacto, sem nada a preencher, confirmam numa janela; as que pedem dados seguem a regra de formulário.
    private static string ActionReason(ResourceSignal resource)
    {
        var text = $"{resource.Actions} ação(ões) no contrato (não são cadastro): botões " + (resource.List ? "na linha ou no topo da lista" : "na página do item");
        if (resource.ImpactActions > 0) text += $"; {resource.ImpactActions} de impacto abre(m) uma janela de confirmação antes de rodar";
        if (resource.ActionFields > 0)
        {
            var (pattern, why) = FormPattern(resource.ActionFields, 0, assumed: false);
            text += $"; a que pede dados tem {resource.ActionFields} campo(s) e abre em {InteractionPatterns.Label(pattern).ToLowerInvariant()} ({why})";
        }
        return text + ".";
    }

    // O nome do desenho nem sempre é o do contrato: ele é comparado sem acento, caixa e plural, e pelas palavras em comum com a área e os trechos de caminho do recurso.
    // O que nenhum recurso do contrato explica entra como declarado, sem rota correspondente, em vez de sumir; e o que o recurso não faz (criar numa lista de leitura) é dito.
    private static List<ResourceLayout> ApplyResourceChoices(List<ResourceLayout> resources, InterfaceSignals signals, DeclaredLayout declared, List<string> divergences, ref string origin)
    {
        var result = new List<ResourceLayout>(resources);
        foreach (var choice in declared.Resources.Where(choice => choice.ChoosesPattern))
        {
            var index = ResourceNames.Match(choice.Name, signals.Resources);
            if (index < 0 || index >= resources.Count)
            {
                var slug = Slugs.Of(choice.Name);
                if (result.Any(resource => resource.Slug == slug)) continue;
                var known = resources.Count == 0 ? "nenhum recurso lido do contrato" : $"recursos lidos: {string.Join(", ", resources.Select(resource => resource.Name))}";
                result.Add(DeclaredOnly(choice, slug, declared.Reason));
                divergences.Add($"\"{choice.Name}\" foi aceito como declarado no desenho, sem rota correspondente ({known}). Se é uma tela do painel, a API precisa expor a rota (ou o contrato lido está desatualizado); " +
                                $"se é outro nome de um recurso acima, repita a escolha com o nome de um deles em \"interfaceLayout.resources[].name\". Motivo: {declared.Reason}");
                origin = InterfaceLayout.DeclaredOrigin;
                continue;
            }
            var current = result[index];
            var inapplicable = new[] { Missing("criar", current.Create, choice.Create), Missing("editar", current.Edit, choice.Edit), Missing("detalhe", current.Detail, choice.Detail) }.Where(text => text is not null).ToList();
            if (inapplicable.Count > 0)
                divergences.Add($"\"{choice.Name}\"{(Slugs.Of(choice.Name) == current.Slug ? "" : $" (reconhecido como {current.Name})")}: {string.Join(" e ", inapplicable)} {(inapplicable.Count == 1 ? "não se aplica" : "não se aplicam")}: o contrato não tem essa operação para o recurso" +
                                (current.Actions > 0 ? "; as ações dele são botões, e as de impacto abrem confirmação em janela" : "") + ". A escolha foi ignorada.");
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

    /// <summary>
    /// Os nomes de tela informados no desenho ou pela pessoa, só no recurso de mesmo nome. Um nome que repete o de outra tela (ou "Início") é
    /// recusado: dois destinos iguais no menu não dizem para onde levam.
    /// </summary>
    internal static List<ResourceLayout> ApplyLabels(List<ResourceLayout> resources, DeclaredLayout? declared, List<string> divergences)
    {
        var result = new List<ResourceLayout>(resources);
        var names = result.Select(resource => resource.Name).ToList();
        foreach (var choice in declared?.Resources.Where(choice => choice.Label is not null && !choice.ComposesScreen) ?? [])
        {
            var index = ResourceNames.Exact(choice.Name, names);
            if (index < 0)
                divergences.Add($"O nome de tela \"{choice.Label}\" foi dado a \"{choice.Name}\", que não é um recurso lido ({string.Join(", ", names)}): use em \"interfaceLayout.resources[].name\" o nome de um deles.");
            else result[index] = result[index] with { Label = choice.Label };
        }

        var taken = new HashSet<string>(StringComparer.Ordinal) { "inicio" };
        taken.UnionWith(result.Where(resource => resource.Label is null).Select(resource => Slugs.Of(resource.Name)));
        for (var index = 0; index < result.Count; index++)
        {
            var resource = result[index];
            if (resource.Label is not { } label || taken.Add(Slugs.Of(label))) continue;
            divergences.Add($"{resource.Name}: o nome de tela \"{label}\" já é o de outro destino, então ficou o nome do recurso.");
            result[index] = resource with { Label = null };
        }
        return result;
    }

    /// <summary>
    /// A tela pedida que não é um recurso do contrato (ou que junta mais de um) entra no menu no lugar dos recursos que ela reúne, na posição do
    /// primeiro deles. Sem isso o menu seguiria o contrato e a tela que a pessoa pediu sumiria.
    /// </summary>
    private static (List<ResourceLayout> Resources, NavigationLayout Navigation) ComposeScreens(
        List<ResourceLayout> resources, NavigationLayout navigation, InterfaceSignals signals, DeclaredLayout? declared, List<string> divergences)
    {
        var result = new List<ResourceLayout>(resources);
        var areas = navigation.Areas.ToList();
        foreach (var choice in declared?.Resources.Where(choice => choice.ComposesScreen) ?? [])
        {
            var names = result.Select(resource => resource.Name).ToList();
            var unknown = choice.Covers!.Where(name => ResourceNames.Exact(name, names) < 0).ToList();
            if (unknown.Count > 0)
                divergences.Add($"A tela \"{choice.Name}\" cita em \"covers\" o que não é um recurso lido ({string.Join(", ", unknown)}): use os nomes {string.Join(", ", names)}.");

            var covered = choice.Covers!.Select(name => ResourceNames.Exact(name, names)).Where(index => index >= 0).Distinct().Select(index => result[index]).ToList();
            if (covered.Count == 0) continue;

            var own = ResourceNames.Exact(choice.Name, names);
            var screen = own >= 0 ? result[own] : ComposedScreen(choice, covered);
            if (own >= 0 && choice.Label is not null) result[own] = screen = screen with { Label = choice.Label };
            var removed = covered.Where(resource => resource.Name != screen.Name).Select(resource => resource.Name).ToList();
            if (own < 0) result.Insert(result.IndexOf(covered[0]), screen);
            result.RemoveAll(resource => removed.Contains(resource.Name));

            var target = areas.FindIndex(area => area.Items.Contains(own >= 0 ? screen.Name : covered[0].Name));
            areas = [.. areas.Select((area, index) =>
            {
                var items = area.Items.ToList();
                if (index == target && own < 0) items.Insert(items.IndexOf(covered[0].Name), screen.Name);
                items.RemoveAll(removed.Contains);
                return area with { Items = items };
            }).Where(area => area.Items.Count > 0)];
            divergences.Add($"Menu: a tela pedida \"{screen.Title}\" reúne {string.Join(", ", covered.Select(resource => resource.Name))} e entra no lugar.");
        }
        return (result, navigation with { Areas = areas });
    }

    private static ResourceLayout ComposedScreen(DeclaredResource choice, IReadOnlyList<ResourceLayout> covered)
    {
        var slug = Slugs.Of(choice.Name);
        var area = covered[0].Area;
        return new ResourceLayout(choice.Name, slug, area, ListPresentations.None, FilterForms.None, false, false, null, null, InteractionPatterns.Page, false,
            "", covered.Any(resource => resource.Assumed),
            $"Tela pedida que reúne {string.Join(", ", covered.Select(resource => resource.Name))}: cada parte segue o formato do recurso dela.",
            covered.Sum(resource => resource.Actions), covered.Sum(resource => resource.ConfirmActions), Workspace: true, Label: choice.Label);
    }

    /// <summary>
    /// O endereço de cada tela, num idioma só. Sem área, segue o contrato. Sob a área (quando há mais de uma), o trecho é o nome de tela ou o do contrato;
    /// um identificador em inglês sem nome de tela não fica ao lado da área em português: sozinho no grupo, o endereço é o da área; acompanhado, é só ele.
    /// </summary>
    internal static List<ResourceLayout> AssignRoutes(List<ResourceLayout> resources, int areas, Func<int, bool> recompute)
    {
        var result = new List<ResourceLayout>(resources);
        var taken = new HashSet<string>(result.Where((_, index) => !recompute(index)).Select(resource => resource.Route), StringComparer.Ordinal) { "/" };
        for (var index = 0; index < result.Count; index++)
        {
            if (!recompute(index)) continue;
            var resource = result[index];
            var candidates = new List<string>();
            if (resource.Area is { } area && Slugs.Of(area) != Slugs.Of(DefaultArea) && areas >= 2)
            {
                var prefix = "/" + Slugs.Of(area);
                var segment = resource.Label is { } label && Slugs.Of(label).Length > 0 ? Slugs.Of(label) : resource.Slug;
                var foreign = resource.Label is null && ResourceLabels.IsEnglish(resource.Name);
                var alone = result.Count(other => other.Area == resource.Area) == 1;
                if (alone && (foreign || "/" + segment == prefix)) candidates.Add(prefix);
                if (foreign) candidates.Add("/" + resource.Slug);
                candidates.Add($"{prefix}/{segment}");
                candidates.Add($"{prefix}/{resource.Slug}");
            }
            candidates.Add("/" + resource.Slug);

            var route = candidates.FirstOrDefault(candidate => !taken.Contains(candidate));
            for (var copy = 2; route is null; copy++)
                if (!taken.Contains($"{candidates[0]}-{copy}")) route = $"{candidates[0]}-{copy}";
            taken.Add(route);
            result[index] = resource with { Route = route };
        }
        return result;
    }

    private static string? Missing(string what, string? current, string? chosen) => current is null && chosen is not null ? what : null;

    private static ResourceLayout DeclaredOnly(DeclaredResource choice, string slug, string? reason) =>
        new(choice.Name, slug, null, ListPresentations.Table, FilterForms.None, false, false, choice.Create, choice.Edit, choice.Detail, false, $"/{slug}", true,
            $"Declarado no desenho, sem rota correspondente no contrato: a lista, os filtros e o que a API oferece não foram conferidos. Motivo: {reason}");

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

    private static void AskOpenQuestions(InterfaceSignals signals, string kind, IReadOnlyList<ResourceLayout> resources, List<LayoutQuestion> questions)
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

        if (signals.IntegrationRoutes is { Count: > 0 } integrations)
            questions.Add(new("integration", $"O contrato tem rotas só de integração entre sistemas (sem chave de acesso e sem leitura): {string.Join(", ", integrations.Take(5))}{(integrations.Count > 5 ? " e outras" : "")}. Alguma delas precisa de tela?",
                "Nenhuma tela para essas rotas: o painel não as chama."));

        var unnamed = signals.Resources.Zip(resources)
            .Where(pair => pair.First.Source == SignalSources.Contract && pair.First.Navigable && pair.Second.Label is null && !ResourceLabels.IsPortuguese(pair.First.Name))
            .Select(pair => pair.First.Name).ToList();
        if (unnamed.Count > 0)
            questions.Add(new(NamesQuestion, $"Como a pessoa chama, em português, o que o contrato nomeia {string.Join(", ", unnamed.Take(8))}{(unnamed.Count > 8 ? " e outros" : "")}? O projeto não diz. " +
                "Informe em \"interfaceLayout.resources[]\" da arquitetura, ou em \"layout.declared.resources\" de interface.json, o \"name\" do recurso e o \"label\" que aparece na tela.",
                "O menu, a tela de partida e os títulos usam o nome do contrato."));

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
