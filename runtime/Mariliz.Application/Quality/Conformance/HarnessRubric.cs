namespace Mariliz.Application.Quality.Conformance;

public static class RubricSources
{
    public const string HarnessRule = "harness-rule";
    public const string HarnessSkill = "harness-skill";
    public const string ProjectRule = "project-rule";
}

public static class RubricOmissionReasons
{
    /// <summary>A pessoa editou o arquivo depois de gerado: o texto é dela, não o que o Harness pediu.</summary>
    public const string Modified = "modified";
    /// <summary>A pessoa escolheu manter a própria versão num conflito.</summary>
    public const string Kept = "kept";
    public const string Missing = "missing";
    public const string OutOfScope = "out-of-scope";
    public const string Unreadable = "unreadable";
    public const string TooLarge = "too-large";
}

/// <summary>Uma regra ou skill contra a qual o diff é conferido.</summary>
/// <param name="Id">O componente do Harness (<c>mariliz.rule.general</c>) ou a regra do motor (<c>QR-REL-002</c>): é o que um achado cita.</param>
/// <param name="AppliesTo">Os globs do cabeçalho <c>paths:</c> da regra gerada; vazio quando ela vale para o projeto todo.</param>
/// <param name="Severity">Só em <see cref="RubricSources.ProjectRule"/>: a gravidade que vale para o projeto.</param>
/// <param name="Mode">Só em <see cref="RubricSources.ProjectRule"/>: informa o que o projeto declarou; um achado de conformidade nunca bloqueia, seja qual for.</param>
public sealed record RubricEntry(string Id, string Source, string Title, string? Path, IReadOnlyList<string> AppliesTo, string Text, bool Truncated,
    string? Severity = null, string? Mode = null);

/// <summary>Um arquivo do Harness que ficou fora da rubrica, e por quê: o relatório diz o que não foi usado.</summary>
public sealed record RubricOmission(string Id, string Title, string? Path, string Reason);

public sealed record HarnessRubric(IReadOnlyList<RubricEntry> Entries, IReadOnlyList<RubricOmission> Omissions)
{
    public static HarnessRubric Empty { get; } = new([], []);

    public bool IsEmpty => Entries.Count == 0;

    public int Chars => Entries.Sum(entry => entry.Text.Length);
}
