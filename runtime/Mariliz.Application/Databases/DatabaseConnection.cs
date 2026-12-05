using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Application.Harness;

namespace Mariliz.Application.Databases;

/// <summary>
/// O que a pessoa digitou para ligar um banco nesta máquina: o endereço, o nome do banco e o usuário. Fica só na pasta de dados do
/// Spock, fora do projeto e do Git. A senha não está aqui: vai para o cofre do sistema (<see cref="DatabaseSecrets"/>).
/// </summary>
/// <param name="Port">Só quando difere da porta padrão do banco.</param>
/// <param name="Engine">Engine, SSL, teto de linhas e caminho repetem o que vai para o spock.yaml: mostram o banco enquanto o plano que o declara não foi aplicado.</param>
/// <param name="Path">Só no SQLite: o arquivo, relativo à pasta do projeto. O SQLite não tem endereço, usuário nem senha.</param>
public sealed record DatabaseConnection(string Id, string Engine, string Host, int? Port, string Database, string User, bool Ssl, int? MaxRows, DateTimeOffset SavedAt,
    string? Path = null);

public interface IDatabaseConnectionStore
{
    /// <param name="projectKey">O id estável do projeto: vale para todas as cópias dele nesta máquina.</param>
    IReadOnlyList<DatabaseConnection> Read(string projectKey);

    void Save(string projectKey, DatabaseConnection connection);

    void Remove(string projectKey, string id);
}

public static class DatabaseSecrets
{
    /// <summary>
    /// A chave da senha no cofre do sistema. Os cofres (DPAPI, Keychain, Secret Service) só aceitam o formato dos identificadores do motor,
    /// <c>conn-</c> e doze hexadecimais, porque a chave vira nome de arquivo ou argumento de comando. Por isso a chave é derivada do
    /// projeto e do banco por hash: estável, sem caractere que o cofre recuse e sem expor o id do banco no nome do arquivo.
    /// </summary>
    public static string KeyOf(string projectKey, string databaseId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"db:{projectKey}:{databaseId}"));
        return "conn-" + Convert.ToHexStringLower(hash.AsSpan(0, 6));
    }
}

public static partial class DatabaseConnectionRules
{
    public const int MaxText = 200;
    public const int MaxPassword = 256;

    [GeneratedRegex(@"^(?:[A-Za-z0-9](?:[A-Za-z0-9._\-]{0,198}[A-Za-z0-9])?|\[[0-9A-Fa-f:.]{2,60}\])$")]
    private static partial Regex HostPattern();

    /// <summary>
    /// O arquivo do SQLite como o spock.yaml o declara: relativo à pasta do projeto, com "/". Um caminho absoluto só vale se estiver dentro do
    /// projeto (vira relativo): o spock.yaml vai para o Git e não leva caminho da máquina de ninguém.
    /// </summary>
    /// <returns>O caminho relativo, ou a falha dita para quem preenche o formulário.</returns>
    public static (string? Path, string? Problem) SqlitePath(string input, string projectRoot)
    {
        var typed = input.Trim();
        if (typed.Length == 0) return (null, "Informe o arquivo do SQLite, a partir da pasta do projeto. Exemplo: db/dev.sqlite.");
        if (!System.IO.Path.IsPathRooted(typed) && !(typed.Length > 1 && typed[1] == ':')) return (typed.Replace('\\', '/'), null);

        string relative;
        try
        {
            relative = System.IO.Path.GetRelativePath(System.IO.Path.GetFullPath(projectRoot), System.IO.Path.GetFullPath(typed)).Replace('\\', '/');
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return (null, "O caminho do arquivo não é válido neste sistema. Informe o caminho a partir da pasta do projeto, como db/dev.sqlite.");
        }
        return relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) || System.IO.Path.IsPathRooted(relative) || relative.Contains(':')
            ? (null, "O arquivo está fora da pasta do projeto. O spock.yaml vai para o Git e só aceita um caminho dentro do projeto: coloque o arquivo numa pasta do projeto e informe o caminho a partir dela.")
            : (relative, null);
    }

    /// <summary>O SQLite é um arquivo: endereço, porta, banco, usuário e senha não existem, e um valor aí seria descartado em silêncio.</summary>
    public static string? ValidateSqlite(DatabaseInput input) =>
        input.Port is not null || input.Host.Length > 0 || input.Database.Length > 0 || input.User.Length > 0 || input.Password.Length > 0
            ? "O SQLite é um arquivo: não tem endereço, porta, banco, usuário nem senha. Informe só o caminho do arquivo."
            : null;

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
