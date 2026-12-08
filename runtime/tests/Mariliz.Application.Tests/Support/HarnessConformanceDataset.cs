using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests.Support;

// O dataset de conformidade (intelligence/evaluations/datasets/harness-conformance.json) lido do mesmo jeito pelo teste de integridade e
// pelo gate: a rubrica sai do extrator do produto e o diff sai do GitChangeReader, num git de verdade.
internal static class HarnessConformanceDataset
{
    private static readonly string DatasetPath = Path.Combine(ContractFiles.Root, "intelligence", "evaluations", "datasets", "harness-conformance.json");
    private static readonly Lazy<JsonNode> Loaded = new(() => JsonNode.Parse(File.ReadAllText(DatasetPath))!);

    public static string FilePath => DatasetPath;

    public static JsonNode Dataset => Loaded.Value;

    public static IEnumerable<JsonNode> Cases => Dataset["cases"]!.AsArray().Select(node => node!);

    public static JsonNode CaseOf(string id) => Cases.Single(item => item["id"]!.GetValue<string>() == id);

    public static (HarnessRubric Rubric, IReadOnlyList<(string Id, string Kind)> Components) RubricOf(JsonNode item)
    {
        var set = Dataset["rubricSets"]![item["rubricSet"]!.GetValue<string>()]!.AsArray().Select(node => node!).ToList();
        var edited = EditedOf(item);
        var files = new MemoryProjectFiles();
        var components = new List<HarnessComponentStatus>();
        foreach (var entry in set)
        {
            var path = entry["path"]!.GetValue<string>();
            files.Write(path, entry["content"]!.GetValue<string>());
            var state = edited.Contains(entry["id"]!.GetValue<string>()) ? "modified" : "intact";
            components.Add(new HarnessComponentStatus(entry["id"]!.GetValue<string>(), entry["label"]!.GetValue<string>(), entry["kind"]!.GetValue<string>(), "0.1.0", state, true,
                [new HarnessFileStatus(path, "file", state)]));
        }
        var status = new HarnessStatus("dataset", DateTimeOffset.UnixEpoch, true, true, "1", "claude-code", null, components, [], components.Count, 0, 0, 0);
        var declared = item["rules"] is { } yaml ? ProjectRuleReader.Parse(yaml.GetValue<string>()) : ProjectRuleDeclarations.None;
        return (HarnessRubricExtractor.Extract(status, files, declared), [.. components.Select(component => (component.Id, component.Kind))]);
    }

    // O que a rubrica do caso deve conter: os componentes do conjunto que a pessoa não editou, mais as regras QR declaradas que o motor decide.
    public static List<string> ExpectedRubricIds(JsonNode item, IReadOnlyList<(string Id, string Kind)> components)
    {
        var edited = EditedOf(item);
        return [.. components.Where(component => !edited.Contains(component.Id)).Select(component => component.Id)
            .Concat(DeclaredIds(item)).Order(StringComparer.Ordinal)];
    }

    public static HashSet<string> EditedOf(JsonNode item) =>
        [.. (item["edited"]?.AsArray() ?? []).Select(node => node!.GetValue<string>())];

    // As regras QR declaradas que o extrator aceita: as que o motor decide por padrão no diff.
    public static IEnumerable<string> DeclaredIds(JsonNode item)
    {
        if (item["rules"] is not { } yaml) return [];
        var declared = ProjectRuleReader.Parse(yaml.GetValue<string>());
        return declared.Declared.Select(rule => rule.Id).Distinct(StringComparer.Ordinal)
            .Where(ruleId => RuleCatalog.Find(ruleId)?.Validation == RuleValidations.Deterministic);
    }

    public static async Task<ChangeSet> ReadChangesAsync(JsonNode item)
    {
        using var project = new TempProject();
        Write(project, item["base"]);
        project.Git("init", "-b", "main");
        project.Write(".gitkeep", "");
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        Write(project, item["change"]);
        var reader = new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory());
        return await reader.ReadWorkingTreeAsync(project.Root, CancellationToken.None);
    }

    private static void Write(TempProject project, JsonNode? files)
    {
        foreach (var (path, content) in files?.AsObject() ?? [])
            project.Write(path, content!.GetValue<string>());
    }

    public static string Squash(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    // Só o que os globs gerados usam: "**/" (qualquer pasta, ou nenhuma) e "*" (dentro do nome). É de propósito outra implementação que
    // a do produto (PathGlob): serve de gabarito independente para a seleção da rubrica.
    public static bool GlobMatches(string glob, string path) =>
        Regex.IsMatch(path, "^" + Regex.Escape(glob).Replace(@"\*\*/", "(.*/)?").Replace(@"\*", "[^/]*") + "$");
}
