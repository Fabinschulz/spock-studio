using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

/// <summary>
/// O que o Spock só baixa quando a pessoa pede: os submódulos e os arquivos do Git LFS. Roda dentro da worktree da tarefa, depois de
/// ela existir, então o que chega vive e morre com ela. Nenhum dos dois faz a preparação falhar: o ambiente já está criado, e o que
/// não deu para baixar vira um passo com aviso dizendo o motivo e o que fazer à mão.
///
/// <para>Submódulos: cada um é código de outro repositório que ninguém revisou, então só entra o que for HTTPS em github.com (o
/// mesmo host que o Spock aceita no clone), com o endereço conferido <b>antes</b> de o git vê-lo. O endereço conferido é passado ao git
/// por <c>-c submodule.NOME.url</c>, então o que o git usa é o que o Spock validou. Nível por nível, no máximo 3 níveis e 30
/// submódulos: o <c>.gitmodules</c> de um submódulo só existe depois de ele ser baixado e passa pela mesma conferência. Hooks seguem
/// desligados (o <see cref="GitExecutor"/>), os protocolos <c>ext</c> e <c>file</c> recusados, e a credencial é a mesma do clone, só
/// para github.com e só se o servidor negar o acesso sem ela.</para>
///
/// <para>LFS: precisa do git-lfs no computador; o Spock soma o tamanho do que falta baixar e recusa se passar do limite, em vez de
/// encher o disco sem avisar.</para>
/// </summary>
public sealed partial class WorktreeExtras(GitExecutor git, GitHubGitAuth auth, IFileSystem fs, bool allowLocalSources = false)
{
    public const int MaxDepth = 3;
    public const int MaxSubmodules = 30;
    public const long MaxLfsBytes = 500L * 1024 * 1024;
    private static readonly TimeSpan SubmoduleTimeout = TimeSpan.FromMinutes(10);
    /// <summary>O tempo de todos os submódulos juntos: o prazo do método <c>repo.prepare</c> conta com ele.</summary>
    public static readonly TimeSpan SubmodulesBudget = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan LfsTimeout = TimeSpan.FromMinutes(20);

    [GeneratedRegex(@"^submodule\.(?<name>[A-Za-z0-9._/-]{1,200})\.(?<prop>path|url)=(?<value>.*)$")]
    private static partial Regex ConfigLine();

    [GeneratedRegex(@"^160000 [0-9a-f]{40,64} \d\t")]
    private static partial Regex GitLink();

    private sealed record Declared(string Name, string Path, string? Url);

    private sealed class Tally
    {
        public int Downloaded;
        public readonly List<string> Refused = [];
        public readonly List<string> Failed = [];
    }

    public async Task<PreparationStep> SubmodulesAsync(string worktree, CancellationToken ct)
    {
        if (!fs.FileExists(Path.Combine(worktree, ".gitmodules")))
            return new PreparationStep("submodules", "Baixar os submódulos", StepStatuses.Skipped, "O repositório não declara submódulos.");

        var tally = new Tally();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(SubmodulesBudget);
        try
        {
            await LevelAsync(worktree, 1, tally, budget.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            tally.Failed.Add($"o tempo total de {SubmodulesBudget.TotalMinutes:0} minutos acabou");
        }

        var parts = new List<string>();
        if (tally.Downloaded > 0) parts.Add($"{tally.Downloaded} submódulo(s) baixado(s) na pasta da tarefa");
        if (tally.Refused.Count > 0) parts.Add("não baixados por segurança: " + string.Join("; ", tally.Refused));
        if (tally.Failed.Count > 0) parts.Add("falharam: " + string.Join("; ", tally.Failed));
        var clean = tally.Refused.Count == 0 && tally.Failed.Count == 0;
        return new PreparationStep("submodules", "Baixar os submódulos", clean && tally.Downloaded > 0 ? StepStatuses.Done : StepStatuses.Warning,
            parts.Count == 0 ? "Nenhum submódulo foi baixado." : string.Join(". ", parts) + ".");
    }

    private async Task LevelAsync(string dir, int depth, Tally tally, CancellationToken ct)
    {
        var declared = await ReadDeclaredAsync(dir, ct);
        if (declared.Count == 0) return;
        var origin = await git.TextAsync(["config", "--get", "remote.origin.url"], dir, ct);

        foreach (var item in declared)
        {
            ct.ThrowIfCancellationRequested();
            if (tally.Downloaded + tally.Failed.Count >= MaxSubmodules)
            {
                tally.Refused.Add($"passou de {MaxSubmodules} submódulos");
                return;
            }

            var label = item.Path ?? item.Name;
            if (!SafeRelativePath(dir, item.Path))
            {
                tally.Refused.Add($"{label} (caminho fora da pasta)");
                continue;
            }
            // Só o que o repositório realmente fixa num commit (gitlink) é um submódulo; o resto do .gitmodules é ignorado.
            var staged = await git.TextAsync(["ls-files", "--stage", "--", item.Path!], dir, ct);
            if (staged is null || !GitLink().IsMatch(staged)) continue;

            var resolved = ResolveUrl(item.Url, origin);
            if (resolved is null)
            {
                tally.Refused.Add($"{label} (o endereço não é https://github.com)");
                continue;
            }

            if (!await UpdateAsync(dir, item.Name, item.Path!, resolved, ct))
            {
                tally.Failed.Add($"{label} (o git não conseguiu baixar; confira o acesso e a conexão)");
                continue;
            }

            tally.Downloaded++;
            if (depth < MaxDepth) await LevelAsync(Path.Combine(dir, item.Path!), depth + 1, tally, ct);
            else if (fs.FileExists(Path.Combine(dir, item.Path!, ".gitmodules"))) tally.Refused.Add($"os submódulos de {label} (passa de {MaxDepth} níveis)");
        }
    }

    private async Task<List<Declared>> ReadDeclaredAsync(string dir, CancellationToken ct)
    {
        var listed = await git.RunAsync(["config", "--file", ".gitmodules", "--list"], dir, ct);
        if (listed.ExitCode != 0) return [];
        var byName = new Dictionary<string, (string? Path, string? Url)>(StringComparer.Ordinal);
        foreach (var line in listed.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (ConfigLine().Match(line) is not { Success: true } match) continue;
            var name = match.Groups["name"].Value;
            byName.TryGetValue(name, out var current);
            byName[name] = match.Groups["prop"].Value == "path" ? (match.Groups["value"].Value, current.Url) : (current.Path, match.Groups["value"].Value);
        }

        return [.. byName.Where(pair => !pair.Key.Contains("..", StringComparison.Ordinal)).Select(pair => new Declared(pair.Key, pair.Value.Path ?? "", pair.Value.Url))];
    }

    private static bool SafeRelativePath(string dir, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.StartsWith('-') || path.Contains('\\') || path.Contains(':') || Path.IsPathRooted(path)) return false;
        if (path.Split('/').Any(segment => segment is "" or "." or ".." || segment.Equals(".git", StringComparison.OrdinalIgnoreCase))) return false;
        var full = Path.GetFullPath(Path.Combine(dir, path));
        return full.StartsWith(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// O endereço que o git vai usar, ou nulo se não for aceito. Só HTTPS explícito em github.com: o atalho <c>dono/repo</c> e o
    /// <c>git@github.com:...</c> são aceitos no clone, mas aqui o git os leria como caminho local ou como ssh (com as chaves da pessoa).
    /// Os relativos (<c>../outro.git</c>) saem do <c>origin</c> do repositório que os declara, como o git faz.
    /// </summary>
    internal static string? ResolveUrl(string? declared, string? origin)
    {
        var raw = declared?.Trim();
        if (string.IsNullOrEmpty(raw)) return null;
        // "./x" é ambíguo entre versões do git (anexa ao fim do endereço do repositório) e quase ninguém o usa: fica recusado.
        if (raw.StartsWith("./", StringComparison.Ordinal)) return null;
        if (raw.StartsWith("../", StringComparison.Ordinal))
        {
            if (origin is null || !origin.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
            var trimmed = origin.TrimEnd('/');
            var scheme = trimmed.IndexOf("://", StringComparison.Ordinal) + 3;
            var segments = trimmed[scheme..].Split('/').ToList();
            var rest = raw;
            while (true)
            {
                if (rest.StartsWith("../", StringComparison.Ordinal))
                {
                    if (segments.Count <= 1) return null; // não sobe acima do host
                    segments.RemoveAt(segments.Count - 1);
                    rest = rest[3..];
                }
                else break;
            }

            raw = trimmed[..scheme] + string.Join('/', segments) + "/" + rest;
        }

        if (!raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        return RepositoryRemoteParser.TryParse(raw, out var remote, out _) && remote!.Host == GitHubGitAuth.Host ? remote.CloneUrl : null;
    }

    private async Task<bool> UpdateAsync(string dir, string name, string path, string url, CancellationToken ct)
    {
        Task<ProcessResult> Run(IReadOnlyDictionary<string, string>? credentials) => git.RunAsync(
            [
                "-c", "protocol.ext.allow=never", "-c", $"protocol.file.allow={(allowLocalSources ? "always" : "never")}",
                "-c", $"submodule.{name}.url={url}", "submodule", "update", "--init", "--", path
            ],
            dir, ct, SubmoduleTimeout, Environment(credentials));

        var result = await Run(null);
        var credentialed = await auth.RetryDeniedAsync(GitHubGitAuth.Host, result, credentials => Run(credentials), ct);
        return credentialed.Result.ExitCode == 0;
    }

    // Os arquivos do LFS de um submódulo são o mesmo caso do LFS do repositório: sob pedido, e não aqui.
    private static IReadOnlyDictionary<string, string> Environment(IReadOnlyDictionary<string, string>? credentials)
    {
        var env = new Dictionary<string, string>(credentials ?? new Dictionary<string, string>()) { ["GIT_LFS_SKIP_SMUDGE"] = "1" };
        return env;
    }

    public async Task<PreparationStep> LfsAsync(string worktree, CancellationToken ct)
    {
        const string Id = "lfs";
        const string Label = "Baixar os arquivos grandes (LFS)";
        var attributes = Path.Combine(worktree, ".gitattributes");
        if (!fs.FileExists(attributes) || !fs.ReadLines(attributes).Any(line => line.Contains("filter=lfs", StringComparison.Ordinal)))
            return new PreparationStep(Id, Label, StepStatuses.Skipped, "O repositório não usa Git LFS.");

        var version = await git.RunAsync(["lfs", "version"], worktree, ct);
        if (version.ExitCode != 0)
            return new PreparationStep(Id, Label, StepStatuses.Warning,
                "O git-lfs não está instalado neste computador, então os arquivos grandes não foram baixados. Instale o git-lfs e rode git lfs pull na pasta da tarefa.");

        var listed = await git.RunAsync(["lfs", "ls-files", "--json"], worktree, ct);
        if (listed.ExitCode != 0 || !TryTotal(listed.StandardOutput, out var bytes, out var files))
            return new PreparationStep(Id, Label, StepStatuses.Warning,
                "Não consegui saber o tamanho dos arquivos grandes, e por isso o Spock não baixou nenhum. Se quiser, rode git lfs pull na pasta da tarefa.");
        if (files == 0)
            return new PreparationStep(Id, Label, StepStatuses.Done, "Todos os arquivos grandes já estavam aqui.");
        if (bytes > MaxLfsBytes)
            return new PreparationStep(Id, Label, StepStatuses.Warning,
                $"Os arquivos grandes somam {Megabytes(bytes)} e o limite do Spock é {Megabytes(MaxLfsBytes)}, então nenhum foi baixado. Se precisar deles, rode git lfs pull na pasta da tarefa.");

        // Sem GIT_LFS_SKIP_SMUDGE: aqui os arquivos são o que se quer.
        Task<ProcessResult> Run(IReadOnlyDictionary<string, string>? credentials) => git.RunAsync(
            ["-c", "protocol.ext.allow=never", "-c", $"protocol.file.allow={(allowLocalSources ? "always" : "never")}", "lfs", "pull"],
            worktree, ct, LfsTimeout, credentials);

        var first = await Run(null);
        var credentialed = await auth.RetryDeniedAsync(GitHubGitAuth.Host, first, credentials => Run(credentials), ct);
        var result = credentialed.Result;
        if (result.ExitCode == 0)
            return new PreparationStep(Id, Label, StepStatuses.Done, $"{files} arquivo(s) grande(s), {Megabytes(bytes)}, baixados na pasta da tarefa.");

        var reason = result.TimedOut ? "o download demorou demais e foi interrompido"
            : GitFailure.ToException(result.StandardError, RepositoryErrorCodes.GitFailed, "").Code switch
            {
                RepositoryErrorCodes.AccessDenied => "o servidor negou o acesso (conecte o GitHub em Serviços ou entre no gh)",
                RepositoryErrorCodes.Unreachable => "não consegui falar com o servidor",
                _ => "o git-lfs falhou"
            };
        return new PreparationStep(Id, Label, StepStatuses.Warning, $"Os arquivos grandes não foram baixados: {reason}. Rode git lfs pull na pasta da tarefa quando puder.");
    }

    private static bool TryTotal(string json, out long bytes, out int files)
    {
        bytes = 0;
        files = 0;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("files", out var list) || list.ValueKind != JsonValueKind.Array) return !json.Contains("\"files\"");
            foreach (var file in list.EnumerateArray())
            {
                if (file.TryGetProperty("downloaded", out var downloaded) && downloaded.ValueKind == JsonValueKind.True) continue;
                if (!file.TryGetProperty("size", out var size) || !size.TryGetInt64(out var length) || length < 0) return false;
                bytes += length;
                files++;
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Megabytes(long bytes) => $"{bytes / (1024.0 * 1024.0):0.#} MB";
}
