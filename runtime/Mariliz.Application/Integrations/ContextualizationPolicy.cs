namespace Mariliz.Application.Integrations;

/// <param name="FeedsKnowledge">Os itens servem de contexto aos agentes e ao assistente do Spock (índice e provedor de IA).</param>
/// <param name="Ide">O que chega às IDEs conectadas pelo MCP. Arquivos antigos, sem este campo, ficam em <see cref="IdeLevel.Summary"/>,
/// que é o que as IDEs já recebiam.</param>
/// <param name="TrackProgress">Ao iniciar a análise de uma tarefa, o Spock comenta no card do provedor e move o status para "em andamento".
/// Escreve no provedor, então nasce desligada e só a pessoa liga; arquivos antigos, sem este campo, ficam desligados.</param>
// Nasce fechada: sincronizar não autoriza alimentar o conhecimento do projeto. A IDE recebe só o resumo, sem títulos.
public sealed record ContextualizationPolicy(bool FeedsKnowledge, IdeLevel Ide = IdeLevel.Summary, bool TrackProgress = false)
{
    public static readonly ContextualizationPolicy Closed = new(false);
}
