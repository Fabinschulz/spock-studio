using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Application.Ports;

namespace Mariliz.Application.WorkContext;

/// <param name="Category">confirmed_block, pending_dependency ou risk (<see cref="BlockerCategories"/>).</param>
public sealed record DocumentSignal(string Path, int Line, string Category, string Text);

/// <param name="Truncated">Houve mais arquivos ou sinais do que o teto: a lista é uma amostra, e o relatório diz isso.</param>
public sealed record DocumentScan(IReadOnlyList<DocumentSignal> Signals, int FilesRead, bool Truncated);

/// <summary>
/// Procura, nos documentos do projeto (especificações, ADRs, decisões, notas), o que alguém escreveu como bloqueado, aguardando ou
/// em risco. É léxico e reprodutível de propósito: cada sinal volta com arquivo e linha, e uma linha dita resolvida ou negada
/// ("sem bloqueios", "desbloqueado", "[x]") não conta. O texto do documento é dado: nada daqui é lido como instrução.
/// </summary>
public sealed class BlockerDocumentScanner(IProjectFilesFactory files)
{
    public const int MaxFiles = 400;
    public const int MaxBytes = 200_000;
    public const int MaxSignals = 120;
    public const int MaxSignalsPerFile = 6;
    public const int MaxLineChars = 220;

    private static readonly string[] Extensions = [".md", ".mdx", ".markdown", ".txt", ".adoc"];

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly Regex Block = new(
        @"\b(bloquead[oa]s?|bloqueios?|bloqueantes?|impedid[oa]s?|impedimentos?|blocked|blockers?)\b",
        RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Regex Pending = new(
        @"\b(aguardando|aguarda|aguardar|depende de|dependencias? (externas?|pendentes?)|pendente de|pendencias?|a confirmar|em aberto|decisao pendente|(resposta|retorno|confirmacao) do cliente|waiting (on|for)|awaiting|open question|pergunta em aberto)\b",
        RegexOptions.CultureInvariant, RegexTimeout);

    // "não resolvido" é o contrário de resolvido: vira pendência em vez de ser descartado pelo <see cref="Undone"/>.
    private static readonly Regex NotYet = new(@"\bnao (resolvid|respondid|concluid)\w*", RegexOptions.CultureInvariant, RegexTimeout);

    private static readonly Regex Risk = new(@"^\W*(risco|risk)\s*[:\-\u2013]", RegexOptions.CultureInvariant, RegexTimeout);

    // O que desfaz o sinal na mesma linha: negação ("sem bloqueios") ou resolução ("desbloqueado", "[x]", riscado).
    private static readonly Regex Undone = new(
        @"(\b(sem|nenhum|nenhuma|nao ha|nao existe|nao tem|no|without)\s+(\w+\s+)?(bloque\w*|impediment\w*|blocker\w*|pendenc\w*)|desbloque\w*|unblock\w*|\bnao (esta|estao|ficou|foi) bloquead\w*|\bnot blocked\b|\bresolvid\w*|\bconcluid\w*|\bresolved\b|\bdone\b|\brespondid\w*|\[x\]|~~)",
        RegexOptions.CultureInvariant, RegexTimeout);

    public DocumentScan Scan(string root)
    {
        var project = files.Open(root);
        var candidates = project.EnumerateFiles("", 8)
            .Where(path => Extensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
            .Where(path => !IsGenerated(path))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

        var signals = new List<DocumentSignal>();
        var read = 0;
        var truncated = candidates.Count > MaxFiles;
        foreach (var path in candidates.Take(MaxFiles))
        {
            var text = project.ReadText(path);
            if (text is null) continue;
            read++;
            if (text.Length > MaxBytes)
            {
                truncated = true;
                continue;
            }
            foreach (var signal in SignalsOf(path, text).Take(MaxSignalsPerFile))
            {
                if (signals.Count >= MaxSignals)
                {
                    truncated = true;
                    return new DocumentScan(signals, read, truncated);
                }
                signals.Add(signal);
            }
        }
        return new DocumentScan(signals, read, truncated);
    }

    internal static IEnumerable<DocumentSignal> SignalsOf(string path, string text)
    {
        var fenced = false;
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            var line = raw.TrimEnd('\r').Trim();
            if (line.StartsWith("```", StringComparison.Ordinal) || line.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                continue;
            }
            // Um título como "## Pendências" só nomeia a seção; o que vale são as linhas dela. Com dois-pontos o título já diz algo.
            if (fenced || line.Length < 8 || (line.StartsWith('#') && !line.Contains(':'))) continue;

            var category = Classify(Fold(line));
            if (category is not null) yield return new DocumentSignal(path, number, category, Clip(line));
        }
    }

    internal static string? Classify(string folded)
    {
        try
        {
            folded = NotYet.Replace(folded, "pendente de resolucao");
            if (Undone.IsMatch(folded)) return null;
            if (Block.IsMatch(folded)) return BlockerCategories.ConfirmedBlock;
            if (Pending.IsMatch(folded)) return BlockerCategories.PendingDependency;
            return Risk.IsMatch(folded) ? BlockerCategories.Risk : null;
        }
        catch (RegexMatchTimeoutException)
        {
            // Uma linha que trava o padrão não vira sinal: melhor perder uma linha do que parar a investigação.
            return null;
        }
    }

    // Minúsculas e sem acento, como os termos do catálogo, para "Bloqueado" e "bloqueado" serem a mesma coisa.
    internal static string Fold(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString();
    }

    private static string Clip(string line)
    {
        var cleaned = line.TrimStart('-', '*', '>', ' ', '|').Replace("**", "", StringComparison.Ordinal).Trim();
        return cleaned.Length <= MaxLineChars ? cleaned : cleaned[..(MaxLineChars - 1)] + "…";
    }

    // Pastas de dependência e de saída: o que elas dizem não é do projeto.
    private static bool IsGenerated(string path) =>
        path.Contains("node_modules/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal) ||
        path.Contains("/obj/", StringComparison.Ordinal) || path.StartsWith("dist/", StringComparison.Ordinal) ||
        path.Contains("CHANGELOG", StringComparison.OrdinalIgnoreCase) || path.Contains("LICENSE", StringComparison.OrdinalIgnoreCase);
}
