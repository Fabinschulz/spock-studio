using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.Mcp;

/// <param name="Root">A pasta que as ferramentas de git, revisão e entrega leem: a do projeto autorizado, ou a worktree de um ambiente de tarefa dele.</param>
/// <param name="Notice">Quando a leitura foi desviada para a worktree, a frase que diz isso na resposta; nulo quando vale a pasta autorizada.</param>
/// <param name="OutsideNotice">Quando a pasta da IDE não é do projeto nem uma worktree dele e a leitura ficou na pasta autorizada, a frase que diz qual pasta foi lida.</param>
public sealed record WorkingCopy(string Root, string? Notice = null, string? OutsideNotice = null)
{
    public bool IsTaskWorktree => Notice is not null;

    /// <summary>O que a resposta precisa dizer sobre a pasta lida, quando ela não é a que a IDE tem aberta.</summary>
    public string? Disclosure => Notice ?? OutsideNotice;
}

/// <summary>
/// O ambiente de uma tarefa é uma worktree do repositório do projeto, criada pelo Spock fora da pasta autorizada, e o agente roda nela.
/// O id estável do spock.yaml escolhe o projeto (a pasta autorizada), mas o estado que a IDE quer ver é o da worktree: a branch da tarefa,
/// os commits e as alterações dela. Esta classe troca a raiz lida só quando o git prova o parentesco, do lado do projeto autorizado:
/// o <c>--git-common-dir</c> da pasta da IDE é o mesmo da pasta autorizada <b>e</b> a worktree consta em <c>git worktree list</c> dela.
/// Qualquer outra pasta (um clone, um repositório sem relação, um <c>.git</c> forjado) deixa a leitura na pasta autorizada, como antes.
/// Só comandos de leitura do git; nenhuma pasta passa a ser autorizada, e a lista de projetos da pessoa não muda.
/// </summary>
public sealed class WorkingCopyResolver(IProcessRunner runner)
{
    public const string TaskWorktreeNotice =
        "Lido o ambiente da tarefa (worktree do projeto), a pasta em que a IDE está, e não a pasta original do projeto no Spock.";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private readonly GitExecutor _git = GitExecutor.ForReading(runner);

    public async Task<WorkingCopy> ResolveAsync(string authorizedRoot, string workingDirectory, CancellationToken ct)
    {
        var original = new WorkingCopy(authorizedRoot);
        string folder;
        try
        {
            folder = Path.GetFullPath(workingDirectory);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return original;
        }
        if (!Directory.Exists(folder) || IsInside(authorizedRoot, folder)) return original;

        // A pasta da IDE não é do projeto. Se abaixo não se provar uma worktree dele, a leitura fica na pasta autorizada, e a resposta diz qual foi lida.
        original = original with { OutsideNotice = $"Lida a pasta do projeto no Spock ({authorizedRoot}); a pasta em que a IDE está ({folder}) não faz parte dela, e o que ela tem de diferente não aparece aqui." };
        var theirs = await LocateAsync(folder, ct);
        if (theirs is null) return original;
        var ours = await LocateAsync(authorizedRoot, ct);
        if (ours is null || !Same(theirs.CommonDir, ours.CommonDir) || Same(theirs.Toplevel, ours.Toplevel)) return original;
        if (!await IsRegisteredWorktreeAsync(authorizedRoot, theirs.Toplevel, ct)) return original;

        // O projeto pode ser uma subpasta do repositório: a cópia equivalente é a mesma subpasta dentro da worktree.
        var root = ours.Prefix.Length == 0 ? theirs.Toplevel : Path.GetFullPath(Path.Combine(theirs.Toplevel, ours.Prefix));
        return Directory.Exists(root) && IsInside(theirs.Toplevel, root) ? new WorkingCopy(root, TaskWorktreeNotice) : original;
    }

    private sealed record Location(string Toplevel, string CommonDir, string Prefix);

    private async Task<Location?> LocateAsync(string folder, CancellationToken ct)
    {
        var result = await _git.RunAsync(["rev-parse", "--show-toplevel", "--git-common-dir", "--show-prefix"], folder, ct, Timeout);
        if (result.ExitCode != 0) return null;
        var lines = result.StandardOutput.Split('\n');
        if (lines.Length < 2 || lines[0].Trim().Length == 0 || lines[1].Trim().Length == 0) return null;
        var top = Normalize(lines[0].Trim());
        // O common dir sai relativo à pasta onde o git rodou (".git" no checkout principal, absoluto numa worktree).
        var common = Normalize(Path.GetFullPath(lines[1].Trim(), folder));
        var prefix = (lines.Length > 2 ? lines[2].Trim() : "").Replace('/', Path.DirectorySeparatorChar).Trim(Path.DirectorySeparatorChar);
        return new Location(top, common, prefix);
    }

    private async Task<bool> IsRegisteredWorktreeAsync(string authorizedRoot, string toplevel, CancellationToken ct)
    {
        var listed = await _git.RunAsync(["worktree", "list", "--porcelain"], authorizedRoot, ct, Timeout);
        if (listed.ExitCode != 0) return false;
        foreach (var line in listed.StandardOutput.Split('\n'))
        {
            if (!line.StartsWith("worktree ", StringComparison.Ordinal)) continue;
            if (Same(Normalize(line["worktree ".Length..].Trim()), toplevel)) return true;
        }
        return false;
    }

    private static string Normalize(string path) =>
        Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    private static StringComparison Comparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool Same(string left, string right) => string.Equals(left, right, Comparison);

    private static bool IsInside(string root, string path)
    {
        var full = Normalize(path);
        var top = Normalize(root);
        return Same(full, top) || full.StartsWith(top + Path.DirectorySeparatorChar, Comparison);
    }
}
