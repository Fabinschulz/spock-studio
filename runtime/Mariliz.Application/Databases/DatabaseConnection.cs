using System.Text.RegularExpressions;
using Mariliz.Application.Harness;

namespace Mariliz.Application.Databases;

/// <summary>
/// O que a pessoa digitou para ligar um banco nesta máquina: o endereço, o nome do banco e o usuário. Fica só na pasta de dados do
/// Spock, fora do projeto e do Git. A senha não está aqui: vai para o cofre do sistema (<see cref="DatabaseSecrets"/>).
/// </summary>
/// <param name="Port">Só quando difere da porta padrão do banco.</param>
/// <param name="Engine">Engine, SSL e teto de linhas repetem o que vai para o spock.yaml: mostram o banco enquanto o plano que o declara não foi aplicado.</param>
public sealed record DatabaseConnection(string Id, string Engine, string Host, int? Port, string Database, string User, bool Ssl, int? MaxRows, DateTimeOffset SavedAt);

public interface IDatabaseConnectionStore
{
    /// <param name="projectKey">O id estável do projeto: vale para todas as cópias dele nesta máquina.</param>
    IReadOnlyList<DatabaseConnection> Read(string projectKey);

    void Save(string projectKey, DatabaseConnection connection);

    void Remove(string projectKey, string id);
}

public static class DatabaseSecrets
{
    /// <summary>A chave da senha no cofre do sistema.</summary>
    public static string KeyOf(string projectKey, string databaseId) => $"db:{projectKey}:{databaseId}";
}

public static partial class DatabaseConnectionRules
{
    public const int MaxText = 200;
    public const int MaxPassword = 256;

    [GeneratedRegex(@"^(?:[A-Za-z0-9](?:[A-Za-z0-9._\-]{0,198}[A-Za-z0-9])?|\[[0-9A-Fa-f:.]{2,60}\])$")]
    private static partial Regex HostPattern();

    /// <returns>A primeira falha, dita para quem preenche o formulário, ou nulo.</returns>
    public static string? Validate(DatabaseDeclaration declaration, string host, int? port, string database, string user, string password)
    {
        if (!DatabaseEngines.IsNetwork(declaration.Engine)) return $"O banco '{declaration.Id}' é um arquivo SQLite: não tem endereço nem senha para informar.";
        if (!HostPattern().IsMatch(host.Trim())) return "O endereço do servidor precisa ser um nome ou um IP, sem espaços, barras nem porta (a porta tem campo próprio).";
        if (port is { } value && value is < 1 or > 65535) return "A porta vai de 1 a 65535.";
        if (Unsafe(database)) return "O nome do banco não pode ficar vazio, passar de 200 caracteres nem ter aspas ou quebra de linha.";
        if (Unsafe(user)) return "O usuário não pode ficar vazio, passar de 200 caracteres nem ter aspas ou quebra de linha.";
        if (password.Length is 0 or > MaxPassword || password.Any(char.IsControl)) return "Informe a senha (até 256 caracteres, sem quebra de linha).";
        return null;
    }

    // Esses valores viajam para o servidor do banco por variável de ambiente, nunca por arquivo; ainda assim, aspas e quebra de linha
    // não têm lugar num nome de banco ou de usuário.
    private static bool Unsafe(string text) =>
        text.Trim().Length is 0 or > MaxText || text.Any(c => char.IsControl(c) || c is '"' or '\'' or '`');
}
