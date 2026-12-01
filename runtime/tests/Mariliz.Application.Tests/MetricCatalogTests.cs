using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Management;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// E1: cada número de gestão tem definição, fórmula, fonte, período e limitações num catálogo versionado, e as leituras do Boot
// dizem de onde os números vêm e até quando valem.
public class MetricCatalogTests
{
    private static JsonObject Catalog() => new()
    {
        ["version"] = MetricCatalog.Version,
        ["metrics"] = new JsonArray(MetricCatalog.All.Select(metric => (JsonNode)new JsonObject
        {
            ["id"] = metric.Id, ["label"] = metric.Label, ["unit"] = metric.Unit, ["definition"] = metric.Definition,
            ["formula"] = metric.Formula, ["source"] = metric.Source, ["period"] = metric.Period,
            ["limitations"] = new JsonArray(metric.Limitations.Select(text => (JsonNode)text).ToArray())
        }).ToArray())
    };

    [Fact]
    public void Toda_metrica_tem_id_unico_e_todos_os_campos_preenchidos()
    {
        Assert.Equal(MetricCatalog.All.Count, MetricCatalog.All.Select(metric => metric.Id).Distinct().Count());
        Assert.All(MetricCatalog.All, metric =>
        {
            Assert.All(new[] { metric.Label, metric.Unit, metric.Definition, metric.Formula, metric.Source, metric.Period },
                field => Assert.False(string.IsNullOrWhiteSpace(field), metric.Id));
            Assert.NotEmpty(metric.Limitations);
        });
    }

    [Fact]
    public void O_catalogo_cobre_os_indicadores_que_o_motor_calcula_e_cada_regra_de_risco()
    {
        string[] calculated = ["wip", "throughput", "leadTime", "cycleTime", "blocked", "overdue", "forecast", "milestoneOutlook", "riskRules"];

        Assert.Equal(calculated.Order(), MetricCatalog.All.Select(metric => metric.Id).Order());
        // A fórmula dos riscos cita as regras que o motor avalia: regra nova sem catálogo falha aqui.
        Assert.All(RiskRules.All, rule => Assert.Contains(rule, MetricCatalog.Get("riskRules").Formula));
        Assert.Throws<InvalidOperationException>(() => MetricCatalog.Get("inventada"));
    }

    // A fixture é a versão que a IDE e a tela leem. Mudar uma definição, fórmula ou limiar sem subir MetricCatalog.Version
    // faria dois números iguais terem significados diferentes sem ninguém notar.
    [Fact]
    public void O_catalogo_confere_com_a_fixture_e_a_mudanca_pede_nova_versao()
    {
        var pretty = Catalog().ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            .ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "management", "metrics-catalog.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "O catálogo de métricas mudou. Se foi deliberado, suba MetricCatalog.Version e regenere com MARILIZ_UPDATE_GOLDEN=1.");
    }

    private static JsonObject Source(string provider, string status, string? syncedAt, bool complete) => new()
    {
        ["provider"] = provider, ["resourceName"] = "acme/app", ["lastSyncStatus"] = status, ["lastSyncedAt"] = syncedAt, ["complete"] = complete
    };

    private static List<string> TrackingEvidence(params JsonObject[] sources) => [.. CapabilitySummaries.Describe("management.tracking", new JsonObject
    {
        ["kinds"] = new JsonArray(new JsonObject { ["kind"] = "issues" }),
        ["complete"] = sources.All(source => source["complete"]!.GetValue<bool>()),
        ["sources"] = new JsonArray(sources.Select(source => (JsonNode)source).ToArray())
    }).Evidence];

    [Fact]
    public void Fonte_completa_diz_o_dia_da_ultima_sincronizacao_completa()
    {
        var evidence = TrackingEvidence(Source("github", "succeeded", "2026-11-10T12:00:00+00:00", true));

        Assert.Contains("Fonte GitHub: última sincronização completa em 2026-11-10.", evidence);
    }

    [Fact]
    public void Fonte_que_falhou_diz_ate_quando_os_dados_valem_e_nunca_a_data_da_falha()
    {
        var evidence = TrackingEvidence(Source("jira", "failed", "2026-11-01T08:00:00+00:00", false));

        Assert.Contains("Fonte Jira: a última sincronização não terminou; os dados valem até a última completa, em 2026-11-01.", evidence);
        Assert.Contains("A última sincronização foi parcial: o resultado pode estar incompleto.", evidence);
    }

    [Fact]
    public void Fonte_sem_nenhuma_completa_nao_inventa_data()
    {
        var evidence = TrackingEvidence(Source("github", "partial", null, false));

        Assert.Contains("Fonte GitHub: nenhuma sincronização completa até agora.", evidence);
    }

    [Fact]
    public void Mais_de_uma_fonte_do_mesmo_provedor_se_distingue_pela_posicao_e_nao_pelo_nome_do_repositorio()
    {
        var evidence = TrackingEvidence(Source("github", "succeeded", "2026-11-10T12:00:00+00:00", true), Source("github", "failed", null, false));

        Assert.Contains("Fonte GitHub (1 de 2): última sincronização completa em 2026-11-10.", evidence);
        Assert.Contains("Fonte GitHub (2 de 2): nenhuma sincronização completa até agora.", evidence);
        Assert.DoesNotContain(evidence, line => line.Contains("acme/app", StringComparison.Ordinal));
    }

    [Fact]
    public void Riscos_citam_a_definicao_e_as_regras_do_catalogo()
    {
        var summary = CapabilitySummaries.Describe("management.risks", new JsonObject { ["hasData"] = true, ["risks"] = new JsonArray() });

        Assert.Contains(summary.Evidence, line => line.StartsWith($"Definições (catálogo de métricas v{MetricCatalog.Version}): [riskRules]", StringComparison.Ordinal));
        Assert.Contains(summary.Evidence, line => line.Contains("stalled-wip", StringComparison.Ordinal));
    }
}
