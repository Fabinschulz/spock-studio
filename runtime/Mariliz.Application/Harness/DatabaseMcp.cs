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

    // Conferida em 2026-12-01 contra a documentação e o código-fonte do DBHub 2.1.0, a última publicada no npm. Exige Node.js 22.5 ou mais novo.
    // Nenhum DBHub foi executado: subir de versão é decisão com teste.
    public const string Version = "2.1.0";

    // O .spock/dbhub.toml fica uma pasta abaixo da raiz do projeto, e o DBHub resolve o caminho relativo do SQLite a partir da pasta do arquivo.
    public const string ProjectRootFromConfig = "../";

    public const string ServerName = "spock-db";
    public const string ClaudeRegion = "mcpServers." + ServerName;
    public const string CursorRegion = "mcpServers." + ServerName;
    public const string CodexRegion = "mcp_servers." + ServerName;

    public const int ConnectionTimeoutSeconds = 15;

    /// <param name="sqlitePath">O caminho do arquivo SQLite como o DBHub o lê. Sem ele, relativo à pasta do .spock/dbhub.toml do projeto.</param>
    public static string Toml(IReadOnlyList<DatabaseDeclaration> databases, Func<DatabaseDeclaration, string>? sqlitePath = null)
    {
        sqlitePath ??= database => ProjectRootFromConfig + database.Path;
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
                text.Append($"database = \"{TomlEscaped(sqlitePath(database))}\"\n");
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

    private static string TomlEscaped(string value) => value.Replace("\\", "\\\\").Replace("\"", "\\\"");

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
    public static IEnumerable<string> SetupNotes(IReadOnlyList<DatabaseDeclaration> databases)
    {
        foreach (var database in databases.Where(database => DatabaseEngines.IsNetwork(database.Engine)))
            yield return $"Banco '{database.Id}' ({database.Engine}): cada pessoa informa o endereço, o banco, o usuário e a senha na tela do Spock "
                + "(Projeto, Banco de dados). A senha vai só para o cofre do sistema, nunca para arquivo do projeto.";
        foreach (var database in databases.Where(database => !DatabaseEngines.IsNetwork(database.Engine)))
            yield return $"Banco '{database.Id}' (sqlite): o arquivo {database.Path} precisa existir na máquina de cada pessoa; sem ele o Spock deixa o banco de fora, "
                + "porque o DBHub não inicia com um SQLite somente leitura que não existe.";
        if (databases.Count > 0) yield return "O DBHub 2.x exige Node.js 22.5 ou mais novo; o npx baixa o pacote na primeira vez.";
    }
}
