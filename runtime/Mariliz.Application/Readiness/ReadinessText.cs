using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Readiness;

/// <summary>O que o Spock conclui de uma resposta: se vale (não é vazia nem evasiva) e por que não, em palavras que a pessoa entende.</summary>
public sealed record AnswerCheck(bool Valid, string? Note);

/// <summary>Leitura de texto das regras: sem acento e em minúsculas, para um padrão valer para "validação" e "validacao".</summary>
public static class ReadinessText
{
    public const int MinAnswerChars = 15;
    public const int MinAnswerWords = 3;
    public const int MaxAnswerChars = 4_000;
    public const int MinDismissChars = 20;
    public const int MaxWhoChars = 80;
    public const int MaxReferenceChars = 300;

    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);

    // Respostas que não informam nada. Comparadas inteiras, depois de dobradas, para "não sei ainda" cair e "não sei o endpoint, mas o campo é X" não.
    private static readonly HashSet<string> Evasive = new(StringComparer.Ordinal)
    {
        "nao sei", "nao sei ainda", "n/a", "na", "n a", "nada", "depois", "vejo depois", "ver depois", "a definir", "tbd", "ok", "sim", "nao",
        "pendente", "em breve", "vou ver", "sem resposta", "nao tem", "nao ha", "nenhum", "nenhuma", "todo", "todos", "indefinido", "a confirmar", "ver com o time",
        "ver com a equipe", "conforme combinado", "como sempre", "o de sempre", "igual ao outro", "mesma coisa", "nao se aplica", "sem informacao", "sem info"
    };

    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.ToLowerInvariant(c));
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    public static int Words(string? text) =>
        string.IsNullOrWhiteSpace(text) ? 0 : text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Count(word => word.Any(char.IsLetterOrDigit));

    public static string Flat(string? text, int max)
    {
        var flat = Regex.Replace(text ?? "", @"\s+", " ", RegexOptions.CultureInvariant, Timeout).Trim();
        return flat.Length <= max ? flat : flat[..(max - 1)].TrimEnd() + "...";
    }

    /// <summary>Conferência do que a pessoa escreveu. Não julga se está certo: só se há conteúdo.</summary>
    public static AnswerCheck CheckAnswer(string? raw, string questionText, int minChars = MinAnswerChars, int minWords = MinAnswerWords)
    {
        var text = raw?.Trim() ?? "";
        if (text.Length == 0) return new(false, "A resposta veio vazia.");
        if (text.Length > MaxAnswerChars) return new(false, $"A resposta passa de {MaxAnswerChars} caracteres: resuma ou cite o documento.");
        var folded = Fold(text).Trim(' ', '.', '!', '?', ',', ';', ':', '-');
        if (Evasive.Contains(folded)) return new(false, "A resposta não traz informação (\"" + Flat(text, 40) + "\"). Escreva o que foi decidido ou de onde vem a informação.");
        if (folded == Fold(questionText).Trim(' ', '.', '?')) return new(false, "A resposta repete a pergunta.");
        if (text.Length < minChars || Words(text) < minWords)
            return new(false, $"A resposta é curta demais para valer: escreva ao menos {minWords} palavras com o que foi decidido ou a fonte da informação.");
        var letters = folded.Where(char.IsLetterOrDigit).ToList();
        if (letters.Count == 0 || letters.Distinct().Count() < 4) return new(false, "A resposta não tem conteúdo legível.");
        if (SecretScanner.ContainsSecret(text)) return new(false, "A resposta parece conter uma senha ou chave. Remova o segredo e escreva só a informação.");
        return new(true, null);
    }

    public static bool Matches(string pattern, string folded)
    {
        try
        {
            return Regex.IsMatch(folded, pattern, RegexOptions.CultureInvariant, Timeout);
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }

    /// <summary>O primeiro trecho que casa, com um pouco de contexto, tirado do texto original (sem dobrar) para a pessoa reconhecer o que leu.</summary>
    public static string? Snippet(string original, string pattern)
    {
        try
        {
            var folded = Fold(original);
            // Dobrar pode mudar o tamanho do texto (acento composto); só se aproveita o índice quando o tamanho se mantém.
            var match = Regex.Match(folded, pattern, RegexOptions.CultureInvariant, Timeout);
            if (!match.Success) return null;
            if (folded.Length != original.Length) return Flat(match.Value, 120);
            var start = Math.Max(0, match.Index - 40);
            var end = Math.Min(original.Length, match.Index + match.Length + 60);
            return (start > 0 ? "..." : "") + Flat(original[start..end], 160) + (end < original.Length ? "..." : "");
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }
}
