using System.Globalization;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.Quality.Git;

/// <summary>Um commit sem autor: o git nunca é perguntado por nome nem e-mail.</summary>
/// <param name="Sha">O commit inteiro (40 ou 64 hexadecimais).</param>
/// <param name="Date">Quando o commit foi feito, em UTC (aaaa-mm-ddThh:mm:ssZ): ordena os commits do mesmo dia.</param>
/// <param name="Files">Os primeiros arquivos tocados, relativos à pasta lida; o total verdadeiro está em <paramref name="FilesTotal"/>.</param>
public sealed record GitCommit(string Sha, string Date, string Subject, string Body, IReadOnlyList<string> Files, int FilesTotal);

/// <param name="Commits">Do mais recente para o mais antigo.</param>
/// <param name="Complete">Falso quando a saída do git passou do limite do executor e os commits mais antigos ficaram de fora.</param>
public sealed record GitHistory(IReadOnlyList<GitCommit> Commits, bool Complete);

/// <summary>
/// O histórico de commits de uma pasta, para o índice de conhecimento. Só comandos de leitura, com o mesmo cuidado do
/// <see cref="GitTrackedReader"/>. Não lê o conteúdo de arquivo nem o diff, e nunca pede autor ou committer. Qualquer dúvida (git ausente,
/// fora de repositório, commit desconhecido) volta nulo, e quem chamou fica sem o histórico.
/// </summary>
public sealed class GitHistoryReader(IProcessRunner runner)
{
    public const int MaxCommits = 1_000;
    public const int MaxFiles = 300;
    private const int PageSize = 50;
    // O executor corta a saída em 1.000.000 de caracteres; perto disso a página pode estar incompleta e é descartada.
    private const int OutputLimitChars = 990_000;
    private const char RecordMark = '\u001e';
    private const char FieldMark = '\u001f';
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly GitExecutor _git = GitExecutor.ForReading(runner);

    /// <summary>Verdadeiro quando <paramref name="ancestor"/> está no histórico de <paramref name="head"/>. Nulo quando o git não sabe responder.</summary>
    public async Task<bool?> IsAncestorAsync(string root, string ancestor, string head, CancellationToken ct)
    {
        if (!IsCommit(ancestor) || !IsCommit(head)) return null;
        var result = await RunAsync(root, ["merge-base", "--is-ancestor", ancestor, head], ct);
        if (result is null) return null;
        // 0: é ancestral; 1: não é; outro valor: commit desconhecido ou erro.
        return result.ExitCode switch { 0 => true, 1 => false, _ => null };
    }

    /// <summary>
    /// Os commits de <paramref name="head"/> que <paramref name="after"/> ainda não tem (todos, até <see cref="MaxCommits"/>, quando
    /// <paramref name="after"/> é nulo). Merges ficam de fora: não têm arquivos próprios. Renomear conta como apagar e criar.
    /// </summary>
    public async Task<GitHistory?> ReadAsync(string root, string head, string? after, CancellationToken ct)
    {
        if (!IsCommit(head) || (after is not null && !IsCommit(after))) return null;
        var range = after is null ? head : $"{after}..{head}";
        var commits = new List<GitCommit>();
        for (var skip = 0; commits.Count < MaxCommits; skip += PageSize)
        {
            var take = Math.Min(PageSize, MaxCommits - commits.Count);
            // %x1e abre cada registro; %x1f separa os campos. Nenhum campo de autor: %an, %ae, %cn e %ce ficam de fora de propósito.
            var result = await RunAsync(root,
            [
                "log", "--no-merges", "--no-renames", "--name-only", "--no-color", "--no-ext-diff",
                $"--format=%x1e%H%x1f%cI%x1f%s%x1f%b%x1f", $"-n{take}", $"--skip={skip}", range, "--"
            ], ct);
            if (result is null || result.ExitCode != 0) return null;
            var output = result.StandardOutput.Replace("\r\n", "\n");
            // Uma página no limite do executor veio cortada: o que ela traz não é confiável, e as mais antigas ficam de fora.
            if (output.Length >= OutputLimitChars) return new GitHistory(commits, Complete: false);
            var page = Parse(output);
            commits.AddRange(page);
            if (page.Count < take) break;
        }
        return new GitHistory(commits, Complete: true);
    }

    private static List<GitCommit> Parse(string output)
    {
        var commits = new List<GitCommit>();
        foreach (var record in output.Split(RecordMark, StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = record.Split(FieldMark, 5);
            if (fields.Length != 5 || !IsCommit(fields[0]) || !DateTimeOffset.TryParse(fields[1], CultureInfo.InvariantCulture, DateTimeStyles.None, out var when)) continue;
            var files = new List<string>();
            var total = 0;
            foreach (var line in fields[4].Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                // O git entre aspas o que tem caractere de controle; esses nomes não servem de aresta.
                if (line[0] == '"') continue;
                total++;
                if (files.Count < MaxFiles) files.Add(line);
            }
            commits.Add(new GitCommit(fields[0], when.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), fields[2], fields[3], files, total));
        }
        return commits;
    }

    private static bool IsCommit(string text) => text.Length is 40 or 64 && text.All(char.IsAsciiHexDigit);

    private async Task<ProcessResult?> RunAsync(string root, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await _git.RunAsync(arguments, root, ct, Timeout);
        return result.NotFound || result.TimedOut ? null : result;
    }
}
