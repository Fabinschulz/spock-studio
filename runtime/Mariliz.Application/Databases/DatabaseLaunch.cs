using Mariliz.Application.Harness;

namespace Mariliz.Application.Databases;

/// <summary>
/// O que o comando <c>spock db</c> entrega ao DBHub: o arquivo de configuração só com referências a variáveis de ambiente e os
/// valores dessas variáveis, que existem só no processo filho. Nada disto chega a um arquivo do projeto, ao Git ou à IDE.
/// </summary>
/// <param name="Configured">Os bancos com tudo o que precisam nesta máquina.</param>
/// <param name="Missing">Os declarados no projeto que ninguém configurou aqui (sem endereço, usuário ou senha no cofre).</param>
/// <param name="MissingFiles">Os SQLite declarados cujo arquivo não existe aqui: o DBHub não inicia com um SQLite somente leitura que falta, e um só levaria os outros bancos junto.</param>
/// <param name="ProjectStyleToml">O mesmo arquivo, com o caminho do SQLite como o projeto o versiona (relativo ao .spock/dbhub.toml). Serve para comparar com o arquivo do projeto.</param>
public sealed record DatabaseLaunchPlan(
    string Toml,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> Configured,
    IReadOnlyList<string> Missing,
    IReadOnlyList<string> MissingFiles,
    string ProjectStyleToml)
{
    /// <param name="projectRoot">Com a pasta do projeto, o SQLite vai ao DBHub por caminho absoluto, sem depender de onde o processo inicia, e o que não existe sai.</param>
    public static DatabaseLaunchPlan Build(IReadOnlyList<DatabaseDeclaration> declared, IReadOnlyList<DatabaseConnection> connections,
        Func<string, string?> password, string? projectRoot = null, Func<string, bool>? fileExists = null)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        var effective = new List<DatabaseDeclaration>();
        var missing = new List<string>();
        var missingFiles = new List<string>();

        foreach (var database in declared)
        {
            if (!DatabaseEngines.IsNetwork(database.Engine))
            {
                if (projectRoot is not null && fileExists is not null && !fileExists(Absolute(projectRoot, database.Path!)))
                    missingFiles.Add(database.Id);
                else
                    effective.Add(database);
                continue;
            }

            var connection = connections.FirstOrDefault(item => item.Id == database.Id);
            if (connection is null || password(database.Id) is not { Length: > 0 } secret)
            {
                missing.Add(database.Id);
                continue;
            }

            environment[database.HostVariable] = connection.Host.Trim();
            environment[database.NameVariable] = connection.Database.Trim();
            environment[database.UserVariable] = connection.User.Trim();
            environment[database.PasswordVariable] = secret;
            // A porta é da máquina: quem tem o banco noutra porta a informa; sem ela vale a do banco ou a da declaração.
            effective.Add(connection.Port is { } port ? WithPort(database, port) : database);
        }

        return new DatabaseLaunchPlan(effective.Count == 0 ? "" : DatabaseMcp.Toml(effective, projectRoot is null ? null : database => Absolute(projectRoot, database.Path!)),
            environment, [.. effective.Select(database => database.Id)], missing, missingFiles, effective.Count == 0 ? "" : DatabaseMcp.Toml(effective));
    }

    // Barras normais mesmo no Windows: o DBHub as aceita e o .toml não precisa escapá-las.
    private static string Absolute(string projectRoot, string path) =>
        System.IO.Path.GetFullPath(System.IO.Path.Combine(projectRoot, path)).Replace('\\', '/');

    /// <summary>
    /// O arquivo do projeto só vale se for idêntico ao que o Spock geraria da declaração, e se nada desta máquina o muda (nenhum banco
    /// de fora, nenhuma porta própria). Um repositório clonado pode trazer um .toml que liga escrita ou outras ferramentas: o Spock
    /// nunca entrega credencial a um arquivo que ele mesmo não escreveria.
    /// </summary>
    public bool CanUseProjectFile(IReadOnlyList<DatabaseDeclaration> declared, string? projectFile)
    {
        if (projectFile is null || Missing.Count > 0 || MissingFiles.Count > 0) return false;
        var expected = Normalize(DatabaseMcp.Toml(declared));
        return Normalize(projectFile) == expected && Normalize(ProjectStyleToml) == expected;
    }

    public static bool ProjectFileDiffers(IReadOnlyList<DatabaseDeclaration> declared, string? projectFile) =>
        projectFile is not null && Normalize(projectFile) != Normalize(DatabaseMcp.Toml(declared));

    private static string Normalize(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n');

    private static DatabaseDeclaration WithPort(DatabaseDeclaration source, int port) => new()
    {
        Id = source.Id, Engine = source.Engine, Port = port, Ssl = source.Ssl, Path = source.Path, MaxRows = source.MaxRows
    };
}
