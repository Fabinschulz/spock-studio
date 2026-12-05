namespace Mariliz.Application.Context;

/// <summary>
/// O orçamento do pacote pelo destino (docs/project-brain/README.md §4.7). Cada canal tem o teto do que aguenta receber: o hook de abertura
/// de sessão entra em todo prompt de começo de conversa, o resource é lido pela IDE sem ninguém pedir, a ferramenta e a CLI são pedidos
/// explícitos. O fluxo interno usa uma fração do que a finalidade do modelo permite gastar numa execução (Model Hub).
/// </summary>
public static class ContextBudgets
{
    /// <summary>Quanto do teto de uma execução do fluxo de engenharia o pacote de contexto pode tomar.</summary>
    public const double InternalShare = 0.25;

    private static readonly Dictionary<string, int> Ceilings = new(StringComparer.Ordinal)
    {
        [ContextChannels.SessionHook] = 2_000,
        [ContextChannels.McpResource] = 4_000,
        [ContextChannels.McpTool] = ContextEngine.MaxBudget,
        [ContextChannels.Cli] = ContextEngine.MaxBudget,
        [ContextChannels.Internal] = ContextEngine.MaxBudget
    };

    /// <summary>O teto do canal; sem canal conhecido (ou sem registro de entrega), o do motor.</summary>
    public static int Ceiling(ContextDestination destination) => Ceilings.GetValueOrDefault(destination.Channel, ContextEngine.MaxBudget);

    /// <summary>O padrão quando ninguém pediu um orçamento: o da intenção, sem passar do teto do destino.</summary>
    public static int DefaultFor(string intent, ContextDestination destination) => Math.Min(ContextIntents.DefaultBudget(intent), Ceiling(destination));

    /// <summary>
    /// O orçamento que vale: o pedido, ou o padrão do destino. Um pedido acima do teto do canal é reduzido a ele, e o motivo vai nas limitações
    /// do pacote (quem informa o seu orçamento sabe o que a IDE dele aguenta, mas o canal não é de graça).
    /// </summary>
    public static (int Budget, string? Note) Resolve(int? requested, string intent, ContextDestination destination)
    {
        if (requested is not { } asked) return (DefaultFor(intent, destination), null);
        var ceiling = Ceiling(destination);
        return asked <= ceiling
            ? (asked, null)
            : (ceiling, $"O orçamento pedido ({asked} tokens) passa do teto do canal {destination.Channel} ({ceiling}): o pacote usou {ceiling}.");
    }

    /// <summary>
    /// Para o fluxo interno: a fração do teto de tokens da finalidade do modelo que o pacote pode tomar, dentro da faixa que o motor aceita.
    /// </summary>
    public static int ForInternal(int purposeBudgetTokens) =>
        Math.Clamp((int)(purposeBudgetTokens * InternalShare), ContextEngine.MinBudget, ContextEngine.MaxBudget);
}
