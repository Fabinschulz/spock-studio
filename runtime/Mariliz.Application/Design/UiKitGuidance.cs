using System.Text;

namespace Mariliz.Application.Design;

/// <summary>
/// O que o agente de código recebe sobre a interface: a regra do Harness (inglês, como as demais) e as restrições do brief da tarefa
/// (português). Os dois saem da mesma decisão de design system, para não divergirem; o juiz de interface cobra o mesmo que o texto pede.
/// </summary>
internal static class UiKitGuidance
{
    public const string RuleCodes = "QR-UI-001 to QR-UI-004";

    /// <summary>As notas da regra de padrões React: o que o agente faz na interface, conforme a decisão do projeto.</summary>
    /// <param name="decision">A decisão gravada em Da ideia ao projeto; nula quando o projeto não tem.</param>
    /// <param name="kitDetected">O pacote do kit está nas dependências do projeto.</param>
    /// <param name="projectExists">O projeto já tem código React (e não só uma stack planejada).</param>
    public static IReadOnlyList<string> RuleNotes(InterfaceDecision? decision, bool kitDetected, bool projectExists)
    {
        if (decision is { UsesKit: true } || decision is null && kitDetected) return [KitRule(decision)];
        if (decision is { Choice: DesignSystemChoices.Other }) return [OtherIdentityRule(decision)];
        if (decision is { Choice: DesignSystemChoices.None }) return [Common("No design system was chosen for this project (reason: " + (decision.Reason.Length == 0 ? "not recorded" : decision.Reason) + ")")];
        return projectExists ? [AvailableRule()] : [NewProjectRule()];
    }

    private static string KitRule(InterfaceDecision? decision)
    {
        var text = new StringBuilder();
        text.Append("## User interface: `@mariliz/ui-kit`\n\n");
        text.Append(decision is null
            ? "This project already depends on `@mariliz/ui-kit` (the Organization's design system: MUI 9 and Emotion, MIT, public on npm). Build UI with it.\n\n"
            : "The project's recorded design-system decision is `@mariliz/ui-kit` (the Organization's design system: MUI 9 and Emotion, MIT, public on npm). " +
              "Build UI with it; do not replace the decision with hand-made HTML and CSS.\n\n");
        text.Append("- Wrap the app once in `Provider`: it applies the theme and the MUI `CssBaseline`. Use `<Provider cssBaseline={false}>` only if the app already has its own reset.\n");
        text.Append("- With React Router (or another router), build the theme with `initializeTheme({ overrides })` and give `MuiLink` and `MuiButtonBase` a `LinkBehavior` ");
        text.Append("(a forwarded `RouterLink` with `to={href}`), then `<Provider theme={theme}>`. Use `@mariliz/ui-kit/next` only in Next.js.\n");
        text.Append("- Load the Lato font in the app (for example `@fontsource/lato`): the kit does not bundle it.\n");
        text.Append("- Use the kit's components instead of raw `<button>`, `<input>`, `<select>`, `<textarea>`, `<table>` and hand-styled `<a>`: `Button`, `TextFormField`, ");
        text.Append("`SelectFormField`, `CheckboxFormField`, `AutocompleteField`, `Link`, and the MUI `DataGrid` for tabular data. Before building a component, search the kit with `spock_search_project`; do not copy its code.\n");
        text.Append("- Forms use `FormProvider` with `resolver={zodResolver(schema)}` (`@hookform/resolvers/zod`) and the `zod` schema the project already has for the data; ");
        text.Append("error messages go in the field's helper text, which the kit ties to the input for screen readers.\n");
        text.Append("- Colors, spacing, typography and radius come from the theme (`sx`, `useTheme`): no hex colors or ad hoc CSS for what the theme covers. Light and dark themes both must work.\n");
        text.Append("- The kit does not provide routing, data fetching or anything it does not export: use the libraries the project already has and style them with the theme.\n\n");
        text.Append(Common(null));
        return text.ToString();
    }

    private static string OtherIdentityRule(InterfaceDecision decision) =>
        $"## User interface: {decision.Identity}\n\nThe project's recorded design-system decision is another identity: {decision.Identity} (reason: {(decision.Reason.Length == 0 ? "not recorded" : decision.Reason)}). " +
        "Follow it consistently, and do not mix in a second component library or hand-roll what that identity already provides. " +
        "Do not add `@mariliz/ui-kit` without a new decision.\n\n" + Common(null);

    // Projeto novo, sem decisão: o desenho do projeto precisa decidir antes da interface.
    private static string NewProjectRule() =>
        "## User interface: decide the design system first\n\n" +
        "This new React project has no recorded design-system decision. The Organization default for React is `@mariliz/ui-kit` (MIT, public on npm, " +
        "compatible with Vite and with Next.js through `@mariliz/ui-kit/next`). Do not build screens in raw HTML and CSS while it is undecided: " +
        "ask the person to record the decision in Da ideia ao projeto (the kit, another identity, or none), then follow it.\n\n" + Common(null);

    // Projeto React que já existe sem o kit: o kit é oferecido por critérios objetivos, não imposto.
    private static string AvailableRule() =>
        "## User interface\n\nThis React project does not use `@mariliz/ui-kit`. The kit is available for new screens when the project: runs React 18 or 19, " +
        "uses Vite or Next.js, and has no other component library that owns the theme (two libraries owning the theme conflict). It does not cover routing, " +
        "data fetching or charts. Adopting it is a decision for the person (see the Organization catalog, section 4): do not mix it into screens without one.\n\n" + Common(null);

    // O que vale em qualquer decisão: estados, foco e rótulos. É o que o catálogo chama de REF-R10 e o que o juiz de interface cobra.
    private static string Common(string? prefix)
    {
        var text = new StringBuilder();
        if (prefix is not null) text.Append("## User interface\n\n").Append(prefix).Append(".\n\n");
        text.Append("### Every screen\n\n");
        text.Append("- Handle the loading, empty and error states explicitly (catalog pattern `REF-R10`): a skeleton or progress while loading, a message and a next step when empty, ");
        text.Append("the error text from the API layer with a way to retry. A button that submits is disabled and `aria-busy` while it works.\n");
        text.Append("- Accessibility: one `<h1>` per page and landmarks (`<main>`, `<nav>`); a label on every field; `aria-label` on icon-only buttons; never remove the visible focus; ");
        text.Append("everything works with the keyboard; errors are announced (`role=\"alert\"`); after navigation, move focus to the new page heading.\n");
        text.Append("- Ship a test per screen with Testing Library and an accessibility check (axe). The review flags missing ones (").Append(RuleCodes).Append(").\n");
        return text.ToString();
    }

    /// <summary>As restrições do brief da tarefa (português): curtas, com o que o juiz de interface vai cobrar.</summary>
    public static IReadOnlyList<string> TaskConstraints(InterfaceDecision decision)
    {
        var lines = new List<string>();
        switch (decision.Choice)
        {
            case DesignSystemChoices.Kit:
                lines.Add("Interface: a decisão do projeto é o @mariliz/ui-kit (.spock/arquitetura/interface.json). Envolva o app no Provider (tema e CssBaseline), use os componentes do kit " +
                          "em vez de button, input, select e table crus, formulários com FormProvider e zod, fonte Lato e as rotas pelo LinkBehavior do README do kit.");
                break;
            case DesignSystemChoices.Other:
                lines.Add($"Interface: a decisão do projeto é outra identidade ({decision.Identity}). Siga-a e não misture outra biblioteca de componentes nem o @mariliz/ui-kit sem nova decisão.");
                break;
        }
        if (decision.Choice != DesignSystemChoices.None || decision.AccessibilityRequired)
            lines.Add("Toda tela trata carregando, vazio e erro, tem rótulo em cada campo, foco visível, operação por teclado e um teste de acessibilidade" +
                      (decision.AccessibilityRequired ? " (a especificação tem requisito não funcional de acessibilidade)" : "") +
                      ". A revisão aponta o que faltar (QR-UI-001 a QR-UI-004).");
        return lines;
    }
}
