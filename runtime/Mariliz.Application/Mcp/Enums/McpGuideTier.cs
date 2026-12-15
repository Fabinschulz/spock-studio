namespace Mariliz.Application.Mcp;

public enum McpGuideTier
{
    /// <summary>Entra no bloco de instruções dos arquivos da equipe e no texto do servidor MCP: o agente deve chamar sem ser mandado.</summary>
    Core,

    /// <summary>Só no texto do servidor MCP: o agente chama quando a tarefa pede aquele assunto.</summary>
    Situational,

    /// <summary>Só no texto do servidor MCP: fazem parte de uma jornada que o aplicativo conduz (desenho, plano, avaliação, infraestrutura).</summary>
    Journey
}
