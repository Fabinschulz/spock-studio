using System.Text.Json.Nodes;

namespace Mariliz.Application.Mcp;

// O servidor MCP numa pasta que ainda não tem spock.yaml: o primeiro passo de um projeto novo (Da ideia ao projeto) acontece antes de o
// Harness existir para gravar o id. Só as ferramentas que preparam e conferem o projeto novo respondem, sobre a cópia autorizada que
// contém a pasta; as demais do catálogo recusam com o motivo, em vez de sumir e deixar o agente adivinhar.
public static class NewProjectMode
{
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal)
    {
        ProjectDesignTools.PrepareTool, ProjectDesignTools.CheckTool, ProjectScaffoldTools.PrepareTool, ProjectScaffoldTools.CheckTool
    };

    public static IReadOnlySet<string> AllowedTools => Allowed;

    public const string Reason =
        "Esta pasta ainda não tem spock.yaml, então o Spock só atende o projeto novo aqui: " +
        "spock_project_design_prepare e _check, spock_project_scaffold_prepare e _check. " +
        "Para as demais ferramentas, abra o projeto no Spock, planeje e aplique o Harness (ele grava o spock.yaml com o id do projeto) e reinicie a conexão.";

    public static string Instructions() =>
        "Spock Studio numa pasta de projeto novo, ainda sem spock.yaml. Só leitura. Respondem apenas as ferramentas da jornada Da ideia ao projeto:\n" +
        string.Join('\n', McpToolGuide.Entries.Where(entry => Allowed.Contains(entry.Name)).Select(entry => $"- {entry.Name}: {entry.When}")) +
        "\n\nO resto do catálogo só responde depois que a pessoa aplicar o Harness no Spock e reiniciar esta conexão.";

    // Uma ferramenta do catálogo fora da lista permitida; nome que o Spock não conhece segue como ferramenta desconhecida.
    public static McpTool? Refuse(string name) =>
        Allowed.Contains(name) || McpToolGuide.Entries.All(entry => entry.Name != name)
            ? null
            : new McpTool(new McpToolInfo(name, name, Reason, new JsonObject()), (McpCall _) => throw new McpToolException(Reason, McpErrorCodes.PolicyDenied));
}
