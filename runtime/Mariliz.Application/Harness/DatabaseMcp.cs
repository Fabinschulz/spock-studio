using System.Text;
using System.Text.Json.Nodes;

namespace Mariliz.Application.Harness;

/// <summary>
/// O que o Spock grava para ligar um banco às IDEs pelo DBHub: o arquivo de configuração, com variáveis de ambiente no lugar de
/// toda credencial, e a chave do servidor em cada IDE. Só leitura e com teto de linhas, como no projeto de referência da equipe.
/// O DBHub é um servidor externo que a IDE inicia: o Spock não o hospeda, não vê o que passa por ele e não o audita.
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
        text.Append("# As credenciais vêm das variáveis de ambiente de quem abre a IDE. Nenhum valor é gravado aqui.\n");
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

    // No Windows o Claude Code e o Cursor só iniciam o npx por um interpretador de comandos; nos outros sistemas, direto.
    // A escolha é da máquina que planeja: outra máquina vai ver a diferença no plano, que a pessoa aprova ou não.
    private static string[] Arguments(string configPath) => ["-y", $"{Package}@{Version}", $"--config={configPath}"];

    private static (string Command, string[] Args) Launch(string configPath, bool windows) =>
        windows ? ("cmd", ["/c", "npx", .. Arguments(configPath)]) : ("npx", Arguments(configPath));

    public static string ClaudeServer(string configPath, bool windows) => Json(configPath, windows);

    // O Cursor não garante a pasta em que inicia o servidor: o caminho parte da pasta aberta.
    public static string CursorServer(string configPath, bool windows) => Json("${workspaceFolder}/" + configPath, windows);

    public static string CodexServer(string configPath, bool windows)
    {
        var (command, args) = Launch(configPath, windows);
        return $"[mcp_servers.{ServerName}]\ncommand = \"{command}\"\nargs = [{string.Join(", ", args.Select(arg => $"\"{arg}\""))}]";
    }

    private static string Json(string configPath, bool windows)
    {
        var (command, args) = Launch(configPath, windows);
        return new JsonObject
        {
            ["type"] = "stdio",
            ["command"] = command,
            ["args"] = new JsonArray(args.Select(arg => (JsonNode)arg).ToArray())
        }.ToJsonString();
    }

    /// <summary>As variáveis que a pessoa precisa definir no ambiente da IDE, por banco.</summary>
    public static IEnumerable<string> VariableNotes(IReadOnlyList<DatabaseDeclaration> databases) =>
        databases.Where(database => database.Variables.Count > 0)
            .Select(database => $"Banco '{database.Id}' ({database.Engine}): defina no ambiente da IDE {string.Join(", ", database.Variables)}. O Spock não grava os valores.");
}
