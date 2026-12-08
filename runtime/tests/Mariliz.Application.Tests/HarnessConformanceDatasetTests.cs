using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O gabarito da conformidade com o Harness, escrito à mão. Aqui só se prova que o dataset está em ordem: a rubrica de cada caso sai do
// extrator, cada quebra esperada cita regra dela e uma linha adicionada do diff, e nada de terceiro entrou. Nenhum modelo roda, então
// nada aqui mede a qualidade do julgamento; o gate contra regressão vem com o contrato da pergunta ao modelo.
public class HarnessConformanceDatasetTests
{
    private const int MinCases = 30;

    private static readonly string DatasetPath = Path.Combine(ContractFiles.Root, "intelligence", "evaluations", "datasets", "harness-conformance.json");
    private static readonly string[] Difficulties = ["follows", "clear", "subtle", "trap"];
    private static readonly Lazy<JsonNode> Loaded = new(() => JsonNode.Parse(File.ReadAllText(DatasetPath))!);

    private static JsonNode Dataset => Loaded.Value;

    private static IEnumerable<JsonNode> Cases => Dataset["cases"]!.AsArray().Select(node => node!);

    public static TheoryData<string> CaseIds()
    {
        var ids = new TheoryData<string>();
        foreach (var item in Cases) ids.Add(item["id"]!.GetValue<string>());
        return ids;
    }

    private static JsonNode CaseOf(string id) => Cases.Single(item => item["id"]!.GetValue<string>() == id);

    [Fact]
    public void Tem_o_minimo_de_casos_ids_unicos_e_a_proporcao_pedida()
    {
        Assert.Equal("harness-conformance.eval.v1", Dataset["schema"]!.GetValue<string>());
        var cases = Cases.ToList();
        Assert.True(cases.Count >= MinCases, $"{cases.Count} casos; o mínimo é {MinCases}");
        Assert.Equal(cases.Count, cases.Select(item => item["id"]!.GetValue<string>()).Distinct(StringComparer.Ordinal).Count());
        Assert.All(cases, item => Assert.Contains(item["difficulty"]!.GetValue<string>(), Difficulties));

        var breaking = cases.Count(item => item["expect"]!.AsArray().Count > 0);
        Assert.InRange(breaking, cases.Count * 0.4, cases.Count * 0.6);
        // As quebras vêm em modo claro e em modo sutil, e há armadilhas dos dois lados.
        Assert.Contains(cases, item => item["difficulty"]!.GetValue<string>() == "clear" && item["expect"]!.AsArray().Count > 0);
        Assert.Contains(cases, item => item["difficulty"]!.GetValue<string>() == "subtle" && item["expect"]!.AsArray().Count > 0);
        Assert.Contains(cases, item => item["difficulty"]!.GetValue<string>() == "trap" && item["expect"]!.AsArray().Count > 0);
        Assert.Contains(cases, item => item["difficulty"]!.GetValue<string>() == "trap" && item["expect"]!.AsArray().Count == 0);
        Assert.Contains(cases, item => item["neverBlocks"] is not null);
        Assert.Contains(cases, item => item["outsideRule"] is not null);
        Assert.Contains(cases, item => item["edited"] is not null);
        // Mais de uma linguagem e mais de uma stack.
        Assert.Contains(cases, item => item["rubricSet"]!.GetValue<string>() == "dotnet");
        Assert.Contains(cases, item => item["rubricSet"]!.GetValue<string>() == "react");
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public void A_rubrica_do_caso_sai_do_extrator_e_so_perde_o_que_a_pessoa_editou(string id)
    {
        var item = CaseOf(id);
        var (rubric, components) = RubricOf(item);
        var edited = EditedOf(item);

        var expectedIds = components.Where(component => !edited.Contains(component.Id)).Select(component => component.Id)
            .Concat(DeclaredIds(item)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(expectedIds, rubric.Entries.Select(entry => entry.Id).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(edited.Order(StringComparer.Ordinal), rubric.Omissions.Select(omission => omission.Id).Order(StringComparer.Ordinal));
        Assert.All(rubric.Omissions, omission => Assert.Equal(RubricOmissionReasons.Modified, omission.Reason));
        Assert.All(rubric.Entries, entry => Assert.False(entry.Truncated, $"{entry.Id} foi cortada: a rubrica do caso passou do teto"));
        Assert.True(rubric.Chars <= HarnessRubricExtractor.MaxRubricChars);
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public async Task Cada_quebra_esperada_cita_regra_da_rubrica_e_uma_linha_adicionada_do_diff(string id)
    {
        var item = CaseOf(id);
        var (rubric, _) = RubricOf(item);
        var changes = await ReadChangesAsync(item);
        var expect = item["expect"]!.AsArray().Select(node => node!).ToList();

        // Um caso sem nada adicionado não testa nada.
        Assert.Contains(changes.Files, file => file.AddedLines.Any());
        foreach (var wanted in expect)
        {
            var ruleId = wanted["ruleId"]!.GetValue<string>();
            var entry = Assert.Single(rubric.Entries, candidate => candidate.Id == ruleId);
            Assert.Contains(Squash(wanted["quote"]!.GetValue<string>()), Squash(entry.Text));

            var path = wanted["path"]!.GetValue<string>();
            var line = wanted["line"]!.GetValue<int>();
            var added = changes.Files.SingleOrDefault(file => file.Path == path)?.AddedLines.SingleOrDefault(candidate => candidate.NewNumber == line);
            Assert.True(added is not null, $"{path}:{line} não é uma linha adicionada do diff");
            Assert.Contains(Squash(wanted["excerpt"]!.GetValue<string>()), Squash(added!.Text));
            if (entry.AppliesTo.Count > 0)
                Assert.True(entry.AppliesTo.Any(glob => GlobMatches(glob, path)), $"{ruleId} não vale para {path}");
        }
    }

    [Theory]
    [MemberData(nameof(CaseIds))]
    public async Task A_armadilha_de_escopo_so_toca_arquivos_fora_do_paths_da_regra(string id)
    {
        var item = CaseOf(id);
        if (item["outsideRule"] is not { } outside) return;

        var (rubric, _) = RubricOf(item);
        var entry = Assert.Single(rubric.Entries, candidate => candidate.Id == outside.GetValue<string>());
        Assert.NotEmpty(entry.AppliesTo);
        var changes = await ReadChangesAsync(item);
        Assert.NotEmpty(changes.Files);
        Assert.All(changes.Files, file => Assert.DoesNotContain(entry.AppliesTo, glob => GlobMatches(glob, file.Path)));
        Assert.Empty(item["expect"]!.AsArray());
    }

    [Fact]
    public void O_dataset_e_sintetico_sem_url_de_terceiro_email_segredo_real_nem_travessao()
    {
        var text = File.ReadAllText(DatasetPath);
        foreach (Match match in Regex.Matches(text, @"https?://([^/\s""\\:]+)"))
            Assert.True(match.Groups[1].Value is "localhost" or "example.com" || match.Groups[1].Value.EndsWith(".example.com", StringComparison.Ordinal), match.Value);
        Assert.DoesNotMatch(@"[\w.+-]+@[\w-]+\.[a-z]{2,}", text);
        Assert.DoesNotMatch(@"ghp_|\bsk-[A-Za-z0-9]{10,}|AKIA[0-9A-Z]{12,}|xox[bp]-|-----BEGIN", text);
        Assert.DoesNotContain('\u2014', text);
        Assert.DoesNotContain('\u2013', text);
    }

    private static (HarnessRubric Rubric, IReadOnlyList<(string Id, string Kind)> Components) RubricOf(JsonNode item)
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

    private static HashSet<string> EditedOf(JsonNode item) =>
        [.. (item["edited"]?.AsArray() ?? []).Select(node => node!.GetValue<string>())];

    // As regras QR declaradas que o extrator aceita: as que o motor decide por padrão no diff.
    private static IEnumerable<string> DeclaredIds(JsonNode item)
    {
        if (item["rules"] is not { } yaml) return [];
        var declared = ProjectRuleReader.Parse(yaml.GetValue<string>());
        return declared.Declared.Select(rule => rule.Id).Distinct(StringComparer.Ordinal)
            .Where(ruleId => RuleCatalog.Find(ruleId)?.Validation == RuleValidations.Deterministic);
    }

    private static async Task<ChangeSet> ReadChangesAsync(JsonNode item)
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

    private static string Squash(string text) => string.Concat(text.Where(character => !char.IsWhiteSpace(character)));

    // Só o que os globs gerados usam: "**/" (qualquer pasta, ou nenhuma) e "*" (dentro do nome).
    private static bool GlobMatches(string glob, string path) =>
        Regex.IsMatch(path, "^" + Regex.Escape(glob).Replace(@"\*\*/", "(.*/)?").Replace(@"\*", "[^/]*") + "$");
}
