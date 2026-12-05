using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Databases;

public static partial class DatabaseSqlGuard
{
    public static string RequireReadOnly(string sql)
    {
        var trimmed = sql.Trim();
        if (trimmed.Length == 0) throw DatabaseErrors.Invalid("Escreva uma consulta SELECT ou WITH.");
        if (!StartsWithSelect().IsMatch(trimmed)) throw DatabaseErrors.Invalid("Só consultas de leitura (SELECT ou WITH) são permitidas nesta tela.");
        if (ForbiddenKeyword().IsMatch(trimmed)) throw DatabaseErrors.Invalid("A consulta contém um comando que não é de leitura.");
        var semi = trimmed.IndexOf(';', StringComparison.Ordinal);
        if (semi >= 0 && trimmed[(semi + 1)..].Trim().Length > 0)
            throw DatabaseErrors.Invalid("Envie uma consulta por vez: tire o que vem depois do ponto e vírgula.");
        return trimmed;
    }

    [GeneratedRegex(@"^\s*(with|select)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StartsWithSelect();

    [GeneratedRegex(@"\b(insert|update|delete|drop|alter|create|truncate|grant|revoke|exec|execute|call|merge|replace|attach|detach|pragma)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenKeyword();
}