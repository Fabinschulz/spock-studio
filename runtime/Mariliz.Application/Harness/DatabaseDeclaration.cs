using System.Text.RegularExpressions;
using YamlDotNet.Serialization;

namespace Mariliz.Application.Harness;

public static class DatabaseEngines
{
    public const string Postgres = "postgres";
    public const string Mysql = "mysql";
    public const string Mariadb = "mariadb";
    public const string SqlServer = "sqlserver";
    public const string Sqlite = "sqlite";

    public static readonly IReadOnlyList<string> All = [Postgres, Mysql, Mariadb, SqlServer, Sqlite];

    public static bool IsKnown(string engine) => All.Contains(engine, StringComparer.Ordinal);

    // SQLite é um arquivo; os demais falam por rede.
    public static bool IsNetwork(string engine) => engine != Sqlite;

    public static int DefaultPort(string engine) => engine switch
    {
        Postgres => 5432,
        Mysql or Mariadb => 3306,
        SqlServer => 1433,
        _ => 0
    };
}

/// <summary>
/// Um banco que a equipe liga às IDEs pelo Spock (spock.yaml, seção databases). A declaração nunca carrega credencial: o
/// servidor, o banco, o usuário e a senha são variáveis de ambiente com nome derivado do id, e o Spock só as referencia.
/// Os campos de credencial existem aqui só para serem recusados: o leitor de YAML ignora o que não conhece, e uma senha escrita
/// por engano passaria em silêncio para o Git.
/// </summary>
public sealed partial class DatabaseDeclaration
{
    public string Id { get; set; } = "";
    public string Engine { get; set; } = "";
    public int? Port { get; set; }
    public bool Ssl { get; set; }

    // Só no SQLite: o arquivo do banco, relativo à pasta do projeto.
    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Path { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public int? MaxRows { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Host { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Database { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? User { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Username { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Password { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? ConnectionString { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Url { get; set; }

    [YamlMember(DefaultValuesHandling = DefaultValuesHandling.OmitNull)]
    public string? Dsn { get; set; }

    public const int DefaultMaxRows = 500;
    public const int MaxRowsCeiling = 1_000;
    public const int MaxDatabases = 5;

    /// <summary>O prefixo das variáveis de ambiente: o id em maiúsculas, com "_" no lugar de "-".</summary>
    public string EnvPrefix => Id.ToUpperInvariant().Replace('-', '_');

    public string HostVariable => EnvPrefix + "_DB_HOST";
    public string NameVariable => EnvPrefix + "_DB_NAME";
    public string UserVariable => EnvPrefix + "_DB_USER";
    public string PasswordVariable => EnvPrefix + "_DB_PASSWORD";

    public IReadOnlyList<string> Variables =>
        DatabaseEngines.IsNetwork(Engine) ? [HostVariable, NameVariable, UserVariable, PasswordVariable] : [];

    public int EffectiveMaxRows => MaxRows ?? DefaultMaxRows;

    public int EffectivePort => Port ?? DatabaseEngines.DefaultPort(Engine);

    [GeneratedRegex("^[a-z][a-z0-9-]{1,30}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex(@"\.(db|sqlite|sqlite3)$")]
    private static partial Regex SqliteFilePattern();

    // O caminho vai para o YAML sem aspas e para o .toml entre aspas: nada que mude o sentido de um nem do outro.
    [GeneratedRegex(@"^[A-Za-z0-9_.][A-Za-z0-9_./ \-]*$")]
    private static partial Regex SqliteCharsPattern();

    /// <returns>A primeira falha, dita para quem edita o spock.yaml, ou nulo se a seção está certa.</returns>
    public static string? Validate(IReadOnlyList<DatabaseDeclaration>? databases, string declarationName)
    {
        if (databases is null || databases.Count == 0) return null;
        if (databases.Count > MaxDatabases) return $"{declarationName}: databases aceita até {MaxDatabases} bancos.";

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var database in databases)
        {
            if (!IdPattern().IsMatch(database.Id))
                return $"{declarationName}: o id do banco '{database.Id}' precisa ter de 2 a 31 caracteres: letras minúsculas, números e hífen, começando por letra.";
            if (!seen.Add(database.Id)) return $"{declarationName}: o banco '{database.Id}' aparece mais de uma vez.";
            if (!DatabaseEngines.IsKnown(database.Engine))
                return $"{declarationName}: o banco '{database.Id}' usa engine '{database.Engine}'; as aceitas são {string.Join(", ", DatabaseEngines.All)}.";

            if (Forbidden(database) is { } field)
                return $"{declarationName}: o banco '{database.Id}' não aceita '{field}'. O spock.yaml vai para o Git e nunca carrega credencial nem endereço: "
                    + (DatabaseEngines.IsNetwork(database.Engine)
                        ? $"apague '{field}' e informe o endereço, o banco, o usuário e a senha na tela do Spock (Projeto, Banco de dados): a senha vai para o cofre do sistema."
                        : $"apague '{field}'; o SQLite usa só 'path'.");

            if (DatabaseEngines.IsNetwork(database.Engine))
            {
                if (database.Path is not null) return $"{declarationName}: o banco '{database.Id}' ({database.Engine}) não usa 'path'; só o SQLite.";
                if (database.Port is { } port && port is < 1 or > 65535) return $"{declarationName}: a porta do banco '{database.Id}' vai de 1 a 65535.";
            }
            else
            {
                if (database.Port is not null) return $"{declarationName}: o SQLite do banco '{database.Id}' não usa 'port'.";
                if (database.Ssl) return $"{declarationName}: o SQLite do banco '{database.Id}' não usa 'ssl'.";
                if (SqlitePathProblem(database.Path) is { } problem) return $"{declarationName}: {problem} (banco '{database.Id}').";
            }

            if (database.MaxRows is { } rows && rows is < 1 or > MaxRowsCeiling)
                return $"{declarationName}: maxRows do banco '{database.Id}' vai de 1 a {MaxRowsCeiling}.";
        }
        return null;
    }

    private static string? Forbidden(DatabaseDeclaration database) => new (string Name, string? Value)[]
    {
        ("host", database.Host), ("database", database.Database), ("user", database.User), ("username", database.Username),
        ("password", database.Password), ("connectionString", database.ConnectionString), ("url", database.Url), ("dsn", database.Dsn)
    }.FirstOrDefault(field => field.Value is not null).Name;

    // Relativo, dentro do projeto e com cara de arquivo de SQLite: o banco de outro lugar é decisão que não vai para o Git.
    private static string? SqlitePathProblem(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "o SQLite precisa de 'path', o arquivo do banco dentro do projeto";
        if (path.Length > 200 || path.Contains('\\') || path.Contains(':') || path.StartsWith('/') || path.Split('/').Contains(".."))
            return "'path' precisa ser relativo à pasta do projeto, com '/' e sem '..'";
        if (!SqliteCharsPattern().IsMatch(path)) return "'path' só aceita letras, números, espaço e os caracteres . _ - /";
        return SqliteFilePattern().IsMatch(path) ? null : "'path' precisa terminar em .db, .sqlite ou .sqlite3";
    }
}
