namespace Mariliz.Application.Integrations;

/// <param name="FeedsKnowledge">Os itens servem de contexto aos agentes e ao assistente do Spock (índice e provedor de IA).</param>
/// <param name="Ide">O que chega às IDEs conectadas pelo MCP. Arquivos antigos, sem este campo, ficam em <see cref="IdeLevel.Summary"/>,
/// que é o que as IDEs já recebiam.</param>
// Nasce fechada: sincronizar não autoriza alimentar o conhecimento do projeto. A IDE recebe só o resumo, sem títulos.
public sealed record ContextualizationPolicy(bool FeedsKnowledge, IdeLevel Ide = IdeLevel.Summary)
{
    public static readonly ContextualizationPolicy Closed = new(false);
}
