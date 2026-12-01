using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// D3: a Gestão olha a última revisão da Qualidade de cada item sincronizado. Há risco enquanto ela tem bloqueio aberto e a entrega não foi
// aprovada; as revisões e as decisões são lidas, nunca gravadas, e a IDE só recebe a chave e o título do item no nível que a política libera.
public sealed class DeliveryPendingRiskTests : IDisposable
{
    private const string Description = "DESCRICAO-SIGILOSA-DO-ITEM";
    private const string Excerpt = "TRECHO-DE-CODIGO-SIGILOSO";
    private const string Title = "Cobrar frete por região";

    private readonly IntegrationHarness _h = new();
    private readonly FileReviewStore _store;
    private readonly ReviewDecisionService _decisions;
    private ProjectIntegration _integration = null!;
    private int _sequence;

    public DeliveryPendingRiskTests()
    {
        _store = new FileReviewStore(_h.DataDir);
        _decisions = new ReviewDecisionService(_h.Workspace, _store, _h.Clock, _h.Audit);
    }

    public void Dispose() => _h.Dispose();

    private DateTimeOffset Ago(int days) => _h.Clock.UtcNow.AddDays(-days);

    private async Task Seed(params string[] keys)
    {
        _integration = await _h.LinkGitHubAsync();
        var data = new SyncedData();
        var at = Ago(1);
        foreach (var key in keys)
            data.Upsert(new WorkItem(DataKinds.Issues, key, Title, "Story", "In Progress", StatusCategories.InProgress, [], [], Ago(5), Ago(1), null, null, null,
                $"https://acme.atlassian.net/browse/{key}", [], null, null, Description, null), at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, keys.Length, keys.Length, 0, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, _integration.Id, data);
    }

    private ReviewOrigin Origin(string key) => new(IntegrationProviders.GitHub, _integration.Id, key, Title, "Story", $"https://acme.atlassian.net/browse/{key}", Ago(1));

    private ReviewFinding Finding(string reviewId, string id, string mode = RuleModes.Blocking) =>
        new(id, "secret.token", reviewId, _h.ProjectId, "src/Total.cs", 3, 3, true, "security", QualitySeverities.High, FindingConfidences.Confirmed,
            "Segredo no código", "Há um segredo no arquivo.", new FindingEvidence(Excerpt, "line", "diff", null, []), "Sem segredo no código.", "Há um segredo.",
            "Tirar o segredo do código.", null, null, "engine", "rule", "open", Ago(2), mode);

    // Grava uma revisão com a origem e os achados dados; devolve o id.
    private string Save(string? key, int daysAgo, params string[] findingIds) => SaveAs(key, daysAgo, RuleModes.Blocking, findingIds);

    private string SaveAs(string? key, int daysAgo, string mode, params string[] findingIds)
    {
        var id = $"rev-{++_sequence:x12}";
        var findings = findingIds.Select(finding => Finding(id, finding, mode)).ToList();
        var verdict = findings.Count == 0 ? ReviewVerdicts.Approved : mode == RuleModes.Blocking ? ReviewVerdicts.Rejected : ReviewVerdicts.ApprovedWithWarnings;
        _store.Save(new ReviewRecord(ReviewContract.Version, id, _h.ProjectId, "working_tree", "main", null, null, "abc123", Ago(daysAgo), Ago(daysAgo).AddMinutes(1),
            verdict, "Resumo.", new ReviewCounts(1, 1, findings.Count, findings.Count, 0, 0, new Dictionary<string, int>()), [], findings, [], [], [], [], [],
            Origin: key is null ? null : Origin(key)));
        return id;
    }

    private ProjectRisk? Pending(ManagementService service) =>
        service.Risks(_h.ProjectId).Risks.SingleOrDefault(risk => risk.Id == DeliveryPendingRule.Id);

    private ManagementService Screen() => new(_h.Workspace, _h.Hub, _h.Clock, reviews: _store);

    private ManagementService ForIde() => new(_h.Workspace, _h.Hub, _h.Clock, null, link => link.Policy.Ide != IdeLevel.None, _store,
        link => link.Policy.Ide >= IdeLevel.Items);

    private void Policy(IdeLevel level) => _h.Hub.Projects.Configure(_h.ProjectId, _integration.Id, null, null, level);

    [Fact]
    public async Task Dispara_quando_a_ultima_revisao_do_item_tem_bloqueio_aberto_e_conta_so_fatos()
    {
        await Seed("A-1");
        var review = Save("A-1", 2, "f-1", "f-2");

        var risk = Pending(Screen());

        Assert.NotNull(risk);
        Assert.Equal(("Entrega com pendência", RiskSeverity.Medium, RiskRules.Origin), (risk.Title, risk.Severity, risk.Origin));
        Assert.Equal("1 item com a última revisão da Qualidade ainda com bloqueio aberto e sem a entrega aprovada.", risk.Evidence[0]);
        Assert.Equal($"Revisão {review} do item A-1: 2 bloqueios abertos, sem decisão sobre a entrega; feita em {Ago(2):yyyy-MM-dd}.", risk.Evidence[1]);
        Assert.Equal(new RiskItem(DataKinds.Issues, "A-1", Title), Assert.Single(risk.Items));
        Assert.Contains("tela Qualidade", risk.Recommendation);
        Assert.Contains(DeliveryPendingRule.Id, Screen().Risks(_h.ProjectId).RulesEvaluated);
    }

    [Fact]
    public async Task Sem_bloqueios_nao_ha_risco_nem_com_achado_que_so_pede_conferencia()
    {
        await Seed("A-1", "A-2");
        Save("A-1", 2);
        SaveAs("A-2", 2, RuleModes.Warning, "f-3");

        Assert.Null(Pending(Screen()));
    }

    [Fact]
    public async Task Some_quando_o_bloqueio_e_resolvido_e_a_assinatura_mantem_o_risco_fora()
    {
        await Seed("A-1");
        var review = Save("A-1", 2, "f-1");
        Assert.NotNull(Pending(Screen()));

        _decisions.DecideFinding(_h.ProjectId, review, "f-1", FindingDecisions.FalsePositive, "exemplo de documentação, não é segredo");
        Assert.Null(Pending(Screen()));

        _decisions.DecideDelivery(_h.ProjectId, review, DeliveryDecisions.Approved, "conferi tudo e pode seguir");
        // Uma decisão posterior reabre o achado, mas a entrega já foi assinada por uma pessoa.
        _decisions.DecideFinding(_h.ProjectId, review, "f-1", FindingDecisions.Confirmed, null);
        Assert.Equal(1, _decisions.View(_h.ProjectId, _store.Find(_h.ProjectId, review)!).Status.OpenBlocking);
        Assert.Null(Pending(Screen()));
    }

    [Fact]
    public async Task Entrega_recusada_com_bloqueio_aberto_continua_pendente_e_o_texto_diz_que_foi_recusada()
    {
        await Seed("A-1");
        var review = Save("A-1", 2, "f-1");
        _decisions.DecideDelivery(_h.ProjectId, review, DeliveryDecisions.Rejected, "ainda falta tirar o segredo");

        var risk = Pending(Screen());

        Assert.NotNull(risk);
        Assert.Contains("entrega recusada", risk.Evidence[1]);
    }

    [Fact]
    public async Task Revisao_mais_nova_limpa_encerra_a_pendencia_e_so_a_mais_recente_do_item_conta()
    {
        await Seed("A-1");
        var older = Save("A-1", 5, "f-1");
        Assert.NotNull(Pending(Screen()));

        var cleaner = Save("A-1", 1);
        Assert.Null(Pending(Screen()));

        var worse = Save("A-1", 0, "f-9");
        var risk = Pending(Screen());
        Assert.NotNull(risk);
        Assert.Single(risk.Items);
        Assert.Contains(risk.Evidence, line => line.Contains(worse));
        Assert.DoesNotContain(risk.Evidence, line => line.Contains(older) || line.Contains(cleaner));
    }

    [Fact]
    public async Task Cada_item_vale_uma_vez_e_cinco_itens_com_pendencia_sobem_a_gravidade()
    {
        var keys = Enumerable.Range(1, 5).Select(n => $"A-{n}").ToArray();
        await Seed(keys);
        foreach (var key in keys.Take(2)) Save(key, 3, $"f-{key}-1");
        Assert.Equal(RiskSeverity.Medium, Pending(Screen())!.Severity);
        // Uma segunda revisão antiga do mesmo item não duplica.
        Save(keys[0], 9, "f-velho");
        foreach (var key in keys.Skip(2)) Save(key, 3, $"f-{key}-1");

        var risk = Pending(Screen())!;

        Assert.Equal(RiskSeverity.High, risk.Severity);
        Assert.Equal(keys.Length, risk.Items.Count);
        Assert.StartsWith("5 itens com a última revisão", risk.Evidence[0]);
        Assert.Equal(1 + 5, risk.Evidence.Count);
    }

    [Fact]
    public async Task Revisao_sem_origem_nao_gera_risco_por_item()
    {
        await Seed("A-1");
        Save(null, 2, "f-1");

        Assert.Null(Pending(Screen()));
    }

    [Fact]
    public async Task Item_de_outra_fonte_ou_de_vinculo_removido_nao_conta()
    {
        await Seed("A-1");
        var review = Save("A-1", 2, "f-1");
        _store.Save(_store.Find(_h.ProjectId, review)! with { Origin = Origin("A-1") with { IntegrationId = "int-inexistente" } });

        Assert.Null(Pending(Screen()));
    }

    [Fact]
    public async Task A_evidencia_nao_traz_texto_de_codigo_nem_da_descricao_do_item()
    {
        await Seed("A-1");
        Save("A-1", 2, "f-1");

        var json = JsonSerializer.Serialize(Pending(Screen()));

        Assert.DoesNotContain(Excerpt, json);
        Assert.DoesNotContain(Description, json);
        Assert.DoesNotContain("Segredo no código", json);
        Assert.DoesNotContain("src/Total.cs", json);
    }

    [Fact]
    public async Task A_ide_so_recebe_a_chave_e_o_titulo_nos_niveis_que_a_politica_libera()
    {
        await Seed("A-1");
        Save("A-1", 2, "f-1");

        Policy(IdeLevel.Summary);
        var summary = Pending(ForIde())!;
        Assert.Empty(summary.Items);
        var summaryJson = JsonSerializer.Serialize(summary);
        Assert.DoesNotContain("A-1", summaryJson);
        Assert.DoesNotContain(Title, summaryJson);
        Assert.Contains("1 bloqueio aberto", summary.Evidence[1]);

        Policy(IdeLevel.Items);
        var items = Pending(ForIde())!;
        Assert.Equal(new RiskItem(DataKinds.Issues, "A-1", Title), Assert.Single(items.Items));
        Assert.Contains("do item A-1", items.Evidence[1]);

        Policy(IdeLevel.Full);
        Assert.Single(Pending(ForIde())!.Items);

        // Fonte fechada para a IDE não existe para ela; a tela continua vendo.
        Policy(IdeLevel.None);
        Assert.Null(Pending(ForIde()));
        Assert.NotNull(Pending(Screen()));

        // A tela da pessoa vê a chave mesmo com a política mais restrita.
        Policy(IdeLevel.Summary);
        Assert.Single(Pending(Screen())!.Items);
    }

    [Fact]
    public async Task A_gestao_montada_pela_composicao_aplica_a_politica_da_ide_e_enxerga_as_revisoes()
    {
        await Seed("A-1");
        Save("A-1", 2, "f-1");
        using var composition = new EngineComposition(_h.DataDir, _h.Clock, _h.Audit, new SystemProcessRunner(), Mariliz.Application.Iac.IacDistributionPolicy.Unrestricted);
        Policy(IdeLevel.Summary);

        Assert.Empty(Pending(composition.Management(_h.Workspace, _h.Hub, forIde: true))!.Items);
        Assert.Single(Pending(composition.Management(_h.Workspace, _h.Hub))!.Items);
    }

    [Fact]
    public async Task Sem_revisoes_ou_sem_o_leitor_a_regra_nao_dispara_e_nao_e_listada_sem_o_leitor()
    {
        await Seed("A-1");

        Assert.Null(Pending(Screen()));
        Assert.Contains(DeliveryPendingRule.Id, Screen().Risks(_h.ProjectId).RulesEvaluated);

        Save("A-1", 2, "f-1");
        var without = new ManagementService(_h.Workspace, _h.Hub, _h.Clock).Risks(_h.ProjectId);
        Assert.DoesNotContain(without.Risks, risk => risk.Id == DeliveryPendingRule.Id);
        Assert.DoesNotContain(DeliveryPendingRule.Id, without.RulesEvaluated);
    }

    [Fact]
    public async Task Ler_os_riscos_nao_grava_revisao_nem_decisao()
    {
        await Seed("A-1");
        var review = Save("A-1", 2, "f-1");
        var folder = Path.Combine(_h.DataDir, "projects", _h.ProjectId, "reviews");
        string Snapshot() => string.Join('|', Directory.EnumerateFiles(folder).Order().Select(file => $"{Path.GetFileName(file)}:{File.GetLastWriteTimeUtc(file).Ticks}:{new FileInfo(file).Length}"));
        var before = Snapshot();

        Screen().Risks(_h.ProjectId);
        ForIde().Risks(_h.ProjectId);

        Assert.Equal(before, Snapshot());
        Assert.False(File.Exists(Path.Combine(folder, "decisions.json")));
        Assert.NotNull(_store.Find(_h.ProjectId, review));
    }

    [Fact]
    public async Task O_historico_de_riscos_registra_a_pendencia_e_a_resolucao()
    {
        await Seed("A-1");
        var review = Save("A-1", 2, "f-1");
        var service = new ManagementService(_h.Workspace, _h.Hub, _h.Clock, new FileRiskHistoryStore(_h.DataDir), reviews: _store);

        Assert.True(service.CaptureRisks(_h.ProjectId));
        Assert.True(Assert.Single(service.RiskHistory(_h.ProjectId).Trails).Active);

        _decisions.DecideFinding(_h.ProjectId, review, "f-1", FindingDecisions.FalsePositive, "exemplo de documentação, não é segredo");
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddHours(1);
        Assert.True(service.CaptureRisks(_h.ProjectId));

        var trail = Assert.Single(service.RiskHistory(_h.ProjectId).Trails);
        Assert.Equal((DeliveryPendingRule.Id, false), (trail.Id, trail.Active));
    }
}
