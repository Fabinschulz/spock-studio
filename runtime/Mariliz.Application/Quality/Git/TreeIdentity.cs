using System.Security.Cryptography;
using System.Text;

namespace Mariliz.Application.Quality.Git;

/// <summary>
/// A identidade da árvore que uma revisão da pasta de trabalho viu: o commit de partida mais o caminho, o estado e as linhas de cada
/// arquivo alterado. Só o hash vai para o registro (nunca o texto), e a mesma função serve a quem grava e a quem confere depois,
/// então "mudou" quer dizer que a pasta de trabalho de agora não é a que a revisão leu.
/// </summary>
public static class TreeIdentity
{
    public const string Prefix = "tree-";

    public static string Of(ChangeSet changes)
    {
        using var sha = SHA256.Create();
        var text = new StringBuilder();
        text.Append("head=").Append(changes.HeadCommit ?? "none").Append('\n');
        foreach (var file in changes.Files.OrderBy(file => file.Path, StringComparer.Ordinal))
        {
            text.Append("file=").Append(file.Path).Append('|').Append(file.OldPath).Append('|').Append(file.Status).Append('|')
                .Append(file.Added).Append('|').Append(file.Removed).Append('|').Append(file.SkippedReason).Append('\n');
            foreach (var hunk in file.Hunks)
                foreach (var line in hunk.Lines.Where(line => line.Kind != ' '))
                    text.Append(line.Kind).Append(line.Text).Append('\n');
        }
        foreach (var conflict in changes.Conflicts.OrderBy(path => path, StringComparer.Ordinal))
            text.Append("conflict=").Append(conflict).Append('\n');
        return Prefix + Convert.ToHexString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString())))[..16].ToLowerInvariant();
    }
}
