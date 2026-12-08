using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using YamlDotNet.Core;

namespace Mariliz.Application.Quality.Rules;

/// <summary>Um ajuste que o projeto declara para uma regra, como está em <c>rules:</c> no spock.yaml.</summary>
public sealed record RuleDeclaration(string Id, string? Severity, string? Mode);

public static class RuleIssueCodes
{
    public const string SectionInvalid = "rules-section-invalid";
    public const string MissingId = "missing-id";
    public const string UnknownRule = "unknown-rule";
    public const string Duplicate = "duplicate-rule";
    public const string InvalidSeverity = "invalid-severity";
    public const string InvalidMode = "invalid-mode";
    public const string MandatoryWeakened = "mandatory-weakened";
    public const string NeverBlocks = "never-blocks";
}

/// <summary>O que não pôde valer em uma declaração, e por quê. Nunca derruba a revisão: o valor recusado é ignorado.</summary>
public sealed record RuleIssue(string RuleId, string Code, string Message);

public sealed record ProjectRuleDeclarations(IReadOnlyList<RuleDeclaration> Declared, IReadOnlyList<RuleIssue> Issues)
{
    public static ProjectRuleDeclarations None { get; } = new([], []);

    public bool IsEmpty => Declared.Count == 0 && Issues.Count == 0;
}

/// <summary>
/// Lê a seção <c>rules:</c> do arquivo de declaração do projeto (spock.yaml, ou mariliz.yaml num projeto anterior à troca de nome).
/// Só leitura: a aplicação nunca escreve nessa seção, que é da pessoa e vai para o Git com o resto da declaração. Uma seção
/// malformada vira um aviso, não uma falha.
/// </summary>
/// <remarks>
/// <code>
/// rules:
///   - id: QR-REL-002
///     severity: high      # opcional
///     mode: warning       # opcional: informative, warning ou blocking
/// </code>
/// </remarks>
public static class ProjectRuleReader
{
    private sealed class Document
    {
        public List<Entry>? Rules { get; set; }
    }

    private sealed class Entry
    {
        public string? Id { get; set; }
        public string? Severity { get; set; }
        public string? Mode { get; set; }
    }

    public static ProjectRuleDeclarations Read(IProjectFiles files)
    {
        var name = files.Naming().Declaration;
        var text = files.ReadText(name);
        if (text is null) return ProjectRuleDeclarations.None;
        return Parse(text, name);
    }

    public static ProjectRuleDeclarations Parse(string yaml, string fileName = "spock.yaml")
    {
        Document? document;
        try
        {
            document = YamlFiles.Reader.Deserialize<Document>(yaml);
        }
        catch (YamlException)
        {
            // Um arquivo que não lê como YAML já é problema da declaração (a validação do Harness o aponta); aqui só se sabe que a seção não foi lida.
            return new ProjectRuleDeclarations([], [new RuleIssue("", RuleIssueCodes.SectionInvalid, $"A seção rules de {fileName} não pôde ser lida: o arquivo ou a seção não estão em YAML válido.")]);
        }
        if (document?.Rules is null) return ProjectRuleDeclarations.None;

        var declared = new List<RuleDeclaration>();
        var issues = new List<RuleIssue>();
        foreach (var entry in document.Rules)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.Id))
            {
                issues.Add(new RuleIssue("", RuleIssueCodes.MissingId, $"Um item de rules em {fileName} não tem id."));
                continue;
            }
            declared.Add(new RuleDeclaration(entry.Id.Trim(), Blank(entry.Severity), Blank(entry.Mode)));
        }
        return new ProjectRuleDeclarations(declared, issues);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
}
