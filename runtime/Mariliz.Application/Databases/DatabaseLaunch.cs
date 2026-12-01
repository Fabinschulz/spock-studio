using Mariliz.Application.Harness;

namespace Mariliz.Application.Databases;

/// <summary>
/// O que o comando <c>spock db</c> entrega ao DBHub: o arquivo de configuração só com referências a variáveis de ambiente e os
/// valores dessas variáveis, que existem só no processo filho. Nada disto chega a um arquivo do projeto, ao Git ou à IDE.
/// </summary>
/// <param name="Configured">Os bancos com tudo o que precisam nesta máquina.</param>
/// <param name="Missing">Os declarados no projeto que ninguém configurou aqui (sem endereço, usuário ou senha no cofre).</param>
public sealed record DatabaseLaunchPlan(
    string Toml,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> Configured,
    IReadOnlyList<string> Missing)
{
    public static DatabaseLaunchPlan Build(IReadOnlyList<DatabaseDeclaration> declared, IReadOnlyList<DatabaseConnection> connections,
        Func<string, string?> password)
    {
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        var effective = new List<DatabaseDeclaration>();
        var missing = new List<string>();

        foreach (var database in declared)
        {
            if (!DatabaseEngines.IsNetwork(database.Engine))
            {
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

        return new DatabaseLaunchPlan(effective.Count == 0 ? "" : DatabaseMcp.Toml(effective), environment,
            [.. effective.Select(database => database.Id)], missing);
    }

    /// <summary>
    /// O arquivo do projeto só vale se for idêntico ao que o Spock geraria da declaração, e se nada desta máquina o muda (nenhum banco
    /// de fora, nenhuma porta própria). Um repositório clonado pode trazer um .toml que liga escrita ou outras ferramentas: o Spock
    /// nunca entrega credencial a um arquivo que ele mesmo não escreveria.
    /// </summary>
    public bool CanUseProjectFile(IReadOnlyList<DatabaseDeclaration> declared, string? projectFile)
    {
        if (projectFile is null || Missing.Count > 0) return false;
        var expected = Normalize(DatabaseMcp.Toml(declared));
        return Normalize(projectFile) == expected && Normalize(Toml) == expected;
    }

    private static string Normalize(string text) => text.ReplaceLineEndings("\n").TrimEnd('\n');

    private static DatabaseDeclaration WithPort(DatabaseDeclaration source, int port) => new()
    {
        Id = source.Id, Engine = source.Engine, Port = port, Ssl = source.Ssl, Path = source.Path, MaxRows = source.MaxRows
    };
}
