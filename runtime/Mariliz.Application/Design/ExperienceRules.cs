using System.Globalization;
using System.Text;

namespace Mariliz.Application.Design;

/// <summary>
/// As melhorias de uso e de engenharia que todo projeto React do Spock tem (ícones por intenção, fronteira de erro, esqueleto de carregamento, cache
/// do servidor, responsividade e divisão do pacote por rota), numa fonte só: o esqueleto nasce assim, o Harness e o pedido ao agente dizem o mesmo
/// e o juiz de interface aponta o que sair disso. Padrões <c>REF-R4</c>, <c>REF-R10</c> e <c>REF-R28</c> a <c>REF-R31</c> do catálogo.
/// </summary>
public static class ExperienceRules
{
    /// <summary>A pasta das fronteiras de erro e dos estados de carregamento, e o vocabulário de ícones.</summary>
    public const string FeedbackFolder = "src/shared/ui/feedback";

    public const string ErrorBoundaryFile = FeedbackFolder + "/error-boundary.tsx";
    public const string ErrorFallbackFile = FeedbackFolder + "/error-fallback.tsx";
    public const string RouteBoundaryFile = FeedbackFolder + "/route-boundary.tsx";
    public const string SkeletonFile = FeedbackFolder + "/page-skeleton.tsx";
    public const string IconsFile = "src/shared/ui/icons.ts";

    /// <summary>Espera antes de mostrar o esqueleto: carga rápida não pisca.</summary>
    public const int SkeletonDelayMs = 250;

    public const string RuleCodes = "QR-UI-024 to QR-UI-033";

    /// <summary>O ícone de cada intenção de ação, do kit: a mesma ação tem sempre o mesmo ícone.</summary>
    public static readonly IReadOnlyList<(string Intent, string Icon)> ActionIcons =
    [
        ("create", "AddIcon"), ("edit", "EditIcon"), ("remove", "DeleteIcon"), ("save", "SaveIcon"), ("back", "ArrowBackIcon"),
        ("search", "SearchIcon"), ("filter", "FilterIcon"), ("refresh", "ReloadIcon"), ("export", "DownloadIcon"), ("upload", "UploadIcon"),
        ("view", "EyeShowIcon"), ("settings", "SettingIcon")
    ];

    public const string HomeIcon = "Home01Icon";
    public const string FallbackIcon = "FileIcon";

    // Começo de palavra do nome do destino, sem acento, para o ícone do kit. A ordem importa: a primeira que casa vence.
    private static readonly (string Prefix, string Icon)[] Subjects =
    [
        ("usuario", "UserGroupIcon"), ("user", "UserGroupIcon"), ("equipe", "UserGroupIcon"), ("perfil", "IdCardIcon"), ("perfis", "IdCardIcon"),
        ("candidat", "UsersCommunityIcon"), ("client", "UsersCommunityIcon"), ("pessoa", "UsersCommunityIcon"), ("contato", "UsersCommunityIcon"),
        ("relatorio", "ReportIcon"), ("report", "ReportIcon"), ("auditoria", "ReportIcon"), ("configura", "SettingIcon"), ("setting", "SettingIcon"),
        ("preferencia", "SettingIcon"), ("empresa", "BriefcaseIcon"), ("organiza", "BriefcaseIcon"), ("vaga", "BriefcaseLineIcon"),
        ("entrevista", "CalendarIcon"), ("agenda", "CalendarIcon"), ("calendario", "CalendarIcon"), ("evento", "CalendarIcon"),
        ("plano", "WalletIcon"), ("assinatura", "WalletIcon"), ("cobranca", "WalletIcon"), ("finance", "WalletIcon"), ("pagamento", "WalletIcon"), ("fatura", "WalletIcon"),
        ("pedido", "TicketIcon"), ("order", "TicketIcon"), ("venda", "TicketIcon"), ("chamado", "TicketIcon"), ("ticket", "TicketIcon"),
        ("produto", "LayersIcon"), ("product", "LayersIcon"), ("catalog", "LayersIcon"), ("estoque", "LayersIcon"), ("stock", "LayersIcon"), ("inventory", "LayersIcon"),
        ("tenant", "BriefcaseIcon"), ("company", "BriefcaseIcon"), ("onboarding", "RegistrationIcon"), ("operac", "WorkflowIcon"), ("operation", "WorkflowIcon"),
        ("referencia", "BookIcon"), ("reference", "BookIcon"), ("chave", "KeyIcon"), ("customer", "UsersCommunityIcon"), ("invoice", "WalletIcon"), ("payment", "WalletIcon"),
        ("billing", "WalletIcon"), ("event", "CalendarIcon"), ("schedule", "CalendarIcon"), ("fila", "ListViewRectangleIcon"), ("queue", "ListViewRectangleIcon"),
        ("sincroniza", "UpdateIcon"), ("sync", "UpdateIcon"), ("erro", "AlertIcon"), ("error", "AlertIcon"), ("falha", "AlertIcon"),
        ("notifica", "NotificationIcon"), ("alerta", "NotificationIcon"), ("dashboard", "DashboardIcon"), ("painel", "DashboardIcon"), ("indicador", "DashboardIcon"),
        ("integra", "PlugIcon"), ("webhook", "PlugIcon"), ("conex", "PlugIcon"), ("mensage", "ChatIcon"), ("conversa", "ChatIcon"),
        ("documento", "FolderIcon"), ("arquivo", "FolderIcon"), ("anexo", "FolderIcon")
    ];

    // Para os destinos sem assunto conhecido: cada um leva um ícone diferente, porque todos com o mesmo não ajudam a achar nada.
    private static readonly string[] Neutral = [FallbackIcon, "BoardIcon", "ArchiveIcon", "LayoutIcon", "TargetIcon", "PulseIcon", "FlagIcon", "DatabaseIcon", "LibraryIcon", "PinIcon"];

    /// <summary>O ícone de cada destino, na ordem: o do assunto e, para o que não tem assunto conhecido, um neutro que nenhum outro destino usa.</summary>
    public static IReadOnlyList<string> NavigationIcons(IReadOnlyList<string> labels)
    {
        var icons = labels.Select(NavigationIcon).ToList();
        var used = icons.Where(icon => icon != FallbackIcon).ToHashSet(StringComparer.Ordinal);
        for (var index = 0; index < icons.Count; index++)
        {
            if (icons[index] != FallbackIcon) continue;
            icons[index] = Neutral.FirstOrDefault(icon => !used.Contains(icon)) ?? FallbackIcon;
            used.Add(icons[index]);
        }
        return icons;
    }

    /// <summary>O ícone do kit que ajuda a achar o destino pelo assunto; sem assunto conhecido, o genérico.</summary>
    public static string NavigationIcon(string label)
    {
        var words = Plain(label).Split([' ', '-', '_', '/'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var (prefix, icon) in Subjects)
            if (words.Any(word => word.StartsWith(prefix, StringComparison.Ordinal))) return icon;
        return FallbackIcon;
    }

    private static string Plain(string text)
    {
        var plain = new StringBuilder();
        foreach (var character in text.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                plain.Append(char.ToLowerInvariant(character));
        return plain.ToString();
    }

    /// <summary>A parte da regra do Harness (inglês) que vale para qualquer React.</summary>
    public static readonly string EnglishSection =
        "### Resilience and performance\n\n" +
        $"- Errors: a route error boundary around the page content (`{RouteBoundaryFile}`), keyed on the path, inside the shell so the navigation stays; it resets the TanStack Query errors on retry. " +
        "An app-level boundary wraps the whole app. The fallback says what happened and offers a retry; a failed chunk download offers a page reload.\n" +
        $"- Loading: a skeleton when the shape is known (the kit's `skeleton` prop on `DataTable`, fields and buttons, or MUI `Skeleton`), shown only after {SkeletonDelayMs} ms, inside `role=\"status\"` with `aria-busy`; " +
        "a labelled progress only when the shape is unknown. Never a blank screen or a loose \"loading\" text.\n" +
        "- Server state lives in TanStack Query (query key factory, `staleTime` and `gcTime` set once in the query client, no retry on 4xx, no refetch on focus), never in `useEffect` plus `useState` or copied into a global store. " +
        "Local UI state stays local; list filters go in the URL. A paginated or filtered list keeps the previous data while the next page loads (`placeholderData: keepPreviousData`), " +
        "and ending the session (logout, or a 401 with no refresh) empties the cache (`src/shared/query/session-cache.ts`).\n" +
        "- Forms: every form validates with a zod schema (`resolver`), shows the error on the field, and puts the server's field errors on the same fields.\n" +
        "- Responsive: layouts use breakpoints (`{ xs, md }`) and flexible widths; no fixed width wider than 390px without a narrow-screen value, and no horizontal scroll.\n" +
        "- Performance: every route screen is loaded with `React.lazy` and `Suspense`; a heavy optional component (chart, editor) is lazy too.\n" +
        "- Missing data: screens, formatters and tests write \"Sem dado\" (`NO_DATA` in the page model, when the project has one). Never an em dash or an en dash, alone or as a separator.\n";

    /// <summary>A parte da regra do Harness (inglês) sobre ícones, quando o design system é o kit.</summary>
    public static readonly string EnglishIcons =
        "### Icons\n\n" +
        "- Icons help the person find things; they are not decoration. One set only: the kit's. Put them on navigation items, the main action of a screen or card, table row actions, " +
        "destructive or risky actions, and empty or error states. Do not put one on every button, in titles or field labels, and never use different icons for the same action.\n" +
        $"- Use the intent vocabulary (`{IconsFile}`): " + string.Join(", ", ActionIcons.Select(item => $"`{item.Intent}` is `{item.Icon}`")) + ".\n" +
        "- An icon next to text is decorative (`aria-hidden`, the default of the kit icons); an icon-only button needs an accessible name and a tooltip; an icon is never the only signal.\n";

    /// <summary>As restrições do brief e do pedido ao agente (português).</summary>
    public static readonly string PortugueseLine =
        "tela carregada por rota com React.lazy; fronteira de erro por rota, com nova tentativa; esqueleto (ou indicador com rótulo) enquanto carrega; dados do servidor no TanStack Query, " +
        "sem useEffect para buscar; lista paginada mantém os dados anteriores; sair ou receber 401 limpa o cache; formulário valida por esquema; " +
        "layout por breakpoint, sem largura fixa que corte no celular; dado ausente é \"Sem dado\", na tela, no formatador e no teste, nunca travessão nem meia-risca";

    public static readonly string PortugueseIcons =
        "ícones do kit só onde ajudam a achar (navegação, ação principal, ações de tabela e de risco, vazio e erro), o mesmo ícone para a mesma ação, " +
        "nome acessível e dica em botão só com ícone, e o ícone nunca como único sinal";
}
