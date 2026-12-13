namespace Mariliz.Application.Mcp;

// INT-03: texto compartilhado entre a tela Agentes (divergência no-connection) e o aviso do SessionStart.
// Honesto: não afirma sessão real (RealSession) nem que o MCP vá responder nesta sessão.
public static class IdeConnectionTips
{
    public const string TipCode = IdeDivergenceCodes.NoConnection;

    public static string NoConnectionMessage(string ideName) =>
        $"O {ideName} tem só as instruções do Spock neste projeto: o servidor MCP não foi gravado, porque o comando spock não foi encontrado onde o Harness foi planejado. " +
        "Instale ou atualize o Spock Studio e reaplique o Harness na tela Configurar, ou conecte a IDE pela tela Agentes.";

    /// <summary>Aviso curto para SessionStart / additional_context: causa, conserto e limite (ferramentas MCP indisponíveis).</summary>
    public static string SessionStart(string ideName) =>
        $"Spock: {NoConnectionMessage(ideName)} Enquanto isso, as ferramentas MCP do Spock não estão disponíveis nesta sessão.\n";
}
