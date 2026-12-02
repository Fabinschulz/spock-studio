namespace Mariliz.Application.Context;

// Vocabulário do modelo canônico (CONTEXT_ENGINE.md §2 e §5). "stale" não é uma classificação: o item mantém a de origem e
// ganha freshness = stale.
public static class ContextClassifications
{
    public const string Discovered = "discovered";
    public const string Declared = "declared";
    public const string Approved = "approved";
    public const string Integration = "integration";
    public const string Calculated = "calculated";
    public const string Inferred = "inferred";
    // Padrão da pasta Organização: argumento de engenharia vindo de outros projetos, nunca convenção do projeto atual.
    public const string Reference = "reference";
}

public static class ContextFreshness
{
    public const string Fresh = "fresh";
    public const string Stale = "stale";
    public const string Unknown = "unknown";
}

public static class ContextIntents
{
    public const string Bootstrap = "bootstrap";
    public const string Architecture = "architecture";
    public const string Development = "development";
    public const string Management = "management";
    public const string Infrastructure = "infrastructure";
    public const string Delivery = "delivery";
    public const string Investigation = "investigation";

    // Qualquer nome que não esteja aqui é erro, não um pacote vazio.
    public static readonly IReadOnlyList<string> Available = [Bootstrap, Architecture, Development, Management, Infrastructure, Delivery, Investigation];

    // O que o spock_context_bootstrap oferece à IDE. A arquitetura continua pelas ferramentas dela e pela CLI.
    public static readonly IReadOnlyList<string> ForMcp = [Bootstrap, Development, Management, Infrastructure, Delivery, Investigation];

    // Orçamentos padrão do estudo (CONTEXT_ENGINE.md §4). O bootstrap e a arquitetura ficam em 1.500, o que o hook de sessão assume.
    public static int DefaultBudget(string intent) => intent switch
    {
        Investigation => 8000,
        Development => 6000,
        Delivery => 4000,
        Management or Infrastructure => 3000,
        _ => ContextEngine.DefaultBootstrapBudget
    };
}

/// <param name="Section">Uma das seções da intenção (identity, policies, connections, harness e warnings no bootstrap; stacks e references
/// na architecture; as das demais estão em <see cref="ContextEngine.SectionIds"/>). Na ordem de prioridade da intenção.</param>
/// <param name="Source">De onde veio: spock, mariliz.yaml, harness, o provedor da integração (jira, github…) ou cloud:aws.</param>
/// <param name="Ref">O que identifica o item na origem: id da cópia, do vínculo, do componente.</param>
public sealed record ContextItem(
    string Section,
    string Text,
    string Source,
    string Ref,
    string Classification,
    DateTimeOffset? ObservedAt,
    string Freshness);

public sealed record ContextOmission(string Section, string Ref, string Reason);

/// <param name="ContextVersion">Hash das partes persistentes (identidade, políticas, nomes das conexões, declaração do Harness):
/// muda quando algo declarado ou aprovado muda, não a cada sincronização.</param>
/// <param name="UsedTokens">Tokens do texto renderizado, que é o que a IDE recebe.</param>
/// <param name="Focus">O foco pedido (development e investigation), já normalizado; nulo sem foco.</param>
public sealed record ContextPackage(
    string ProjectId,
    string? StableId,
    string Intent,
    int BudgetTokens,
    int UsedTokens,
    string TokenMethod,
    string ContextVersion,
    DateTimeOffset ComposedAt,
    IReadOnlyList<ContextItem> Items,
    IReadOnlyList<ContextOmission> Omitted,
    IReadOnlyList<string> Limitations,
    string Text,
    ContextFocusInfo? Focus = null);
