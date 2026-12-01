using System.Text;
using System.Text.Json.Nodes;

namespace Mariliz.Application.Harness;

/// <summary>
/// O banco da equipe nas IDEs. O projeto versiona o arquivo de configuração do DBHub (<see cref="Toml"/>: variáveis de ambiente no lugar
/// de toda credencial, somente leitura e com teto de linhas, como no projeto de referência da equipe) e uma chave que chama
/// <c>spock db</c>. O endereço, o usuário e a senha ficam na máquina de cada pessoa (pasta de dados e cofre do sistema) e o Spock os
/// entrega ao DBHub, em memória, quando a IDE inicia o servidor.
/// O DBHub é um servidor externo: o Spock o inicia, mas não vê o que passa por ele e não o audita.
/// </summary>
public static class DatabaseMcp
{
    public const string Package = "@bytebase/dbhub";

    // A versão que a equipe já usa na referência. Não foi conferida a configuração das versões 2.x; subir é decisão com teste.
    public const string Version = "1.4.0";

    public const string ServerName = "spock-db";
    public const string ClaudeRegion = "mcpServers." + ServerName;
    public const string CursorRegion = "mcpServers." + ServerName;
    public const string CodexRegion = "mcp_servers." + ServerName;

    public const int ConnectionTimeoutSeconds = 15;

    public static string Toml(IReadOnlyList<DatabaseDeclaration> databases)
    {
        var text = new StringBuilder();
        text.Append("# Gerado pelo Spock Studio a partir de 'databases' no spock.yaml. Não edite à mão: mude a declaração e planeje de novo.\n");
        text.Append("# Sem credencial: o comando spock db entrega os valores das variáveis ao processo do DBHub, a partir do cofre do sistema desta máquina.\n");
        foreach (var database in databases.OrderBy(item => item.Id, StringComparer.Ordinal))
        {
            text.Append("\n[[sources]]\n");
            text.Append($"id = \"{database.Id}\"\n");
            text.Append($"type = \"{database.Engine}\"\n");
            if (DatabaseEngines.IsNetwork(database.Engine))
            {
                text.Append($"host = \"${{{database.HostVariable}}}\"\n");
                text.Append($"port = {database.EffectivePort}\n");
                text.Append($"database = \"${{{database.NameVariable}}}\"\n");
                text.Append($"user = \"${{{database.UserVariable}}}\"\n");
                text.Append($"password = \"${{{database.PasswordVariable}}}\"\n");
                text.Append($"sslmode = \"{(database.Ssl ? "require" : "disable")}\"\n");
                text.Append($"connection_timeout = {ConnectionTimeoutSeconds}\n");
            }
            else
            {
                text.Append($"database = \"{database.Path}\"\n");
            }
        }
        foreach (var database in databases.OrderBy(item => item.Id, StringComparer.Ordinal))
        {
            text.Append("\n# Somente leitura e com teto de linhas; o esquema muda por migração, não por aqui.\n");
            text.Append("[[tools]]\n");
            text.Append("name = \"execute_sql\"\n");
            text.Append($"source = \"{database.Id}\"\n");
            text.Append("readonly = true\n");
            text.Append($"max_rows = {database.EffectiveMaxRows}\n");
        }
        return text.ToString();
    }

    /// <summary>O que o comando <c>spock db</c> executa: no Windows o npx só inicia por um interpretador de comandos.</summary>
    public static (string Command, string[] Args) DbHubCommand(string configPath, bool windows)
    {
        string[] args = ["-y", $"{Package}@{Version}", $"--config={configPath}"];
        return windows ? ("cmd", ["/c", "npx", .. args]) : ("npx", args);
    }

    // Nada específico do sistema nem da máquina: o projeto versiona o mesmo texto para todo mundo.
    public static string ClaudeServer() => Json("db", "--project-dir", ".");

    // O Cursor não garante a pasta em que inicia o servidor: o caminho parte da pasta aberta.
    public static string CursorServer() => Json("db", "--project-dir", "${workspaceFolder}");

    public static string CodexServer() => $"[mcp_servers.{ServerName}]\ncommand = \"spock\"\nargs = [\"db\", \"--project-dir\", \".\"]";

    private static string Json(params string[] args) => new JsonObject
    {
        ["type"] = "stdio",
        ["command"] = "spock",
        ["args"] = new JsonArray(args.Select(arg => (JsonNode)arg).ToArray())
    }.ToJsonString();

    /// <summary>O que a pessoa precisa fazer em cada máquina para o banco responder.</summary>
    public static IEnumerable<string> SetupNotes(IReadOnlyList<DatabaseDeclaration> databases) =>
        databases.Where(database => DatabaseEngines.IsNetwork(database.Engine))
            .Select(database => $"Banco '{database.Id}' ({database.Engine}): cada pessoa informa o endereço, o banco, o usuário e a senha na tela do Spock "
                + "(Projeto, Banco de dados). A senha vai só para o cofre do sistema, nunca para arquivo do projeto.");
}
