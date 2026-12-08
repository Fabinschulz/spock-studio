using System.Text.RegularExpressions;
using Mariliz.Application.Quality.Conformance;
using static Mariliz.Application.Tests.Support.HarnessConformanceDataset;

namespace Mariliz.Application.Tests;

// O gabarito da conformidade com o Harness, escrito à mão. Aqui só se prova que o dataset está em ordem: a rubrica de cada caso sai do
// extrator, cada quebra esperada cita regra dela e uma linha adicionada do diff, e nada de terceiro entrou. Nenhum modelo roda, então
// nada aqui mede a qualidade do julgamento; a conferência mecânica da citação está em HarnessConformanceGateTests.
public class HarnessConformanceDatasetTests
{
    private const int MinCases = 30;

    private static readonly string[] Difficulties = ["follows", "clear", "subtle", "trap"];

    public static TheoryData<string> CaseIds()
    {
        var ids = new TheoryData<string>();
        foreach (var item in Cases) ids.Add(item["id"]!.GetValue<string>());
        return ids;
    }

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

        Assert.Equal(ExpectedRubricIds(item, components),rubric.Entries.Select(entry => entry.Id).Order(StringComparer.Ordinal).ToList());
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
        var text = File.ReadAllText(FilePath);
        foreach (Match match in Regex.Matches(text, @"https?://([^/\s""\\:]+)"))
            Assert.True(match.Groups[1].Value is "localhost" or "example.com" || match.Groups[1].Value.EndsWith(".example.com", StringComparison.Ordinal), match.Value);
        Assert.DoesNotMatch(@"[\w.+-]+@[\w-]+\.[a-z]{2,}", text);
        Assert.DoesNotMatch(@"ghp_|\bsk-[A-Za-z0-9]{10,}|AKIA[0-9A-Z]{12,}|xox[bp]-|-----BEGIN", text);
        Assert.DoesNotContain('\u2014', text);
        Assert.DoesNotContain('\u2013', text);
    }
}
