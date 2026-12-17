using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Repositories;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Intelligence;

public static class ExecutionChanges
{
    public const string Created = "created";
    public const string Modified = "modified";
    public const string Removed = "removed";
}

/// <summary>De quem é a mudança, pelo que o git prova: o Spock (o commit dele), o agente (a assinatura dele no commit, ou a pasta de trabalho ainda sem commit) ou a pessoa.</summary>
public static class IntelligenceOrigins
{
    public const string Spock = "spock";
    public const string Agent = "agent";
    public const string Person = "person";
}

/// <param name="Kind"><see cref="ExecutionKinds"/>.</param>
/// <param name="Change"><see cref="ExecutionChanges"/>, em relação à base da tarefa.</param>
/// <param name="Origin"><see cref="IntelligenceOrigins"/>.</param>
/// <param name="Committed">Já está num commit da branch; falso, o arquivo só existe na pasta da tarefa e ainda não vai no PR.</param>
/// <param name="Reason">Presente quando o conteúdo não pode ser versionado (segredo, caminho da máquina): o arquivo é citado, o conteúdo nunca.</param>
public sealed record ExecutedIntelligenceItem(string Path, string Category, string Kind, string Change, string Origin, bool Committed, string? Reason)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool NeedsAttention => Reason is not null;
}

public sealed record ExecutionCounts(int Created, int Modified, int Removed, int Attention, int InPullRequest, int Uncommitted);

/// <summary>
/// A inteligência que nasceu durante a tarefa: arquivos de conhecimento, decisões, arquitetura, skills, regras e agentes que a branch tem a
/// mais (ou a menos) que a base e que o <c>spock.lock</c> não lista. Só informação para a tela e para o PR; o Spock não commita nada por causa dela.
/// </summary>
public sealed record ExecutionIntelligence(IReadOnlyList<ExecutedIntelligenceItem> Items, ExecutionCounts Counts, bool Truncated)
{
    public static ExecutionIntelligence Empty { get; } = new([], new ExecutionCounts(0, 0, 0, 0, 0, 0), false);
    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasContent => Items.Count > 0;
}

/// <summary>
/// Compara a pasta da tarefa com o commit-base da tarefa, só com comandos de leitura do git, e separa o que é inteligência (pela
/// <see cref="IntelligencePolicy"/>) do código do produto. O que o lock da tarefa já gerencia não entra: isso é o que o Spock levou. Nunca
/// lê o conteúdo para outra finalidade além de conferir segredo e caminho da máquina, e nunca devolve o conteúdo.
/// </summary>
public sealed partial class ExecutionIntelligenceDetector(GitExecutor git, IProjectFilesFactory files)
{
    private const int MaxItems = 200;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [GeneratedRegex(@"^\s*co-authored-by:.*\b(claude|anthropic|codex|openai|copilot|cursor|gemini)\b|generated with .*\b(claude|codex|cursor|copilot|gemini)\b", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex AgentSignature();

    public async Task<ExecutionIntelligence> DetectAsync(string worktree, string? baseRef, IntelligenceCarry? carry, CancellationToken ct)
    {
        if (!GitChangeReader.IsSafeRef(baseRef)) return ExecutionIntelligence.Empty;

        var changes = new Dictionary<string, string>(StringComparer.Ordinal);
        var diff = await git.RunAsync(["diff", "--name-status", "--no-renames", "-z", baseRef!, "--"], worktree, ct, Timeout);
        if (diff.ExitCode != 0) return ExecutionIntelligence.Empty;
        var tokens = diff.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i + 1 < tokens.Length; i += 2)
            changes[tokens[i + 1]] = tokens[i][0] switch { 'A' => ExecutionChanges.Created, 'D' => ExecutionChanges.Removed, _ => ExecutionChanges.Modified };

        var untracked = await git.RunAsync(["ls-files", "--others", "--exclude-standard", "-z"], worktree, ct, Timeout);
        if (untracked.ExitCode == 0)
            foreach (var path in untracked.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries)) changes[path] = ExecutionChanges.Created;

        var candidates = changes.Where(pair => IntelligencePolicy.ExecutionKind(pair.Key) is not null).OrderBy(pair => pair.Key, StringComparer.Ordinal).ToList();
        if (candidates.Count == 0) return ExecutionIntelligence.Empty;

        var project = files.Open(worktree);
        var managed = ManagedPaths(project);
        var pending = await PendingPathsAsync(worktree, ct);

        var items = new List<ExecutedIntelligenceItem>();
        foreach (var (rawPath, change) in candidates)
        {
            if (!PathGuard.TryNormalize(rawPath, out var path, out _) || managed.Contains(path)) continue;
            var committed = !pending.Contains(path);
            var origin = committed ? await CommittedOriginAsync(worktree, baseRef!, path, carry, ct) : IntelligenceOrigins.Agent;
            var reason = change == ExecutionChanges.Removed ? null : IntelligencePolicy.UnsafeReason(project.ReadText(path) ?? "");
            items.Add(new ExecutedIntelligenceItem(path, IntelligencePolicy.Classify(path), IntelligencePolicy.ExecutionKind(path)!, change, origin, committed, reason));
        }

        var truncated = items.Count > MaxItems;
        if (truncated) items = items.Take(MaxItems).ToList();
        return new ExecutionIntelligence(items, CountsOf(items), truncated);
    }

    public static ExecutionCounts CountsOf(IReadOnlyList<ExecutedIntelligenceItem> items) => new(
        items.Count(item => item.Change == ExecutionChanges.Created),
        items.Count(item => item.Change == ExecutionChanges.Modified),
        items.Count(item => item.Change == ExecutionChanges.Removed),
        items.Count(item => item.NeedsAttention),
        items.Count(item => item.Committed && !item.NeedsAttention),
        items.Count(item => !item.Committed));

    // Tudo o que o lock da tarefa lista, em qualquer região: é o que o Spock gerencia, e o que ele levou já está contado à parte.
    private static HashSet<string> ManagedPaths(IProjectFiles project)
    {
        try
        {
            return ManagedLockFile.Read(project)?.ManagedFiles.Select(entry => entry.Path).ToHashSet(StringComparer.Ordinal) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return [];
        }
    }

    // O que o git ainda mostra como alterado na pasta (staged, modificado ou sem rastrear): não está num commit da branch.
    private async Task<HashSet<string>> PendingPathsAsync(string worktree, CancellationToken ct)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var status = await git.RunAsync(["status", "--porcelain=v1", "--no-renames", "-z", "--untracked-files=all"], worktree, ct, Timeout);
        if (status.ExitCode != 0) return result;
        foreach (var entry in status.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries))
            if (entry.Length > 3) result.Add(entry[3..]);
        return result;
    }

    // O último commit da branch que mexeu no arquivo decide: o do Spock (o commit da inteligência ou a identidade neutra dele), o assinado por
    // um agente (Co-Authored-By, "Generated with") ou, sem marca nenhuma, o de uma pessoa. O Spock não sabe quando um agente commita em nome da pessoa.
    private async Task<string> CommittedOriginAsync(string worktree, string baseRef, string path, IntelligenceCarry? carry, CancellationToken ct)
    {
        var log = await git.RunAsync(["log", "-1", "--format=%H%x1f%ae%x1f%B", $"{baseRef}..HEAD", "--", path], worktree, ct, Timeout);
        if (log.ExitCode != 0 || string.IsNullOrWhiteSpace(log.StandardOutput)) return IntelligenceOrigins.Person;

        var parts = log.StandardOutput.Split('\u001f', 3);
        if (parts.Length < 3) return IntelligenceOrigins.Person;
        var (sha, email, message) = (parts[0].Trim(), parts[1].Trim(), parts[2]);
        if (carry?.Commit is { Length: > 0 } carried && string.Equals(sha, carried, StringComparison.OrdinalIgnoreCase)) return IntelligenceOrigins.Spock;
        if (email == HarnessCarryService.FallbackEmail || message.StartsWith("chore(spock):", StringComparison.Ordinal)) return IntelligenceOrigins.Spock;
        return AgentSignature().IsMatch(message) ? IntelligenceOrigins.Agent : IntelligenceOrigins.Person;
    }
}
