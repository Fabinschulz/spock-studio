using System.Text.RegularExpressions;

namespace Mariliz.Application.Integrations;

/// <summary>O nome dono/repositório do GitHub: o formato que o conector, as operações de pull request e o atalho de clone aceitam.</summary>
public static partial class GitHubRepositoryName
{
    /// <summary>O formato, sem as exceções de caminho: o atalho de clone confere o resto depois.</summary>
    public static bool HasShape(string value) => Shape().IsMatch(value);

    /// <summary>O formato e nenhum segmento «.» ou «..», que o GitHub não tem e que subiria um nível na URL da API.</summary>
    public static bool IsValid(string value) =>
        HasShape(value) && !value.EndsWith("/.", StringComparison.Ordinal) && !value.EndsWith("/..", StringComparison.Ordinal);

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex Shape();
}
