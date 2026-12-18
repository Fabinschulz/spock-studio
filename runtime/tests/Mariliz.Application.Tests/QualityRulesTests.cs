using Mariliz.Application.Harness;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class QualityRuleModelTests
{
    [Fact]
    public void Toda_regra_do_motor_esta_no_modelo_canonico_sem_mudar_gravidade_confianca_nem_juiz()
    {
        Assert.Equal(ReviewRules.All.Select(rule => rule.Id), RuleCatalog.Canonical.Select(rule => rule.Id));
        Assert.All(ReviewRules.All, rule =>
        {
            var canonical = RuleCatalog.Find(rule.Id)!;
            Assert.Equal((rule.Severity, rule.Confidence, rule.Judge, rule.Category, rule.Title), (canonical.Severity, canonical.Confidence, canonical.Judge, canonical.Category, canonical.Title));
            Assert.Equal(RuleScopes.Engine, canonical.Scope);
        });
    }

    [Fact]
    public void O_modo_padrao_de_cada_regra_e_o_que_o_veredito_ja_faz_hoje()
    {
        Assert.All(RuleCatalog.Canonical, rule =>
        {
            Assert.Equal(ReviewJudges.IsBlocking(rule.Severity, rule.Confidence), rule.Mode == RuleModes.Blocking);
            Assert.Equal(rule.Severity == QualitySeverities.Informational && rule.Mode != RuleModes.Blocking, rule.Mode == RuleModes.Informative);
            Assert.Contains(rule.Mode, RuleModes.All);
            Assert.Contains(rule.Severity, QualitySeverities.All);
        });
        Assert.Equal(RuleModes.Informative, RuleCatalog.Find(ReviewRules.HarnessFileChanged)!.Mode);
        Assert.Equal(RuleModes.Warning, RuleCatalog.Find(ReviewRules.AsyncVoid)!.Mode);
        Assert.Equal(RuleModes.Blocking, RuleCatalog.Find(ReviewRules.GateFailed)!.Mode);
    }

    [Fact]
    public void O_piso_sao_as_regras_que_o_motor_prova_sozinho_e_que_bloqueiam()
    {
        var mandatory = RuleCatalog.Canonical.Where(rule => rule.Mandatory).Select(rule => rule.Id).Order().ToList();

        Assert.Equal(new[] { ReviewRules.SecretProvider, ReviewRules.SensitiveFile, ReviewRules.ConflictMarker, ReviewRules.GeneratedArtifact }.Order(), mandatory);
        Assert.All(RuleCatalog.Canonical.Where(rule => rule.Mandatory), rule =>
        {
            Assert.Equal(RuleModes.Blocking, rule.Mode);
            Assert.Equal(RuleValidations.Deterministic, rule.Validation);
        });
        // A verificação do projeto também bloqueia, mas depende do comando da pessoa, então não é piso.
        Assert.False(RuleCatalog.Find(ReviewRules.GateFailed)!.Mandatory);
    }

    [Fact]
    public void O_tipo_de_validacao_vem_do_juiz_que_decide_a_regra()
    {
        Assert.Equal(RuleValidations.Analysis, RuleCatalog.Find(ReviewRules.Architecture)!.Validation);
        Assert.Equal(RuleValidations.Execution, RuleCatalog.Find(ReviewRules.GateFailed)!.Validation);
        Assert.Equal(RuleValidations.Model, RuleCatalog.Find(ReviewRules.ModelFinding)!.Validation);
        Assert.Equal(RuleValidations.ExternalSource, RuleCatalog.Find(ReviewRules.VulnerableDependency)!.Validation);
        Assert.Equal(RuleValidations.Deterministic, RuleCatalog.Find(ReviewRules.EmptyCatch)!.Validation);
    }
}

public class ProjectRuleReaderTests
{
    [Fact]
    public void Le_os_ajustes_da_secao_rules_e_ignora_o_resto_da_declaracao()
    {
        const string yaml = "schema: 1\nproject:\n  name: x\ncomponents:\n  exclude: []\nrules:\n  - id: QR-REL-002\n    severity: High\n    mode: Blocking\n  - id: QR-REL-001\n    mode: informative\n";

        var read = ProjectRuleReader.Parse(yaml);

        Assert.Empty(read.Issues);
        Assert.Equal([new RuleDeclaration("QR-REL-002", "high", "blocking"), new RuleDeclaration("QR-REL-001", null, "informative")], read.Declared);
    }

    [Theory]
    [InlineData("schema: 1\n")]
    [InlineData("schema: 1\nrules:\n")]
    [InlineData("")]
    public void Sem_a_secao_ou_vazia_nao_ha_nada_a_dizer(string yaml) => Assert.True(ProjectRuleReader.Parse(yaml).IsEmpty);

    [Fact]
    public void Item_sem_id_e_aviso_e_o_resto_continua_valendo()
    {
        var read = ProjectRuleReader.Parse("rules:\n  - severity: low\n  - id: QR-REL-002\n    mode: warning\n");

        Assert.Equal("QR-REL-002", Assert.Single(read.Declared).Id);
        Assert.Equal(RuleIssueCodes.MissingId, Assert.Single(read.Issues).Code);
    }

    [Theory]
    [InlineData("rules: texto solto\n")]
    [InlineData("rules:\n  - isto\n  - aquilo\n")]
    [InlineData("rules: [\n")]
    public void Secao_malformada_vira_aviso_e_nunca_derruba_a_leitura(string yaml)
    {
        var read = ProjectRuleReader.Parse(yaml);

        Assert.Empty(read.Declared);
        Assert.Equal(RuleIssueCodes.SectionInvalid, Assert.Single(read.Issues).Code);
    }

    [Fact]
    public void A_secao_rules_nao_atrapalha_a_leitura_da_declaracao_nem_a_edicao_do_components_exclude()
    {
        const string yaml = "schema: 1\nproject:\n  name: x\nimplementationModel: mariliz\naiEnvironment: claude-code\ncomponents:\n  exclude: []\nevals:\n  required: []\nrules:\n  - id: QR-REL-002\n    mode: warning\n";

        var edited = DeclarationEditor.WithExcluded(yaml, ["agent-reviewer"]);

        Assert.NotNull(edited);
        Assert.Contains("rules:", edited, StringComparison.Ordinal);
        Assert.Contains("- id: QR-REL-002", edited, StringComparison.Ordinal);
        Assert.Contains("agent-reviewer", edited, StringComparison.Ordinal);
        Assert.Equal("QR-REL-002", Assert.Single(ProjectRuleReader.Parse(edited!).Declared).Id);
    }
}

public class RuleResolverTests
{
    private static RuleResolution Resolve(params RuleDeclaration[] declared) =>
        RuleResolver.Resolve(RuleCatalog.Canonical, new ProjectRuleDeclarations(declared, []));

    private static ResolvedRule Of(RuleResolution resolution, string id) => resolution.Rules.Single(rule => rule.Rule.Id == id);

    [Fact]
    public void Sem_declaracao_todas_valem_como_o_motor_define()
    {
        var resolution = Resolve();

        Assert.Empty(resolution.Issues);
        Assert.Equal(0, resolution.Adjusted);
        Assert.All(resolution.Rules, rule => Assert.Equal((rule.Rule.Severity, rule.Rule.Mode, RuleSources.Engine), (rule.Severity, rule.Mode, rule.Source)));
    }

    [Fact]
    public void O_projeto_endurece_qualquer_regra_e_ajusta_as_que_nao_sao_obrigatorias()
    {
        var resolution = Resolve(
            new RuleDeclaration(ReviewRules.AsyncVoid, "high", "blocking"),
            new RuleDeclaration(ReviewRules.EmptyCatch, "low", "informative"),
            new RuleDeclaration(ReviewRules.SecretGeneric, null, "blocking"));

        Assert.Empty(resolution.Issues);
        Assert.Equal(("high", "blocking", RuleSources.Project), (Of(resolution, ReviewRules.AsyncVoid).Severity, Of(resolution, ReviewRules.AsyncVoid).Mode, Of(resolution, ReviewRules.AsyncVoid).Source));
        Assert.Equal(("low", "informative"), (Of(resolution, ReviewRules.EmptyCatch).Severity, Of(resolution, ReviewRules.EmptyCatch).Mode));
        Assert.Equal(("high", "blocking"), (Of(resolution, ReviewRules.SecretGeneric).Severity, Of(resolution, ReviewRules.SecretGeneric).Mode));
        Assert.Equal(3, resolution.Adjusted);
    }

    [Fact]
    public void Guarda_o_que_o_projeto_mudou_de_verdade_e_o_modo_acompanha_a_gravidade_declarada()
    {
        var resolution = Resolve(
            new RuleDeclaration(ReviewRules.EmptyCatch, "low", null),
            new RuleDeclaration(ReviewRules.AsyncVoid, "medium", "warning"),
            new RuleDeclaration(ReviewRules.SecretGeneric, "high", null));

        var emptyCatch = Of(resolution, ReviewRules.EmptyCatch);
        Assert.Equal(("low", null), (emptyCatch.SeverityOverride, emptyCatch.ModeOverride));
        Assert.Equal(RuleSources.Project, emptyCatch.Source);
        // O que repete o padrão do motor não é ajuste.
        Assert.Equal(RuleSources.Engine, Of(resolution, ReviewRules.AsyncVoid).Source);
        Assert.Null(Of(resolution, ReviewRules.AsyncVoid).SeverityOverride);
        // Heurística com gravidade alta continua sendo aviso: o modo vem da gravidade e da confiança.
        Assert.Equal(("high", "warning"), (Of(resolution, ReviewRules.SecretGeneric).Severity, Of(resolution, ReviewRules.SecretGeneric).Mode));
    }

    [Fact]
    public void Regra_obrigatoria_nao_se_afrouxa_mas_se_endurece()
    {
        var resolution = Resolve(
            new RuleDeclaration(ReviewRules.SensitiveFile, "low", "informative"),
            new RuleDeclaration(ReviewRules.ConflictMarker, "critical", "warning"));

        Assert.Equal(["QR-SEC-003", "QR-SEC-003", "QR-BUG-001"], resolution.Issues.Select(issue => issue.RuleId));
        Assert.All(resolution.Issues, issue => Assert.Equal(RuleIssueCodes.MandatoryWeakened, issue.Code));
        var file = Of(resolution, ReviewRules.SensitiveFile);
        Assert.Equal((RuleSources.Engine, "high", "blocking"), (file.Source, file.Severity, file.Mode));
        // O que endurece vale, mesmo na mesma entrada em que o outro campo foi recusado.
        var marker = Of(resolution, ReviewRules.ConflictMarker);
        Assert.Equal((RuleSources.Project, "critical", "blocking"), (marker.Source, marker.Severity, marker.Mode));
    }

    [Fact]
    public void Regra_desconhecida_valor_invalido_e_repeticao_sao_avisos_e_nunca_valem()
    {
        var resolution = Resolve(
            new RuleDeclaration("QR-NAO-EXISTE", "high", null),
            new RuleDeclaration(ReviewRules.AsyncVoid, "gravissima", "talvez"),
            new RuleDeclaration(ReviewRules.EmptyCatch, "high", null),
            new RuleDeclaration(ReviewRules.EmptyCatch, "low", null));

        Assert.Equal([RuleIssueCodes.UnknownRule, RuleIssueCodes.InvalidSeverity, RuleIssueCodes.InvalidMode, RuleIssueCodes.Duplicate], resolution.Issues.Select(issue => issue.Code));
        Assert.Equal(RuleSources.Engine, Of(resolution, ReviewRules.AsyncVoid).Source);
        Assert.Equal("high", Of(resolution, ReviewRules.EmptyCatch).Severity);
    }

    [Fact]
    public void Os_avisos_da_leitura_seguem_junto_dos_da_resolucao()
    {
        var read = new ProjectRuleDeclarations([], [new RuleIssue("", RuleIssueCodes.MissingId, "sem id")]);

        Assert.Equal(RuleIssueCodes.MissingId, Assert.Single(RuleResolver.Resolve(RuleCatalog.Canonical, read).Issues).Code);
    }
}

public sealed class RuleDeclarationReviewTests : IDisposable
{
    private static readonly string FakeToken = "ghp_" + new string('q', 36);

    private readonly List<TempProject> _projects = [];

    public void Dispose()
    {
        foreach (var project in _projects) project.Dispose();
    }

    // Cada chamada monta o seu repositório: a mesma alteração, com e sem declaração, para comparar.
    private async Task<(ReviewView View, ReviewRecord Review)> Review(string? declaration, string source = "class B\n{\n    async void Go() { }\n}\n")
    {
        var project = new TempProject();
        _projects.Add(project);
        var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        project.Write("src/a.cs", "class A\n{\n}\n");
        if (declaration is not null) project.Write("spock.yaml", declaration);
        project.Git("init", "-b", "main");
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        var id = engine.Workspace.Authorize(project.Root).Project!.ProjectId;
        project.Write("src/b.cs", source);
        var files = new TestFilesFactory();
        var store = new FileReviewStore(project.DataDir);
        var service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), store, new FakeClock(), files, new MemoryAudit());
        var review = await service.ReviewWorkingTreeAsync(id, CancellationToken.None);
        return (new ReviewDecisionService(engine.Workspace, store, new FakeClock(), new MemoryAudit()).View(id, review), review);
    }

    private static string Rules(params string[] items) => "schema: 1\nproject:\n  name: x\nrules:\n" + string.Concat(items.Select(item => item + "\n"));

    [Fact]
    public async Task Sem_a_secao_rules_nada_muda_e_todo_achado_novo_traz_o_modo_padrao()
    {
        var (view, review) = await Review(null);

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.AsyncVoid);
        Assert.Equal((RuleModes.Warning, "medium", FindingConfidences.Heuristic), (finding.Mode, finding.Severity, finding.Confidence));
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Verdict);
        Assert.DoesNotContain(review.Limitations, text => text.Contains("rules:", StringComparison.Ordinal));
        Assert.Equal((0, 1), (view.Status.OpenBlocking, view.Status.OpenNeedsCheck));
    }

    [Fact]
    public async Task O_projeto_pode_pedir_que_uma_regra_heuristica_bloqueie_e_o_relatorio_diz_que_foi_escolha_dele()
    {
        var (view, review) = await Review(Rules("  - id: QR-REL-002", "    mode: blocking"));

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.AsyncVoid);
        Assert.Equal((RuleModes.Blocking, FindingConfidences.Heuristic), (finding.Mode, finding.Confidence));
        Assert.Equal(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Contains("1 achado que bloqueia por regra do projeto", review.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("confirmado e grave", review.Summary, StringComparison.Ordinal);
        Assert.Contains(review.Judges, judge => judge.Id == JudgeIds.CodeQuality && judge.Verdict == ReviewVerdicts.Rejected);
        Assert.Contains(review.Limitations, text => text.Contains("os ajustes valem neste relatório", StringComparison.Ordinal) && text.Contains("QR-REL-002 (modo blocking)", StringComparison.Ordinal));
        Assert.Contains(review.NextActions, action => action.StartsWith("Corrija antes de seguir", StringComparison.Ordinal));
        // Bloqueia também na decisão da pessoa: a entrega só abre depois de corrigir, descartar ou aceitar o risco.
        Assert.Equal((1, 0, false), (view.Status.OpenBlocking, view.Status.OpenNeedsCheck, view.Status.ReadyForDelivery));
    }

    [Fact]
    public async Task Modo_informativo_tira_o_achado_do_veredito_sem_apagar_o_achado()
    {
        var (view, review) = await Review(Rules("  - id: QR-REL-002", "    mode: informative"));

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.AsyncVoid);
        Assert.Equal(RuleModes.Informative, finding.Mode);
        Assert.Equal(ReviewVerdicts.Approved, review.Verdict);
        Assert.Equal((0, 0, 1), (review.Counts.Confirmed, review.Counts.NeedsCheck, review.Counts.Recommendations));
        Assert.Equal((0, 0), (view.Status.OpenBlocking, view.Status.OpenNeedsCheck));
    }

    [Fact]
    public async Task So_a_gravidade_muda_a_gravidade_e_o_modo_acompanha_com_a_confianca_do_achado()
    {
        var (_, review) = await Review(Rules("  - id: QR-REL-002", "    severity: critical"));

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.AsyncVoid);
        // Heurística nunca vira "provada" por declaração: a gravidade sobe, e o achado segue para conferir, sem bloquear.
        Assert.Equal(("critical", FindingConfidences.Heuristic, RuleModes.Warning), (finding.Severity, finding.Confidence, finding.Mode));
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Verdict);
    }

    [Fact]
    public async Task O_piso_nao_se_afrouxa_o_segredo_de_provedor_continua_bloqueando_e_o_aviso_explica()
    {
        var (_, review) = await Review(Rules("  - id: QR-SEC-001", "    severity: low", "    mode: informative"), "token = \"" + FakeToken + "\"\n");

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.SecretProvider);
        Assert.Equal((RuleModes.Blocking, "critical"), (finding.Mode, finding.Severity));
        Assert.Equal(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Contains(review.Limitations, text => text.Contains("QR-SEC-001 é uma regra obrigatória", StringComparison.Ordinal));
        Assert.Contains(review.Limitations, text => text.Contains("nenhum mudou o que o motor já define", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Ajuste_recusado_ou_regra_desconhecida_aparece_na_limitacao_e_o_resto_vale()
    {
        var (_, review) = await Review(Rules("  - id: QR-REL-002", "    mode: blocking", "  - id: QR-NAO-EXISTE", "    severity: high", "  - id: QR-REL-001", "    mode: talvez"));

        Assert.Equal(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Contains(review.Limitations, text => text.Contains("QR-NAO-EXISTE não existe", StringComparison.Ordinal));
        Assert.Contains(review.Limitations, text => text.Contains("O modo 'talvez' de QR-REL-001 não existe", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Secao_malformada_aparece_como_limitacao_e_a_revisao_segue_como_o_motor_define()
    {
        var (_, review) = await Review("schema: 1\nrules: texto solto\n");

        Assert.Contains(review.Limitations, text => text.Contains("não pôde ser lida", StringComparison.Ordinal));
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Verdict);
    }

    [Theory]
    [InlineData("schema: 1\nrules: texto solto\n", "não pôde ser lida")]
    [InlineData("schema: 1\nrules: [\n", "não pôde ser lida")]
    [InlineData("schema: 1\nrules:\n  - severity: low\n", "não tem id")]
    public async Task Sem_nenhum_ajuste_lido_a_limitacao_nao_diz_que_o_projeto_declara_ajustes(string declaration, string warning)
    {
        var (_, review) = await Review(declaration);

        Assert.Contains(review.Limitations, text => text.Contains(warning, StringComparison.Ordinal));
        Assert.DoesNotContain(review.Limitations, text => text.Contains("O projeto declara", StringComparison.Ordinal));
        Assert.DoesNotContain(review.Limitations, text => text.Contains("O projeto ajustou", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Revisao_gravada_antes_da_Q4_nao_tem_modo_e_vale_pela_regra_de_sempre()
    {
        var (_, review) = await Review(null, "class C\n{\n    void M() { try { } catch { } }\n}\n");

        var old = review.Findings.Select(finding => finding with { Mode = null }).ToList();

        Assert.All(old, finding => Assert.Equal(RuleCatalog.DefaultMode(finding.Severity, finding.Confidence), RuleCatalog.ModeOf(finding)));
        Assert.Contains(old, finding => finding.RuleId == ReviewRules.EmptyCatch && RuleCatalog.ModeOf(finding) == RuleModes.Warning);
    }
}