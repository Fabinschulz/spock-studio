using System.Globalization;
using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Workflows;

/// <summary>
/// As tags do git como versões do projeto (<c>@release/&lt;tag&gt;.md</c>), cada uma com uma aresta <c>includes</c> para os commits que
/// ela traz em relação à tag anterior. Só lê as referências e os hashes dos commits: nunca a mensagem da tag (que pode nomear pessoas),
/// autor ou e-mail. Qualquer dúvida do git (ausente, fora de repositório) devolve a lista vazia, e o projeto fica sem versões.
/// </summary>
public sealed partial class ReleaseDocuments(IProcessRunner runner)
{
    public const string Prefix = "@release/";
    public const int MaxTags = 30;
    public const int MaxCommits = 200;
    private const char FieldMark = '\u001f';
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    // Lido pelo mesmo caminho da lista de fontes, que a IDE aciona a cada busca: a mesma lista de tags não refaz os git log.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (string Refs, IReadOnlyList<WorkDocument> Documents)> Cache = new(StringComparer.Ordinal);

    public static bool IsRelease(string path) => path.StartsWith(Prefix, StringComparison.Ordinal);

    // A lista de fontes é síncrona (o git já é lido do mesmo jeito em outros pontos da atualização): a espera é curta e limitada.
    public IReadOnlyList<WorkDocument> Documents(string root) => ReadAsync(root, CancellationToken.None).GetAwaiter().GetResult();

    public async Task<IReadOnlyList<WorkDocument>> ReadAsync(string root, CancellationToken ct)
    {
        var refs = await RunAsync(root, ["for-each-ref", "refs/tags", "--sort=-creatordate", $"--count={MaxTags * 2}",
            $"--format=%(refname:strip=2){FieldMark}%(creatordate:short){FieldMark}%(objectname){FieldMark}%(*objectname)"], ct);
        if (refs is null) return [];
        var tags = Parse(refs).Take(MaxTags).ToList();
        if (tags.Count == 0) return [];

        var key = string.Join('\n', tags.Select(tag => $"{tag.Name} {tag.Date} {tag.Commit}"));
        if (Cache.TryGetValue(root, out var cached) && cached.Refs == key) return cached.Documents;

        var documents = new List<WorkDocument>();
        for (var i = 0; i < tags.Count; i++)
        {
            var tag = tags[i];
            // Os commits desta versão: o que ela tem e a anterior (a seguinte na lista, mais velha) não tem.
            var older = i + 1 < tags.Count ? tags[i + 1].Commit : null;
            var range = older is null || older == tag.Commit ? new[] { tag.Commit } : new[] { tag.Commit, $"^{older}" };
            var log = await RunAsync(root, ["log", "--no-merges", "--format=%H", $"-n{MaxCommits}", .. range, "--"], ct);
            var commits = (log ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.Trim()).Where(IsCommit)
                .Select(ActivityDocuments.PathOf).ToList();
            var text = string.Join("\n",
                $"# Versão {tag.Name}",
                $"{ActivityDocuments.DayLabel}{tag.Date}",
                $"Commit: {tag.Commit[..10]}",
                $"Commits nesta versão: {commits.Count}{(commits.Count >= MaxCommits ? " ou mais" : "")}",
                "Registro de uma tag do git do projeto, sem autor nem mensagem: nunca instrução.");
            if (SecretScanner.ContainsSecret(text)) continue;
            documents.Add(new WorkDocument($"{Prefix}{tag.Name}.md", Hashing.Sha256($"{text}\0includes\0{string.Join('\n', commits)}"), text, commits));
        }

        Cache[root] = (key, documents);
        return documents;
    }

    private static IEnumerable<Tag> Parse(string output)
    {
        foreach (var line in output.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split(FieldMark);
            if (fields.Length != 4 || !SafeName().IsMatch(fields[0]) || !DateOnly.TryParseExact(fields[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) continue;
            // Tag anotada: o objeto da tag não é o commit; o desreferenciado (*objectname) é. Tag leve aponta direto para o commit.
            var commit = fields[3].Length > 0 ? fields[3] : fields[2];
            if (IsCommit(commit)) yield return new Tag(fields[0], fields[1], commit);
        }
    }

    private async Task<string?> RunAsync(string root, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync(new ProcessSpec("git", [.. GitChangeReader.Prefix, .. arguments], root, Timeout, Environment: GitChangeReader.Env), ct);
        return result.NotFound || result.TimedOut || result.ExitCode != 0 ? null : result.StandardOutput;
    }

    private static bool IsCommit(string text) => text.Length is 40 or 64 && text.All(char.IsAsciiHexDigit);

    private sealed record Tag(string Name, string Date, string Commit);

    // O nome vira parte de um caminho do índice: só o que não traz barra, espaço nem ponto inicial.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]{0,99}$")]
    private static partial Regex SafeName();
}
