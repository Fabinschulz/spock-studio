using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Context;

/// <summary>
/// O tipo da pergunta, lido das palavras dela (sem modelo, no mesmo espírito de <see cref="PromptSignalRules"/>): decide o que entra primeiro no
/// pacote e o que é cortado primeiro quando o orçamento aperta. A pergunta não vai para o registro nem para a versão; só o tipo.
/// </summary>
public static class QuestionKinds
{
    public const string General = "general";
    public const string Identifier = "identifier";
    public const string Where = "where";
    public const string Why = "why";
    public const string Impact = "impact";
    public const string Rule = "rule";
    public const string Progress = "progress";

    public static readonly IReadOnlyList<string> All = [General, Identifier, Where, Why, Impact, Rule, Progress];

    /// <summary>O superado e o invalidado só respondem quando a pergunta é sobre o que mudou ou valia antes.</summary>
    public static bool IsHistory(string kind) => kind == Why;
}

public static partial class ContextQuestions
{
    public const int MaxLength = 300;

    // A ordem importa: "por que o OrderService falha" é uma pergunta de histórico, e não de identificador.
    private static readonly (string Kind, string[] Phrases, string[] Words)[] Rules =
    [
        (QuestionKinds.Why,
            ["por que", "quando mudou", "quando foi", "quando passou", "deixou de", "used to"],
            ["porque", "historico", "historia", "history", "why", "anterior", "antes", "antigo", "antiga", "superado", "superada", "invalidado",
             "invalidada", "substituido", "substituida", "mudou", "changed", "previous"]),
        (QuestionKinds.Impact,
            ["o que quebra", "quem usa", "quem chama", "quem depende", "o que depende", "what breaks", "who uses", "who calls"],
            ["impacto", "afeta", "afetados", "dependentes", "dependem", "quebra", "quebrar", "callers", "usages", "impact", "breaks"]),
        (QuestionKinds.Rule,
            ["boa pratica", "best practice"],
            ["regra", "regras", "padrao", "padroes", "convencao", "convencoes", "politica", "permitido", "proibido", "rule", "rules", "pattern",
             "convention", "standard", "guideline", "guidelines"]),
        (QuestionKinds.Progress,
            [],
            ["prazo", "prazos", "risco", "riscos", "sprint", "sprints", "backlog", "milestone", "marco", "marcos", "andamento", "atrasado", "atraso",
             "entrega", "entregas", "roadmap", "deadline", "progress"])
    ];

    private static readonly string[] WherePhrases = ["onde fica", "como funciona", "onde esta", "how does", "where is", "como e feito"];
    private static readonly string[] WhereWords = ["onde", "where", "localizar", "encontrar"];

    /// <summary>Texto da pergunta já conferido: uma linha, até <see cref="MaxLength"/> caracteres. Nulo quando não há pergunta.</summary>
    public static string? Normalize(string? question)
    {
        if (question is null) return null;
        var value = question.Trim();
        if (value.Length == 0) return null;
        if (value.Length > MaxLength) throw Invalid($"a pergunta passa de {MaxLength} caracteres.");
        if (value.Any(char.IsControl)) throw Invalid("a pergunta tem caracteres de controle.");
        return value;
    }

    public static string Classify(string? question)
    {
        if (string.IsNullOrWhiteSpace(question)) return QuestionKinds.General;
        var plain = Plain(question);
        var words = plain.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        foreach (var (kind, phrases, keywords) in Rules)
            if (phrases.Any(phrase => plain.Contains(phrase, StringComparison.Ordinal)) || keywords.Any(words.Contains)) return kind;
        if (LooksLikeIdentifier().IsMatch(question)) return QuestionKinds.Identifier;
        if (WherePhrases.Any(phrase => plain.Contains(phrase, StringComparison.Ordinal)) || WhereWords.Any(words.Contains)) return QuestionKinds.Where;
        return QuestionKinds.General;
    }

    // `Nome`, OrderService, order_service, Order.Create(): uma palavra que só um identificador de código escreve assim.
    [GeneratedRegex(@"`[^`]+`|\b[a-z]+[A-Z]\w*|\b[A-Z][a-z0-9]+[A-Z]\w*|\b\w+_\w+\b|\b\w+\.\w+\(")]
    private static partial Regex LooksLikeIdentifier();

    // Minúsculas, sem acento e só letras e dígitos: "Por quê?" e "por que" contam igual.
    private static string Plain(string text)
    {
        var builder = new StringBuilder();
        foreach (var c in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            builder.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static EngineException Invalid(string reason) => new("INVALID_ARGUMENT", $"'question' inválida: {reason}");
}

/// <summary>
/// O que cada tipo de pergunta puxa para a frente e o que empurra para trás. A identidade, as restrições de versão e o foco vêm sempre primeiro, e
/// os avisos por último; o resto do pacote segue a ordem de sempre. Só reordena: nenhum item muda de texto.
/// </summary>
internal static class ContextStrategy
{
    private static readonly string[] Head = ["identity", "versions", "focus"];

    // Por tipo: o que passa à frente (na ordem dita) e o que vai para o fim.
    private static readonly Dictionary<string, (string[] Promote, string[] Demote)> ByKind = new(StringComparer.Ordinal)
    {
        // Símbolo, depois lexical: o trecho que casa o nome vem antes do histórico e das decisões.
        [QuestionKinds.Identifier] = (["evidence", "relations"], []),
        // "Onde fica", "como funciona": lexical e vizinhos pelo mapa.
        [QuestionKinds.Where] = (["evidence", "relations", "knowledge", "shared"], []),
        // "Por que", "quando mudou": atividade e decisões; o que saiu de uso só entra aqui.
        [QuestionKinds.Why] = (["history", "decisions", "retired", "knowledge", "evidence"], []),
        // "O que quebra", "quem usa": o mapa.
        [QuestionKinds.Impact] = (["relations", "evidence"], []),
        // Regra ou padrão: regras do projeto, conhecimento aprovado e referências.
        [QuestionKinds.Rule] = (["knowledge", "decisions", "shared", "evidence"], []),
        // Andamento, prazo, risco: fatos calculados da gestão; nenhum trecho de código.
        [QuestionKinds.Progress] = (["sources", "flow", "risks", "items", "milestones"], ["evidence", "relations", "history"])
    };

    /// <summary>A ordem de prioridade dos candidatos para o tipo: estável, então o que não é citado fica na ordem em que a intenção o compôs.</summary>
    public static IReadOnlyList<ContextItem> Prioritize(IReadOnlyList<ContextItem> candidates, string kind)
    {
        if (!ByKind.TryGetValue(kind, out var rule)) return candidates;
        var order = new List<string>(Head);
        order.AddRange(rule.Promote.Where(section => !order.Contains(section)));
        int Rank(string section)
        {
            var at = order.IndexOf(section);
            if (at >= 0) return at;
            if (section == "warnings") return int.MaxValue;
            return rule.Demote.Contains(section) ? int.MaxValue - 1 : order.Count;
        }
        return [.. candidates.OrderBy(item => Rank(item.Section))];
    }
}
