using System.Text.RegularExpressions;
using Mariliz.Application.Discovery;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Registry;

/// <summary>A versão geral que a pessoa escreve: o que é, o problema que resolve, quando usar e quando evitar.</summary>
public sealed record SharedDraft(
    string Title, string WhatIs, string Problem, string WhenToUse, string WhenToAvoid, IReadOnlyList<string> Technologies);

/// <param name="Code"><c>empty</c>, <c>secret</c>, <c>project-name</c>, <c>item-key</c>, <c>anchor</c>, <c>code-block</c> ou <c>stack</c>.</param>
/// <param name="Field">O campo do rascunho: <c>title</c>, <c>whatIs</c>, <c>problem</c>, <c>whenToUse</c>, <c>whenToAvoid</c> ou <c>technologies</c>.</param>
/// <param name="Match">O trecho que a conferência achou, para a tela destacar. Nunca é um segredo: o texto do segredo não é repetido.</param>
public sealed record SharedFinding(string Code, string Field, string Message, string? Match);

/// <summary>
/// A conferência da promoção (plano do Project Brain, seção 4.9), sem modelo: nenhum segredo, nenhum nome próprio do projeto de origem,
/// nenhum caminho dos arquivos ancorados, nenhum bloco de código acima de um limite curto e a stack declarada. Devolve todos os achados de
/// uma vez para a pessoa corrigir de uma vez.
/// </summary>
public static partial class SharedKnowledgeCheck
{
    public const int MaxTitle = 120;
    public const int MaxField = 600;
    public const int MaxTechnologies = 8;

    // Um bloco maior que isto é cópia do projeto, não conhecimento geral.
    public const int MaxCodeLines = 5;
    public const int MaxCodeChars = 300;
    public const int MaxInlineCodeChars = 80;
    private const int MinPathName = 3;

    public static IReadOnlyList<SharedFinding> Run(
        SharedDraft draft, IReadOnlyList<KnowledgeAnchor> sourceAnchors, ProjectIdentity identity, IReadOnlyCollection<string> sourceStacks)
    {
        var findings = new List<SharedFinding>();
        var fields = new (string Field, string Text, int Max)[]
        {
            ("title", draft.Title, MaxTitle), ("whatIs", draft.WhatIs, MaxField), ("problem", draft.Problem, MaxField),
            ("whenToUse", draft.WhenToUse, MaxField), ("whenToAvoid", draft.WhenToAvoid, MaxField)
        };

        foreach (var (field, raw, max) in fields)
        {
            var text = raw.Trim();
            if (text.Length == 0)
            {
                findings.Add(new SharedFinding("empty", field, "Este campo não pode ficar em branco.", null));
                continue;
            }

            if (text.Length > max)
                findings.Add(new SharedFinding("empty", field, $"Este campo passa de {max} caracteres.", null));
            // Quem repetiria o segredo na resposta seria a própria conferência: o trecho fica de fora.
            if (SecretScanner.ContainsSecret(text))
                findings.Add(new SharedFinding("secret", field, "O texto parece conter um segredo. Retire-o.", null));
            foreach (var name in identity.Names.Where(name => Mentions(text, name)))
                findings.Add(new SharedFinding("project-name", field, "O texto cita um nome do projeto de origem. Troque por uma descrição geral.", name));
            foreach (var prefix in identity.ItemKeyPrefixes)
                foreach (Match key in Regex.Matches(text, $@"(?<![A-Za-z0-9]){Regex.Escape(prefix)}-\d+\b"))
                    findings.Add(new SharedFinding("item-key", field, "O texto cita a chave de um item do projeto de origem.", key.Value));
            foreach (var path in AnchorNames(sourceAnchors).Where(path => text.Contains(path, StringComparison.OrdinalIgnoreCase)))
                findings.Add(new SharedFinding("anchor", field, "O texto cita um arquivo do projeto de origem. Descreva o que ele faz, sem o nome.", path));
            findings.AddRange(CodeBlocks(field, text));
        }

        var stacks = draft.Technologies.Select(id => id.Trim().ToLowerInvariant()).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (stacks.Count == 0)
            findings.Add(new SharedFinding("stack", "technologies", "Declare a stack a que o conhecimento vale.", null));
        else if (stacks.Count > MaxTechnologies)
            findings.Add(new SharedFinding("stack", "technologies", $"Declare até {MaxTechnologies} tecnologias.", null));
        foreach (var id in stacks.Take(MaxTechnologies))
        {
            if (Technologies.Find(id) is null)
                findings.Add(new SharedFinding("stack", "technologies", "Tecnologia que o Spock não conhece.", id));
            else if (!sourceStacks.Contains(id))
                findings.Add(new SharedFinding("stack", "technologies", "O projeto de origem não usa esta tecnologia; analise o projeto ou tire-a da lista.", id));
        }

        return findings;
    }

    // Nome inteiro, sem diferenciar maiúsculas, com o separador trocado: "acme-orders" também acusa "Acme Orders" e "acme_orders".
    internal static bool Mentions(string text, string name)
    {
        foreach (var variant in Variants(name))
        {
            var pattern = $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(variant)}(?![\p{{L}}\p{{N}}])";
            if (Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return true;
        }

        return false;
    }

    private static IEnumerable<string> Variants(string name) =>
        new[] { name, Separators().Replace(name, " "), Separators().Replace(name, "-"), Separators().Replace(name, "_"), Separators().Replace(name, ".") }
            .Distinct(StringComparer.OrdinalIgnoreCase);

    // O arquivo e o nome dele: "src/Orders/OrderService.cs" acusa os dois.
    private static IEnumerable<string> AnchorNames(IReadOnlyList<KnowledgeAnchor> anchors) =>
        anchors.SelectMany(anchor => new[] { anchor.Path, anchor.Path[(anchor.Path.LastIndexOf('/') + 1)..] })
            .Where(name => name.Length >= MinPathName).Distinct(StringComparer.OrdinalIgnoreCase);

    private static IEnumerable<SharedFinding> CodeBlocks(string field, string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var inside = false;
        var count = 0;
        var chars = 0;
        var indented = 0;
        foreach (var line in lines)
        {
            if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
            {
                if (inside && Over(count, chars)) yield return Block(field);
                inside = !inside;
                count = 0;
                chars = 0;
                indented = 0;
                continue;
            }

            if (inside)
            {
                count++;
                chars += line.Length;
                continue;
            }

            // Bloco recuado: seis linhas seguidas com quatro espaços ou tabulação.
            indented = line.StartsWith("    ", StringComparison.Ordinal) || line.StartsWith('\t') ? indented + 1 : 0;
            if (indented == MaxCodeLines + 1) yield return Block(field);
        }

        // Cerca aberta e nunca fechada: o resto do texto é bloco.
        if (inside && Over(count, chars)) yield return Block(field);
        foreach (Match span in InlineCode().Matches(text))
            if (span.Groups["code"].Length > MaxInlineCodeChars) yield return Block(field);
    }

    private static bool Over(int lines, int chars) => lines > MaxCodeLines || chars > MaxCodeChars;

    private static SharedFinding Block(string field) =>
        new("code-block", field, $"Bloco de código acima de {MaxCodeLines} linhas ou {MaxCodeChars} caracteres. Descreva a ideia em texto.", null);

    [GeneratedRegex(@"[-_.\s]+")]
    private static partial Regex Separators();

    [GeneratedRegex(@"`(?<code>[^`\n]+)`")]
    private static partial Regex InlineCode();
}
