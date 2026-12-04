namespace Mariliz.Application.Context;

/// <summary>
/// Quem pede o pacote de contexto (F4). A política do vínculo (<c>FeedsKnowledge</c> × <c>IdeLevel</c>) é a mesma;
/// o consumidor decide o que entra no pacote.
/// </summary>
public enum ContextConsumer
{
    /// <summary>MCP, hooks de IDE e evals: fonte com <c>IdeLevel.None</c> não aparece nem pelo nome.</summary>
    Ide = 0,

    /// <summary>Tela e CLI humanas do Spock: vê as integrações vinculadas, inclusive as fechadas à IDE.</summary>
    App = 1
}
