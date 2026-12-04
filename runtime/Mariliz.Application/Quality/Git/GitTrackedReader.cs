using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Git;

/// <param name="Head">O commit do HEAD.</param>
/// <param name="Tracked">Arquivos pelos quais o git responde, relativos à pasta lida.</param>
/// <param name="Dirty">Rastreados cujo conteúdo difere do HEAD, na pasta de trabalho ou na área de preparação.</param>
public sealed record GitTrackedState(string Head, IReadOnlySet<string> Tracked, IReadOnlySet<string> Dirty);

/// <summary>
/// O que o git garante sobre o conteúdo dos arquivos de uma pasta, para quem quer saber o que mudou sem reler tudo: um arquivo
/// rastreado, limpo agora e limpo antes, só muda de conteúdo se um commit entre os dois HEADs tocou nele. Só comandos de leitura, com
/// o mesmo cuidado do <see cref="GitChangeReader"/> (sem shell, sem monitor de arquivos, sem travar o índice). Qualquer dúvida (git
/// ausente, pasta fora de repositório, repositório sem commit, saída incompleta) volta nulo, e quem chamou lê os arquivos.
/// </summary>
public sealed class GitTrackedReader(IProcessRunner runner)
{
    // Isto é um atalho: se o git demora, ler os arquivos resolve.
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    public async Task<GitTrackedState?> ReadAsync(string root, CancellationToken ct)
    {
        // Os três juntos: iniciar um processo custa mais do que o comando. Se um commit cair entre eles, o arquivo dele aparece como
        // alterado aqui ou como diferença entre commits na próxima leitura; nos dois casos é relido.
        var outputs = await Task.WhenAll(
            RunAsync(root, ["rev-parse", "--show-prefix", "HEAD"], ct),
            // -v marca quem o git não confere mais: minúscula para "assume-unchanged", S para "skip-worktree". Só o H comum vale aqui.
            RunAsync(root, ["ls-files", "-v", "-z", "--", "."], ct),
            RunAsync(root, ["status", "--porcelain=v2", "-z", "--untracked-files=no", "--ignore-submodules=dirty", "--", "."], ct));
        // Uma linha com o caminho da pasta dentro do repositório (vazia na raiz dele) e outra com o commit.
        if (outputs[0]?.Split('\n') is not { Length: >= 2 } lines || !IsCommit(lines[1])) return null;
        var (prefix, head) = (lines[0], lines[1]);
        if (Entries(outputs[1]) is not { } listed || Entries(outputs[2]) is not { } changes) return null;

        var tracked = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in listed)
            if (entry.StartsWith("H ", StringComparison.Ordinal)) tracked.Add(entry[2..]);
        return new GitTrackedState(head, tracked, Dirty(changes, prefix));
    }

    /// <summary>Os caminhos (relativos à pasta lida) que diferem entre dois commits. Nulo quando o git não sabe comparar.</summary>
    public async Task<IReadOnlySet<string>?> ChangedBetweenAsync(string root, string from, string to, CancellationToken ct)
    {
        // Os dois vêm de um arquivo no disco: sem a conferência, um valor adulterado entraria como opção do git.
        if (!IsCommit(from) || !IsCommit(to)) return null;
        if (from == to) return new HashSet<string>(StringComparer.Ordinal);
        var output = await RunAsync(root, ["diff", "--name-only", "-z", "--no-renames", "--no-ext-diff", "--no-textconv", "--relative", from, to, "--"], ct);
        return Entries(output) is { } paths ? paths.ToHashSet(StringComparer.Ordinal) : null;
    }

    // Formato v2 com -z: "1 ..." (comum), "2 ..." (renomeada, com o caminho antigo no item seguinte) e "u ..." (conflito). Os
    // caminhos são da raiz do repositório; aqui voltam relativos à pasta lida.
    private static HashSet<string> Dirty(IReadOnlyList<string> entries, string prefix)
    {
        var dirty = new HashSet<string>(StringComparer.Ordinal);
        void Add(string path)
        {
            if (path.StartsWith(prefix, StringComparison.Ordinal)) dirty.Add(path[prefix.Length..]);
        }

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            switch (entry[0])
            {
                case '1' when entry.Split(' ', 9) is { Length: 9 } ordinary:
                    Add(ordinary[8]);
                    break;
                case '2' when entry.Split(' ', 10) is { Length: 10 } renamed:
                    Add(renamed[9]);
                    if (i + 1 < entries.Count) Add(entries[++i]);
                    break;
                case 'u' when entry.Split(' ', 11) is { Length: 11 } conflict:
                    Add(conflict[10]);
                    break;
            }
        }
        return dirty;
    }

    // Uma lista com -z termina em NUL. Sem ele, a saída veio cortada (o executor limita o tamanho) e não serve para decidir nada.
    private static IReadOnlyList<string>? Entries(string? output)
    {
        if (output is null) return null;
        if (output.Length == 0) return [];
        return output[^1] == '\0' ? output.Split('\0', StringSplitOptions.RemoveEmptyEntries) : null;
    }

    private static bool IsCommit(string text) => text.Length is 40 or 64 && text.All(char.IsAsciiHexDigit);

    // O executor devolve a saída em linhas com o fim de linha do sistema e acrescenta um no fim: aqui volta ao que o git escreveu.
    private async Task<string?> RunAsync(string root, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync(new ProcessSpec("git", [.. GitChangeReader.Prefix, .. arguments], root, Timeout, Environment: GitChangeReader.Env), ct);
        if (result.NotFound || result.TimedOut || result.ExitCode != 0) return null;
        var output = result.StandardOutput.Replace("\r\n", "\n");
        return output.EndsWith('\n') ? output[..^1] : output;
    }
}
