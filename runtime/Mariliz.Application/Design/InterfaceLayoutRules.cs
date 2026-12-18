namespace Mariliz.Application.Design;

/// <summary>O tipo de interface do projeto: uma aplicação de página única, um site de várias páginas ou os dois juntos.</summary>
public static class InterfaceKinds
{
    /// <summary>Painel autenticado de página única: rotas no cliente, dados por consulta, sem necessidade de buscador.</summary>
    public const string Spa = "spa";

    /// <summary>Site de várias páginas com conteúdo público: cada página precisa de endereço, título e HTML próprios.</summary>
    public const string Site = "site";

    /// <summary>Catálogo público indexável e painel autenticado no mesmo projeto.</summary>
    public const string Hybrid = "hybrid";

    public static readonly IReadOnlyList<string> All = [Spa, Site, Hybrid];

    public static string Label(string kind) => kind switch
    {
        Spa => "SPA autenticada (painel)",
        Site => "Site de várias páginas",
        Hybrid => "Híbrido (área pública e painel)",
        _ => kind
    };
}

public static class NavigationKinds
{
    public const string TopBar = "top-bar";
    public const string Sidebar = "sidebar";

    public static readonly IReadOnlyList<string> All = [TopBar, Sidebar];

    public static string Label(string navigation) => navigation switch
    {
        TopBar => "Barra superior",
        Sidebar => "Menu lateral",
        _ => navigation
    };
}

/// <summary>Como criar, editar ou ver o detalhe de um recurso: numa janela, numa gaveta lateral, numa página própria ou direto no cartão da tela.</summary>
public static class InteractionPatterns
{
    public const string Modal = "modal";
    public const string Drawer = "drawer";
    public const string Page = "page";
    public const string Card = "card";

    public static readonly IReadOnlyList<string> All = [Modal, Drawer, Page, Card];

    public static string Label(string pattern) => pattern switch
    {
        Modal => "Janela (modal)",
        Drawer => "Gaveta lateral (drawer)",
        Page => "Página própria",
        Card => "Formulário no cartão da tela",
        _ => pattern
    };
}

/// <summary>Como a lista de um recurso aparece: tabela de dados, cartões de conteúdo ou nada (recurso sem lista).</summary>
public static class ListPresentations
{
    public const string Table = "table";
    public const string Cards = "cards";
    public const string None = "none";
}

/// <summary>Onde o formulário de filtros da lista fica: na barra acima da lista, numa gaveta de "mais filtros" ou não existe.</summary>
public static class FilterForms
{
    public const string None = "none";
    public const string Inline = "inline";
    public const string Drawer = "drawer";
}

/// <summary>
/// Os limites e as regras de decisão do formato da interface, num lugar só e com nome. O analisador não tem número próprio: tudo o que ele
/// decide cita uma constante daqui, os testes a cobrem dos dois lados do limite e a documentação (docs/organizacao/ANALISE_FORMATO_INTERFACE.md)
/// descreve cada uma. O que veio do projeto de referência está marcado como tal; o que é regra do Spock também.
/// </summary>
public static class InterfaceLayoutRules
{
    /// <summary>Versão do formato gravado em <c>.spock/arquitetura/interface.json</c> (campo "layout").</summary>
    public const int Version = 1;

    // ---- Navegação ----
    // Referência com Next.js: menu lateral recolhível com grupos por área (Principal, Recrutamento, Administração) e gaveta só no celular.
    // O limite exato não vem da referência; é a regra do Spock: uma linha de barra superior comporta até seis destinos antes de quebrar ou esconder itens.

    /// <summary>Até este número de destinos (telas de lista e páginas avulsas) e menos de <see cref="SidebarMinAreas"/> áreas, a barra superior basta.</summary>
    public const int TopBarMaxDestinations = 6;

    /// <summary>Com tantas áreas (grupos de funcionalidades) o menu lateral agrupa melhor, mesmo com poucos destinos.</summary>
    public const int SidebarMinAreas = 3;

    /// <summary>Menu lateral recolhível (só ícones) a partir desta quantidade de destinos: a referência recolhe para dar largura às tabelas.</summary>
    public const int CollapsibleMinDestinations = 8;

    /// <summary>Páginas avulsas (conta, perfil, segurança) de uma mesma área viram submenu a partir deste número (a referência agrupa Perfil e Segurança em "Conta").</summary>
    public const int SubmenuMinChildren = 2;

    /// <summary>Migalhas de pão a partir desta profundidade de rota (área, recurso, item, subcoleção): a profundidade três já esconde onde a pessoa está.</summary>
    public const int BreadcrumbMinDepth = 3;

    /// <summary>Com mais destinos que o menu atual aguenta (barra superior existente), o analisador pergunta se deve migrar para o lateral.</summary>
    public const int ExistingTopBarOverflow = 8;

    // ---- Criar e editar ----
    // Referência: criar e editar são sempre páginas com cabeçalho de ações; só o formulário curto de auto-serviço (1 a 3 campos) fica no cartão da tela.
    // Janela e gaveta para criar e editar são regra do Spock (a referência não as usa para isso): a de até três campos segue o critério "cabe sem rolar".

    /// <summary>Até este número de campos, sem dependências, o formulário cabe numa janela (modal).</summary>
    public const int ModalMaxFields = 3;

    /// <summary>De <see cref="ModalMaxFields"/> + 1 até este número de campos, o formulário cabe numa gaveta lateral; acima, é página.</summary>
    public const int DrawerMaxFields = 6;

    /// <summary>Quantas relações com outros recursos (seleções que vêm de outra lista) sobem o formulário um degrau: janela vira gaveta, gaveta vira página.</summary>
    public const int RelationsToBump = 2;

    /// <summary>Campos assumidos quando não há contrato de API: o meio da faixa da gaveta. Fica marcado como premissa e vira pergunta.</summary>
    public const int AssumedFields = 5;

    // ---- Detalhe ----

    /// <summary>A partir deste número de campos, ou com subcoleções (abas, listas filhas), o detalhe é uma página; abaixo disso uma gaveta de leitura basta.</summary>
    public const int DetailPageMinFields = 8;

    // ---- Lista e filtros ----

    /// <summary>Até este número de filtros, o formulário fica na barra acima da lista (a referência põe busca, situação e ordem numa linha); acima, vira "mais filtros" numa gaveta.</summary>
    public const int InlineFiltersMax = 4;

    /// <summary>Lista com paginação e filtro a partir deste número de campos por linha quando o contrato não diz; abaixo, uma lista curta basta.</summary>
    public const int PagedListMinFields = 4;

    /// <summary>Quantos recursos o analisador reconhece pelo texto antes de pedir à pessoa que confirme quais têm tela (a lista cresceu mais que o escopo).</summary>
    public const int ConfirmResourcesAbove = 12;

    // ---- Ids dos padrões (catálogo de referências) ----
    public const string PatternShell = "REF-R13";
    public const string PatternRoutesByArea = "REF-R14";
    public const string PatternListWithFilters = "REF-R15";
    public const string PatternCrudPage = "REF-R16";
    public const string PatternCardForm = "REF-R17";
    public const string PatternConfirmDelete = "REF-R18";
    public const string PatternDrawerNavigation = "REF-R19";
    public const string PatternRoleNavigation = "REF-R20";
    public const string PatternLayoutAnalysis = "REF-R21";

    /// <summary>A forma de criar/editar para a quantidade de campos e de relações, e a frase que mostra a conta.</summary>
    public static (string Pattern, string Why) FormPattern(int fields, int relations, bool assumed)
    {
        var step = fields <= ModalMaxFields ? 0 : fields <= DrawerMaxFields ? 1 : 2;
        var bumped = relations >= RelationsToBump && step < 2;
        if (bumped) step++;
        var pattern = step == 0 ? InteractionPatterns.Modal : step == 1 ? InteractionPatterns.Drawer : InteractionPatterns.Page;
        var basis = (assumed ? $"{fields} campos assumidos (sem contrato)" : $"{fields} campos") +
                    (relations > 0 ? $" e {relations} relação(ões) com outros recursos" : "");
        var reason = pattern switch
        {
            InteractionPatterns.Modal => $"{basis}: cabe numa janela (até {ModalMaxFields} campos, sem muitas dependências).",
            InteractionPatterns.Drawer => bumped
                ? $"{basis}: seriam janela, mas {RelationsToBump} ou mais relações pedem mais espaço; gaveta lateral."
                : $"{basis}: de {ModalMaxFields + 1} a {DrawerMaxFields} campos cabe numa gaveta lateral, mantendo a lista visível.",
            _ => bumped
                ? $"{basis}: {RelationsToBump} ou mais relações com outros recursos pedem uma página própria."
                : $"{basis}: acima de {DrawerMaxFields} campos o formulário pede página própria, com seções e cabeçalho de ações."
        };
        return (pattern, reason);
    }
}
