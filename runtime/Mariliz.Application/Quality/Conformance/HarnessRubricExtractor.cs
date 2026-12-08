using System.Text;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Rules;

namespace Mariliz.Application.Quality.Conformance;

/// <summary>
/// Monta a rubrica da conformidade: o texto das regras e skills que o Harness gravou neste projeto e que a pessoa não mexeu, mais as
/// regras <c>QR-*</c> que ela declarou em <c>rules:</c>. Não usa modelo e não escreve nada: lê o estado que o Harness já conhece
/// (<see cref="HarnessStatus"/>) e os arquivos. Um arquivo que a pessoa editou, manteve ou apagou fica de fora, porque o que ela
/// escreveu é decisão dela e não o que o Harness pediu; o que ficou fora volta em <see cref="HarnessRubric.Omissions"/>.
/// </summary>
public static class HarnessRubricExtractor
{
    public const int MaxEntryChars = 6_000;
    public const int MaxRubricChars = 24_000;

    // Texto para o agente que não aparece num diff (como chamar o Spock, tabela de comandos, o que reportar) ou que diz não ser convenção
    // do projeto (padrões de outros projetos): conferir o diff contra ele só produziria achado sem como provar.
    private static readonly HashSet<string> NotAboutTheDiff =
    [
        Catalog.RuleRepoCommands,
        Catalog.IdeClaudeBootstrap, Catalog.IdeCodexBootstrap, Catalog.IdeCursorRule,
        Catalog.SkillHarnessContract, Catalog.SkillAgentsHarnessContract,
        Catalog.RulePatternsReact, Catalog.RulePatternsAngular, Catalog.RulePatternsDotnet, Catalog.RulePatternsFullstack
    ];

    /// <param name="harness">O estado do Harness, ou nulo quando a revisão não o tem.</param>
    /// <param name="declared">A seção <c>rules:</c> do projeto.</param>
    public static HarnessRubric Extract(HarnessStatus? harness, IProjectFiles files, ProjectRuleDeclarations declared)
    {
        var omissions = new List<RubricOmission>();
        var projectRules = ProjectRuleEntries(declared);
        // As regras que a pessoa declarou entram primeiro no orçamento: foram escolha dela, e são curtas.
        var budget = MaxRubricChars - projectRules.Sum(entry => entry.Text.Length);
        var entries = new List<RubricEntry>(HarnessEntries(harness, files, budget, omissions));
        entries.AddRange(projectRules);
        return new HarnessRubric(entries, omissions);
    }

    private static List<RubricEntry> HarnessEntries(HarnessStatus? harness, IProjectFiles files, int budget, List<RubricOmission> omissions)
    {
        var entries = new List<RubricEntry>();
        if (harness is null) return entries;

        var candidates = harness.Components
            .Where(component => Source(component) is not null && !NotAboutTheDiff.Contains(component.Id))
            .OrderBy(component => component.Id, StringComparer.Ordinal);
        foreach (var component in candidates)
        {
            foreach (var file in component.Files.Where(file => file.Mode == "file").OrderBy(file => file.Path, StringComparer.Ordinal))
            {
                if (OmissionOf(file.State) is { } reason) { omissions.Add(new(component.Id, component.Label, file.Path, reason)); continue; }
                var text = files.ReadText(file.Path);
                if (string.IsNullOrWhiteSpace(text)) { omissions.Add(new(component.Id, component.Label, file.Path, RubricOmissionReasons.Unreadable)); continue; }

                var (globs, body) = SplitFrontmatter(text);
                var (clipped, truncated) = Clip(body, MaxEntryChars);
                if (clipped.Length > budget) { omissions.Add(new(component.Id, component.Label, file.Path, RubricOmissionReasons.TooLarge)); continue; }
                budget -= clipped.Length;
                entries.Add(new RubricEntry(component.Id, Source(component)!, component.Label, file.Path, globs, clipped, truncated));
            }
        }
        return entries;
    }

    private static string? Source(HarnessComponentStatus component) => component.Kind.ToLowerInvariant() switch
    {
        "rule" => RubricSources.HarnessRule,
        "skill" => RubricSources.HarnessSkill,
        _ => null
    };

    private static string? OmissionOf(string state) => state switch
    {
        "intact" => null,
        "kept" => RubricOmissionReasons.Kept,
        "missing" => RubricOmissionReasons.Missing,
        "outOfScope" => RubricOmissionReasons.OutOfScope,
        _ => RubricOmissionReasons.Modified
    };

    // Só as que o motor prova por padrão no diff: as outras (modelo, análise, execução, fonte externa) já têm o próprio juiz, e perguntar de novo ao modelo contradiria ou repetiria o veredito.
    private static List<RubricEntry> ProjectRuleEntries(ProjectRuleDeclarations declared)
    {
        if (declared.Declared.Count == 0) return [];
        var resolution = RuleResolver.Resolve(RuleCatalog.Canonical, declared);
        var ids = declared.Declared.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. resolution.Rules
                .Where(resolved => ids.Contains(resolved.Rule.Id) && resolved.Rule.Validation == RuleValidations.Deterministic)
                .Select(resolved => new RubricEntry(resolved.Rule.Id, RubricSources.ProjectRule, resolved.Rule.Title, null, [],
                    $"{resolved.Rule.Title}. {resolved.Rule.Expected}", false, resolved.Severity, resolved.Mode))
        ];
    }

    // O cabeçalho "paths:" das regras geradas diz onde elas valem; some do texto e fica em AppliesTo.
    private static (IReadOnlyList<string> Globs, string Body) SplitFrontmatter(string text)
    {
        var normalized = text.Replace("\r\n", "\n");
        if (!normalized.StartsWith("---\n", StringComparison.Ordinal)) return ([], normalized.Trim());
        var end = normalized.IndexOf("\n---\n", 3, StringComparison.Ordinal);
        if (end < 0) return ([], normalized.Trim());

        var globs = new List<string>();
        var inPaths = false;
        foreach (var line in normalized[4..end].Split('\n'))
        {
            if (!line.StartsWith(' ') && !line.StartsWith('-')) inPaths = line.TrimEnd() == "paths:";
            else if (inPaths && line.TrimStart().StartsWith("- ", StringComparison.Ordinal))
                globs.Add(line.TrimStart()[2..].Trim().Trim('"', '\''));
        }
        return (globs, normalized[(end + 5)..].Trim());
    }

    // Corta numa quebra de linha para não deixar uma regra pela metade de uma frase.
    private static (string Text, bool Truncated) Clip(string text, int max)
    {
        if (text.Length <= max) return (text, false);
        var cut = text.LastIndexOf('\n', max - 1);
        return (new StringBuilder(text[..(cut > 0 ? cut : max)].TrimEnd()).Append("\n(regra cortada por tamanho)").ToString(), true);
    }
}
