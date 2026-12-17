using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.TaskEnvironments;

public static class HarnessVersioningStates
{
    /// <summary>A pasta do projeto não tem o Harness do Spock aplicado (não há <c>spock.lock</c>): não há o que versionar.</summary>
    public const string NotApplied = "not_applied";
    /// <summary>Todos os arquivos do Harness que estão na pasta do projeto também estão no commit da base.</summary>
    public const string Versioned = "versioned";
    /// <summary>Há arquivos do Harness na pasta do projeto que o commit da base não tem: a worktree da tarefa nasce sem eles.</summary>
    public const string Missing = "missing";
    /// <summary>Não deu para comparar (a base não existe, o git não respondeu).</summary>
    public const string Unknown = "unknown";
}

/// <summary>O Harness que o "Configurar" aplicou está no commit de onde a tarefa parte?</summary>
/// <param name="MissingFiles">Só em <c>missing</c>: os caminhos que estão na pasta do projeto e não estão na base.</param>
public sealed record HarnessVersioning(string State, IReadOnlyList<string> MissingFiles, string Message)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsMissing => State == HarnessVersioningStates.Missing;

    public static HarnessVersioning Undetermined { get; } =
        new(HarnessVersioningStates.Unknown, [], "Não deu para conferir se o Harness do Spock está na base da tarefa.");
}

/// <summary>
/// Compara o que o <c>spock.lock</c> da pasta do projeto registra (mais a declaração e o próprio lock) com o commit da base. A worktree
/// da tarefa é um checkout desse commit: o que o Configurar gravou e ninguém commitou (<c>spock.yaml</c>, <c>.mcp.json</c>, hooks)
/// não existe nela, e o MCP e os hooks do agente não funcionam. Só leitura: o arquivo é lido da pasta, a base pelo <c>git ls-tree</c>;
/// nada é copiado, commitado nem escrito, nem no projeto nem no <c>.git</c> dele.
/// </summary>
public sealed class HarnessVersioningChecker(GitExecutor git, IProjectFilesFactory files)
{
    private const int NamesShown = 6;
    // O git recebe os caminhos na linha de comando: em lotes, para não passar do limite do Windows.
    private const int BatchSize = 80;

    public static readonly HarnessVersioning NotApplied =
        new(HarnessVersioningStates.NotApplied, [], "A pasta do projeto não tem o Harness do Spock aplicado.");

    /// <summary>Há Harness aplicado na pasta do projeto (existe o <c>spock.lock</c>)? Sem ele, não há o que conferir e o git nem é chamado.</summary>
    public bool IsApplied(string root)
    {
        var project = files.Open(root);
        return project.FileExists(project.Naming().Lock);
    }

    /// <param name="root">A pasta do projeto, onde o Harness foi aplicado.</param>
    /// <param name="baseRef">A referência de onde a tarefa parte (<c>refs/heads/develop</c>, <c>refs/remotes/origin/develop</c>, um commit).</param>
    /// <param name="baseLabel">Como a base se chama para a pessoa (<c>develop</c>).</param>
    public async Task<HarnessVersioning> CheckAsync(string root, string baseRef, string baseLabel, CancellationToken ct)
    {
        var project = files.Open(root);
        var naming = project.Naming();
        if (!project.FileExists(naming.Lock)) return NotApplied;
        if (!GitChangeReader.IsSafeRef(baseRef)) return HarnessVersioning.Undetermined;

        var wanted = new List<string> { naming.Declaration, naming.Lock };
        if (ManagedLockFile.Read(project) is { } lockFile) wanted.AddRange(lockFile.ManagedFiles.Select(entry => entry.Path));
        // O lock é um arquivo do projeto: só caminho relativo e sem '..' chega ao git, e só o que existe na pasta conta como "falta".
        var paths = wanted.Where(IsRelative).Distinct(StringComparer.Ordinal).Where(project.FileExists).Order(StringComparer.Ordinal).ToList();

        var inBase = new HashSet<string>(StringComparer.Ordinal);
        foreach (var batch in paths.Chunk(BatchSize))
        {
            var listed = await git.RunAsync(["ls-tree", "-r", "--name-only", baseRef, "--", .. batch], root, ct);
            if (listed.ExitCode != 0) return HarnessVersioning.Undetermined;
            foreach (var line in listed.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)) inBase.Add(line.Trim());
        }

        var missing = paths.Where(path => !inBase.Contains(path)).ToList();
        return missing.Count == 0
            ? new HarnessVersioning(HarnessVersioningStates.Versioned, [], $"O Harness do Spock está versionado em {baseLabel}.")
            : new HarnessVersioning(HarnessVersioningStates.Missing, missing, MissingMessage(missing, baseLabel));
    }

    private static string MissingMessage(IReadOnlyList<string> missing, string baseLabel)
    {
        var shown = string.Join(", ", missing.Take(NamesShown)) + (missing.Count > NamesShown ? $" e mais {missing.Count - NamesShown}" : "");
        return $"O Harness do Spock ainda não está versionado em {baseLabel}: {shown}. A tarefa parte de {baseLabel}, então o ambiente nasce sem " +
               "esses arquivos, e o servidor MCP e os hooks do agente não funcionam nele. Commite o Harness em " + baseLabel + " antes de preparar o ambiente; " +
               "se o ambiente já foi criado, descarte-o e prepare de novo depois do commit. Sem o commit na base, o Spock só os leva para a branch da tarefa quando a persistência da inteligência está ligada, e então num commit à parte.";
    }

    private static bool IsRelative(string path) =>
        path.Length > 0 && !Path.IsPathRooted(path) && !path.Contains('\0') && !path.Contains('\n')
        && !path.Replace('\\', '/').Split('/').Contains("..");
}
