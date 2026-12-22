using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// D3: a IDE lê o estado da entrega que a Qualidade já apurou. Só leitura, e os critérios de aceite de uma revisão que partiu de um item
// só saem com a política do vínculo no nível Full.
public sealed class DeliveryCheckTests : IDisposable
{
    private const string Criterion = "O frete aparece antes do pagamento";
    private readonly IntegrationHarness _h = new();
    private readonly FileReviewStore _store;
    private readonly ReviewDecisionService _decisions;
    private int _sequence;

    public DeliveryCheckTests()
    {
        _store = new FileReviewStore(_h.DataDir);
        _decisions = new ReviewDecisionService(_h.Workspace, _store, _h.Clock, _h.Audit);
    }

    public void Dispose() => _h.Dispose();

    private Func<string, CancellationToken, Task<ChangeSet>>? _tree;

    private McpServer Server() => new("1.2.3", new DeliveryCheckTool(() => _h.Workspace, _ => _h.Hub, _store,
        workspace => new ReviewDecisionService(workspace, _store, _h.Clock, _h.Audit), _h.Project.Root, McpScope.For(_h.Project.Root), _h.Audit, _tree).Tools(), _h.Audit);

    private static JsonObject Call(McpServer server, JsonObject? arguments = null) =>
        McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = DeliveryCheckTool.Name, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();

    private JsonObject Call(string? review = null, string? item = null, string? project = null)
    {
        var arguments = new JsonObject();
        if (review is not null) arguments["review"] = review;
        if (item is not null) arguments["item"] = item;
        if (project is not null) arguments["project"] = project;
        return Call(Server(), arguments);
    }

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static string ErrorCode(JsonObject result) => result["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>();

    private static JsonNode Structured(JsonObject result)
    {
        var structured = result["structuredContent"]!;
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_delivery_check.output.schema.json"), structured), structured.ToJsonString());
        return structured;
    }

    private static List<string> Ids(JsonNode list) => list.AsArray().Select(node => node!["id"]!.GetValue<string>()).ToList();

    private static JudgeResult Judge(string id, string verdict, string reason = "ok", bool deterministic = true) =>
        new(id, id, verdict, reason, [], [], deterministic);

    private static List<JudgeResult> Judges(params JudgeResult[] overrides)
    {
        var all = new List<JudgeResult>
        {
            Judge(JudgeIds.Security, ReviewVerdicts.Approved), Judge(JudgeIds.Architecture, ReviewVerdicts.Approved),
            Judge(JudgeIds.CodeQuality, ReviewVerdicts.Approved), Judge(JudgeIds.Regression, ReviewVerdicts.Approved),
            Judge(JudgeIds.Requirements, ReviewVerdicts.NotRun, "Sem critérios."), Judge(JudgeIds.Dependency, ReviewVerdicts.NotRun, "Sem mapa."),
            Judge(JudgeIds.Model, ReviewVerdicts.NotRun, "Não pedida."), Judge(JudgeIds.Execution, ReviewVerdicts.NotRun, "Não pedida."),
            Judge(JudgeIds.Final, ReviewVerdicts.Approved)
        };
        foreach (var judge in overrides) all[all.FindIndex(item => item.Id == judge.Id)] = judge;
        return all;
    }

    private ReviewFinding Finding(string severity = QualitySeverities.High, string confidence = FindingConfidences.Confirmed, string rule = ReviewRules.SecretProvider,
        string path = "src/Pay.cs", int? line = 12, string? mode = null)
    {
        var id = "f-" + (++_sequence).ToString("x12");
        return new ReviewFinding(id, rule, "rev-000000000000", _h.ProjectId, path, line, line, true, FindingCategories.Security, severity, confidence,
            "Credencial na alteração", "Uma credencial de provedor entrou nas linhas alteradas.", new FindingEvidence("key = \"abc\"", EvidenceRelations.AddedLine, "diff", null, []),
            "Nenhuma credencial no código.", "Há uma credencial.", "Tire do código e use o cofre.", null, null, "engine", "detector", FindingStatuses.Open, _h.Clock.UtcNow, mode);
    }

    private ReviewRecord Save(string? id = null, string verdict = ReviewVerdicts.Approved, int minutesAgo = 10, IReadOnlyList<ReviewFinding>? findings = null,
        IReadOnlyList<JudgeResult>? judges = null, IReadOnlyList<RequirementCheck>? requirements = null, IReadOnlyList<GateResult>? gates = null,
        ReviewOrigin? origin = null, IReadOnlyList<string>? limitations = null, IReadOnlyList<ReviewFile>? files = null, ReviewImpact? impact = null)
    {
        var reviewId = id ?? "rev-" + (++_sequence).ToString("x12");
        var created = _h.Clock.UtcNow.AddMinutes(-minutesAgo);
        var list = (findings ?? []).Select(finding => finding with { ReviewId = reviewId }).ToList();
        var record = new ReviewRecord(ReviewContract.Version, reviewId, _h.ProjectId, ReviewModes.Branch, "feat/frete", "main", "feat/frete", "0123456789abcdef0123456789abcdef01234567",
            created, created.AddSeconds(20), verdict, "Resumo do motor.", new ReviewCounts(3, 2, list.Count, list.Count, 0, 0, new Dictionary<string, int> { ["high"] = list.Count }),
            files ?? [], list, judges ?? Judges(), [], [], limitations ?? ["Os detectores olham padrões nas linhas adicionadas."], [], null, requirements, gates, null, origin, Impact: impact);
        _store.Save(record);
        return record;
    }

    private static RequirementCheck Check(int index, string status, string? path = null, int? line = null, string? note = null) =>
        new(index, Criterion + " " + index, status, path, line, path is null ? null : "total += frete;", note);

    private static GateResult Gate(string id, string state, int? exit = null) =>
        new(id, "test", "dotnet", "dotnet test", ".", "detected", state, exit, 1200, state == GateStates.Passed ? "42 testes passaram." : "2 testes falharam.", "linha de log");

    private async Task<ProjectIntegration> Link(IdeLevel level)
    {
        var integration = await _h.LinkGitHubAsync();
        return _h.Hub.Projects.Configure(_h.ProjectId, integration.Id, null, null, level);
    }

    private ReviewOrigin Origin(ProjectIntegration integration, string key = "APP-123") =>
        new(integration.Provider, integration.Id, key, "Cobrar frete por região", "Story", $"https://acme.atlassian.net/browse/{key}", _h.Clock.UtcNow.AddDays(-1));

    private static readonly RequirementCheck[] Criteria =
        [Check(1, RequirementStatuses.Met, "src/Pay.cs", 7, "Atende"), Check(2, RequirementStatuses.NotMet, note: "Não achei " + Criterion), Check(3, RequirementStatuses.Unknown)];

    // Seleção

    [Fact]
    public void Sem_filtro_devolve_a_revisao_mais_recente_do_projeto()
    {
        Save("rev-00000000000a", minutesAgo: 60);
        Save("rev-00000000000b", minutesAgo: 5);

        var structured = Structured(Call());

        Assert.Equal("rev-00000000000b", structured["review"]!["id"]!.GetValue<string>());
        Assert.Equal("latest", structured["selection"]!.GetValue<string>());
    }

    [Fact]
    public void Pelo_id_da_revisao_devolve_essa_mesmo_sendo_mais_antiga_e_o_id_vale_sobre_o_item()
    {
        Save("rev-00000000000a", minutesAgo: 60);
        Save("rev-00000000000b", minutesAgo: 5);

        var structured = Structured(Call(review: "rev-00000000000a", item: "APP-1"));

        Assert.Equal("rev-00000000000a", structured["review"]!["id"]!.GetValue<string>());
        Assert.Equal("review", structured["selection"]!.GetValue<string>());
    }

    [Fact]
    public async Task Pelo_item_devolve_a_mais_recente_que_partiu_dele_sem_diferenciar_maiusculas_nem_cerquilha()
    {
        var integration = await Link(IdeLevel.Items);
        Save("rev-00000000000a", minutesAgo: 90, origin: Origin(integration, "45"));
        Save("rev-00000000000b", minutesAgo: 30, origin: Origin(integration, "45"));
        Save("rev-00000000000c", minutesAgo: 20, origin: Origin(integration, "APP-9"));
        Save("rev-00000000000d", minutesAgo: 1);

        var byHash = Structured(Call(item: "#45"));
        var byJira = Structured(Call(item: "app-9"));

        Assert.Equal(("rev-00000000000b", "item"), (byHash["review"]!["id"]!.GetValue<string>(), byHash["selection"]!.GetValue<string>()));
        Assert.Equal("rev-00000000000c", byJira["review"]!["id"]!.GetValue<string>());
        Assert.Equal("APP-9", byJira["origin"]!["key"]!.GetValue<string>());
    }

    [Fact]
    public void Projeto_sem_revisao_responde_com_clareza_e_nao_com_erro()
    {
        var result = Call();
        var structured = Structured(result);

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Equal(("none", "no_review"), (structured["selection"]!.GetValue<string>(), structured["deliveryState"]!.GetValue<string>()));
        Assert.Null(structured["review"]);
        Assert.Empty(structured["pending"]!.AsArray());
        Assert.Contains("Ainda não há revisão", TextOf(result));
        Assert.Contains("tela Qualidade", TextOf(result));
        Assert.Contains("nada foi apurado", structured["limitations"]![0]!.GetValue<string>());
    }

    [Fact]
    public async Task Revisao_ou_item_que_nao_existem_sao_ITEM_NOT_FOUND()
    {
        var integration = await Link(IdeLevel.Full);
        Save(origin: Origin(integration));

        Assert.Equal("ITEM_NOT_FOUND", ErrorCode(Call(review: "rev-0000000000ff")));
        Assert.Equal("ITEM_NOT_FOUND", ErrorCode(Call(item: "APP-999")));
        Assert.Contains("tela Qualidade", TextOf(Call(item: "APP-999")));
        Assert.Equal("INVALID_ARGUMENT", ErrorCode(Call(review: "../x")));
        Assert.Equal("INVALID_ARGUMENT", ErrorCode(Call(item: "#")));
    }

    // INT-06 (L8): a revisão que a IDE dispara não parte de item nenhum, então pedir `item` não pode terminar em ITEM_NOT_FOUND.
    [Fact]
    public async Task Item_sem_revisao_cai_na_mais_recente_sem_item_de_origem_e_diz_qual_foi_usada()
    {
        var integration = await Link(IdeLevel.Full);
        Save("rev-00000000000a", minutesAgo: 90, origin: Origin(integration, "APP-123"));
        Save("rev-00000000000b", minutesAgo: 30);
        Save("rev-00000000000c", minutesAgo: 5);

        var result = Call(item: "ABC-1");
        var structured = Structured(result);

        Assert.Equal("rev-00000000000c", structured["review"]!["id"]!.GetValue<string>());
        Assert.Equal("latest_unlinked", structured["selection"]!.GetValue<string>());
        var first = structured["limitations"]![0]!.GetValue<string>();
        Assert.Contains("ABC-1", first);
        Assert.Contains("rev-00000000000c", first);
        Assert.Contains("sem item de origem", first);
        Assert.Contains("ABC-1", TextOf(result));
    }

    [Fact]
    public async Task Item_que_casa_continua_valendo_sobre_a_revisao_sem_item()
    {
        var integration = await Link(IdeLevel.Full);
        Save("rev-00000000000a", minutesAgo: 90, origin: Origin(integration, "APP-123"));
        Save("rev-00000000000b", minutesAgo: 5);

        var structured = Structured(Call(item: "APP-123"));

        Assert.Equal("rev-00000000000a", structured["review"]!["id"]!.GetValue<string>());
        Assert.Equal("item", structured["selection"]!.GetValue<string>());
    }

    [Fact]
    public async Task Com_o_vinculo_fechado_item_e_item_inexistente_seguem_respondendo_igual_mesmo_com_revisao_sem_item()
    {
        var integration = await Link(IdeLevel.Summary);
        Save("rev-00000000000a", minutesAgo: 90, origin: Origin(integration, "APP-123"));
        Save("rev-00000000000b", minutesAgo: 5);

        var closed = Call(item: "APP-123");
        var missing = Call(item: "APP-999");

        Assert.Equal(TextOf(missing).Replace("APP-999", "X"), TextOf(closed).Replace("APP-123", "X"));
        Assert.Equal("rev-00000000000b", Structured(closed)["review"]!["id"]!.GetValue<string>());
    }

    // INT-06 (L7): a revisão é um retrato; a conferência diz se a pasta de trabalho de agora ainda é a que ela leu.

    private static ChangeSet Tree(string commit, params (string Path, string Added)[] files) => new(ReviewModes.WorkingTree, "feat/frete", commit, null, null,
        [.. files.Select(file => new ChangedFile(file.Path, null, FileStatuses.Modified, 1, 0,
            [new DiffHunk(1, null, [new DiffLine('+', null, 1, file.Added)])], null))], [], 0, false, [], "git version 2.45");

    private ReviewRecord SaveWorkingTree(ChangeSet reviewed, int minutesAgo = 10)
    {
        var record = Save(minutesAgo: minutesAgo) with { Mode = ReviewModes.WorkingTree, TreeId = TreeIdentity.Of(reviewed) };
        _store.Save(record);
        return record;
    }

    private static string FreshnessState(JsonNode structured) => structured["freshness"]!["state"]!.GetValue<string>();

    [Fact]
    public void Arvore_igual_a_da_revisao_e_fresca()
    {
        var reviewed = Tree("aaaa", ("src/Pay.cs", "total += frete;"));
        SaveWorkingTree(reviewed);
        _tree = (_, _) => Task.FromResult(Tree("aaaa", ("src/Pay.cs", "total += frete;")));

        var result = Call();
        var structured = Structured(result);

        Assert.Equal("fresh", FreshnessState(structured));
        Assert.Equal(structured["freshness"]!["reviewedTree"]!.GetValue<string>(), structured["freshness"]!["currentTree"]!.GetValue<string>());
        Assert.Contains("mesma que a revisão leu", TextOf(result));
    }

    [Fact]
    public void Editar_depois_da_revisao_faz_a_conferencia_dizer_que_esta_velha_e_o_que_fazer()
    {
        SaveWorkingTree(Tree("aaaa", ("src/Pay.cs", "total += frete;")));
        _tree = (_, _) => Task.FromResult(Tree("aaaa", ("src/Pay.cs", "total += frete * 2;")));

        var result = Call();
        var structured = Structured(result);

        Assert.Equal("stale", FreshnessState(structured));
        Assert.NotEqual(structured["freshness"]!["reviewedTree"]!.GetValue<string>(), structured["freshness"]!["currentTree"]!.GetValue<string>());
        Assert.Contains("spock_review_changes", structured["freshness"]!["message"]!.GetValue<string>());
        Assert.Contains("mudou depois desta revisão", TextOf(result));
    }

    [Theory]
    [InlineData("commit")]
    [InlineData("arquivo novo")]
    public void Commit_novo_ou_arquivo_novo_tambem_deixam_a_revisao_velha(string kind)
    {
        SaveWorkingTree(Tree("aaaa", ("src/Pay.cs", "total += frete;")));
        _tree = (_, _) => Task.FromResult(kind == "commit"
            ? Tree("bbbb", ("src/Pay.cs", "total += frete;"))
            : Tree("aaaa", ("src/Pay.cs", "total += frete;"), ("src/Novo.cs", "x();")));

        Assert.Equal("stale", FreshnessState(Structured(Call())));
    }

    [Fact]
    public void Revisao_sem_identidade_da_arvore_fica_desconhecida_e_nunca_fresca()
    {
        var record = Save() with { Mode = ReviewModes.WorkingTree, TreeId = null };
        _store.Save(record);
        _tree = (_, _) => Task.FromResult(Tree("aaaa"));

        var structured = Structured(Call());

        Assert.Equal("unknown", FreshnessState(structured));
        Assert.Null(structured["freshness"]!["reviewedTree"]);
        Assert.Contains("spock_review_changes", structured["freshness"]!["message"]!.GetValue<string>());
    }

    [Fact]
    public void Git_que_falha_deixa_desconhecida_com_o_motivo_e_sem_derrubar_a_conferencia()
    {
        SaveWorkingTree(Tree("aaaa", ("src/Pay.cs", "total += frete;")));
        _tree = (_, _) => throw new Mariliz.Application.Execution.EngineException("GIT_FAILED", "O git não respondeu.");

        var result = Call();
        var structured = Structured(result);

        Assert.Equal("unknown", FreshnessState(structured));
        Assert.Contains("O git não respondeu.", structured["freshness"]!["message"]!.GetValue<string>());
        Assert.Contains("Estado da entrega", TextOf(result));
    }

    [Fact]
    public void Sem_leitor_de_git_ou_com_revisao_de_ramo_a_freshness_diz_por_que_nao_compara()
    {
        SaveWorkingTree(Tree("aaaa"));
        Assert.Equal("unknown", FreshnessState(Structured(Call())));

        Save("rev-0000000000bb", minutesAgo: 1);
        _tree = (_, _) => throw new InvalidOperationException("não devia ler o git para revisão de ramo");

        Assert.Equal("not_applicable", FreshnessState(Structured(Call())));
    }

    [Fact]
    public void A_identidade_da_arvore_nao_guarda_texto_de_codigo_nem_caminho_absoluto()
    {
        var id = TreeIdentity.Of(Tree("aaaa", ("src/Pay.cs", "var chave = \"segredo-de-teste\";")));

        Assert.Matches("^tree-[0-9a-f]{16}$", id);
        Assert.DoesNotContain("segredo", id);
        Assert.Equal(id, TreeIdentity.Of(Tree("aaaa", ("src/Pay.cs", "var chave = \"segredo-de-teste\";"))));
    }

    // Conteúdo

    [Fact]
    public void Revisao_aprovada_sem_pendencia_diz_o_que_foi_conferido_e_o_que_nao_foi()
    {
        Save(limitations: ["Os detectores olham padrões nas linhas adicionadas.", "Nenhum comando do projeto foi executado."],
            files: [new ReviewFile("logo.png", null, FileStatuses.Added, 0, 0, false, SkipReasons.Binary), new ReviewFile("src/A.cs", null, FileStatuses.Modified, 3, 1, true, null)]);

        var result = Call();
        var structured = Structured(result);

        Assert.Empty(structured["pending"]!.AsArray());
        Assert.Equal([JudgeIds.Security, JudgeIds.Architecture, JudgeIds.CodeQuality, JudgeIds.Regression], Ids(structured["verified"]!));
        var unverifiable = Ids(structured["unverifiable"]!);
        Assert.Equal([JudgeIds.Requirements, JudgeIds.Dependency, JudgeIds.Model, JudgeIds.Execution, "conformance", "conformance-notice", "project-harness", "project-harness-notice", "files-skipped", "limit-1", "limit-2"], unverifiable);
        Assert.Contains("1 binário(s)", structured["unverifiable"]![8]!["detail"]!.GetValue<string>());
        Assert.Equal("pending_signature", structured["deliveryState"]!.GetValue<string>());
        Assert.Contains("não a trate como aprovada", TextOf(result));
    }

    [Fact]
    public void Pendencias_juntam_achado_bloqueante_verificacao_criterio_e_juiz_com_a_evidencia_que_falta()
    {
        var blocking = Finding();
        var warning = Finding(QualitySeverities.Medium, FindingConfidences.Heuristic, rule: ReviewRules.SecretGeneric);
        var gateFinding = Finding(rule: ReviewRules.GateFailed, path: ".");
        var judges = Judges(Judge(JudgeIds.Security, ReviewVerdicts.Rejected, "1 problema confirmado e grave contra os critérios."),
            Judge(JudgeIds.CodeQuality, ReviewVerdicts.Inconclusive, "A alteração não foi lida inteira."),
            Judge(JudgeIds.Architecture, ReviewVerdicts.NotRun, "Não roda na revisão de commit."),
            Judge(JudgeIds.Execution, ReviewVerdicts.Rejected, "1 verificação(ões) falharam."),
            Judge(JudgeIds.Final, ReviewVerdicts.Rejected));
        Save(verdict: ReviewVerdicts.Rejected, findings: [blocking, warning, gateFinding], judges: judges, requirements: Criteria,
            gates: [Gate("gate-build", GateStates.Passed, 0), Gate("gate-test", GateStates.Failed, 1), Gate("gate-lint", GateStates.NotRun)]);

        var result = Call();
        var structured = Structured(result);
        var pending = structured["pending"]!;

        // Achado bloqueante primeiro; o achado da verificação não se repete: a própria verificação já o conta.
        Assert.Equal([blocking.Id, "gate-test", "gate-lint", "req-2", JudgeIds.Security, JudgeIds.Architecture, JudgeIds.CodeQuality, JudgeIds.Execution], Ids(pending));
        Assert.Equal(("src/Pay.cs", 12), (pending[0]!["path"]!.GetValue<string>(), pending[0]!["line"]!.GetValue<int>()));
        Assert.Equal("finding", pending[0]!["kind"]!.GetValue<string>());
        Assert.Contains("Evidência que falta", pending[3]!["detail"]!.GetValue<string>());
        Assert.Contains("falhou", pending[1]!["title"]!.GetValue<string>());
        Assert.Contains("não rodou", pending[2]!["title"]!.GetValue<string>());
        Assert.Contains("Inconclusivo", pending[6]!["detail"]!.GetValue<string>());

        Assert.Equal(["gate-build", "req-1"], Ids(structured["verified"]!).Where(id => id is "gate-build" or "req-1").Order().ToList());
        var req1 = structured["verified"]!.AsArray().Single(entry => entry!["id"]!.GetValue<string>() == "req-1")!;
        Assert.Equal(("src/Pay.cs", 7), (req1["path"]!.GetValue<string>(), req1["line"]!.GetValue<int>()));
        Assert.Contains("src/Pay.cs:7", req1["detail"]!.GetValue<string>());

        var unverifiable = structured["unverifiable"]!;
        Assert.Contains("req-3", Ids(unverifiable));
        Assert.Contains(JudgeIds.Model, Ids(unverifiable));
        Assert.DoesNotContain(JudgeIds.Execution, Ids(unverifiable));
        // O achado da verificação segue contando como bloqueio aberto, mesmo sem repetir na lista.
        Assert.Equal(2, structured["status"]!["openBlocking"]!.GetValue<int>());
        Assert.Equal("blocked", structured["deliveryState"]!.GetValue<string>());
        Assert.Contains("BLOQUEADA", TextOf(result));
        Assert.Equal(pending.AsArray().Count, structured["totals"]!["pending"]!.GetValue<int>());
    }

    [Fact]
    public void Criterio_marcado_como_atendido_sem_linha_de_evidencia_vira_pendencia_e_o_juiz_de_modelo_nao_e_prova()
    {
        Save(requirements: [Check(1, RequirementStatuses.Met), Check(2, RequirementStatuses.Partial, "src/Pay.cs", 9)],
            judges: Judges(Judge(JudgeIds.Model, ReviewVerdicts.ApprovedWithWarnings, "1 hipótese do modelo.", deterministic: false)));

        var structured = Structured(Call());

        Assert.Equal(["req-1", "req-2"], Ids(structured["pending"]!));
        Assert.Contains("sem linha do diff", structured["pending"]![0]!["detail"]!.GetValue<string>());
        Assert.Contains("em parte", structured["pending"]![1]!["detail"]!.GetValue<string>());
        var model = structured["verified"]!.AsArray().Single(entry => entry!["id"]!.GetValue<string>() == JudgeIds.Model)!;
        Assert.Contains("opinião de modelo, não prova", model["detail"]!.GetValue<string>());
    }

    [Fact]
    public void Revisao_inconclusiva_sem_achado_aberto_tambem_esta_bloqueada_e_o_juiz_final_aparece_nas_pendencias()
    {
        Save(verdict: ReviewVerdicts.Inconclusive, judges: Judges(Judge(JudgeIds.Final, ReviewVerdicts.Inconclusive, "A alteração é grande demais.")));

        var result = Call();
        var structured = Structured(result);

        Assert.Equal("blocked", structured["deliveryState"]!.GetValue<string>());
        Assert.False(structured["status"]!["readyForDelivery"]!.GetValue<bool>());
        Assert.Equal([JudgeIds.Final], Ids(structured["pending"]!));
        Assert.Contains("não concluiu", TextOf(result));
    }

    // Decisões

    [Fact]
    public void Decisoes_da_pessoa_tiram_o_achado_das_pendencias_e_a_assinatura_aparece_com_justificativa_e_hora()
    {
        var blocking = Finding();
        var review = Save(verdict: ReviewVerdicts.Rejected, findings: [blocking]);
        Assert.Equal("blocked", Structured(Call())["deliveryState"]!.GetValue<string>());

        _h.Clock.UtcNow = _h.Clock.UtcNow.AddMinutes(1);
        _decisions.DecideFinding(_h.ProjectId, review.Id, blocking.Id, FindingDecisions.FalsePositive, "É um valor de exemplo da documentação.");
        var open = Structured(Call());

        Assert.Empty(open["pending"]!.AsArray().Where(entry => entry!["kind"]!.GetValue<string>() == "finding"));
        Assert.Equal(1, open["decisions"]!["findingsTotal"]!.GetValue<int>());
        var decision = open["decisions"]!["findings"]![0]!;
        Assert.Equal((blocking.Id, "dismissed_false_positive", "É um valor de exemplo da documentação."),
            (decision["findingId"]!.GetValue<string>(), decision["decision"]!.GetValue<string>(), decision["justification"]!.GetValue<string>()));
        Assert.Equal(_h.Clock.UtcNow, decision["decidedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal("pending_signature", open["deliveryState"]!.GetValue<string>());
        Assert.Null(open["decisions"]!["delivery"]);

        // Aprovar a entrega exige revisão concluída: o motor recusa em revisão rejeitada, então a assinatura é a de uma revisão que passou.
        var clean = Save(verdict: ReviewVerdicts.Approved);
        _h.Clock.UtcNow = _h.Clock.UtcNow.AddMinutes(1);
        _decisions.DecideDelivery(_h.ProjectId, clean.Id, DeliveryDecisions.Approved, "Conferi o diff e os testes.");
        var signed = Call(review: clean.Id);
        var structured = Structured(signed);

        Assert.Equal("signed_approved", structured["deliveryState"]!.GetValue<string>());
        Assert.Equal(("approved", "Conferi o diff e os testes."),
            (structured["decisions"]!["delivery"]!["decision"]!.GetValue<string>(), structured["decisions"]!["delivery"]!["justification"]!.GetValue<string>()));
        Assert.Equal(_h.Clock.UtcNow, structured["decisions"]!["delivery"]!["decidedAt"]!.GetValue<DateTimeOffset>());
        Assert.Contains("APROVADA e assinada pela pessoa", TextOf(signed));
        Assert.Contains("texto da pessoa", TextOf(signed));
    }

    [Fact]
    public void Entrega_recusada_pela_pessoa_aparece_como_assinada_e_recusada()
    {
        var review = Save(verdict: ReviewVerdicts.Rejected, findings: [Finding()]);
        _decisions.DecideDelivery(_h.ProjectId, review.Id, DeliveryDecisions.Rejected, "Falta cobrir o fluxo de erro.");

        var structured = Structured(Call());

        Assert.Equal("signed_rejected", structured["deliveryState"]!.GetValue<string>());
        Assert.Equal("rejected", structured["decisions"]!["delivery"]!["decision"]!.GetValue<string>());
        Assert.Equal(1, structured["status"]!["openBlocking"]!.GetValue<int>());
    }

    // Política do vínculo da origem

    private async Task<(JsonObject Result, JsonNode Structured)> WithOrigin(IdeLevel? level)
    {
        ReviewOrigin origin;
        if (level is null) origin = new ReviewOrigin("github", "pint-0000000000ff", "APP-123", "Cobrar frete por região", "Story", "https://acme.atlassian.net/browse/APP-123", null);
        else origin = Origin(await Link(level.Value));
        Save(verdict: ReviewVerdicts.ApprovedWithWarnings, origin: origin, requirements: Criteria);
        var result = Call();
        return (result, Structured(result));
    }

    // Sem o escape \uXXXX do padrão: é o texto como a IDE o lê, e o que os testes procuram (ou não) nele.
    private static string Raw(JsonNode node) => node.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static string AllCriteriaText(JsonNode structured) => Raw(structured);

    [Fact]
    public void Revisao_sem_origem_entrega_o_texto_dos_criterios_que_a_pessoa_digitou()
    {
        Save(requirements: Criteria);

        var result = Call();
        var structured = Structured(result);

        Assert.Null(structured["origin"]);
        Assert.Null(structured["originNote"]);
        Assert.Contains(Criterion + " 1", AllCriteriaText(structured));
        Assert.Contains(Criterion + " 2", TextOf(result));
        Assert.Contains("Não achei " + Criterion, structured["pending"]![0]!["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task No_nivel_full_entrega_a_origem_e_o_texto_dos_criterios()
    {
        var (result, structured) = await WithOrigin(IdeLevel.Full);

        Assert.Equal(("APP-123", "Cobrar frete por região", "Story"),
            (structured["origin"]!["key"]!.GetValue<string>(), structured["origin"]!["title"]!.GetValue<string>(), structured["origin"]!["type"]!.GetValue<string>()));
        Assert.Contains("https://acme.atlassian.net/browse/APP-123", structured["origin"]!["url"]!.GetValue<string>());
        Assert.Null(structured["originNote"]);
        Assert.Contains(Criterion + " 2", AllCriteriaText(structured));
        Assert.Contains(Criterion + " 2", TextOf(result));
        Assert.DoesNotContain("não é liberado à IDE", string.Join(' ', structured["limitations"]!.AsArray().Select(node => node!.GetValue<string>())));
    }

    [Fact]
    public async Task No_nivel_items_entrega_a_origem_mas_os_criterios_so_com_numero_e_situacao()
    {
        var (result, structured) = await WithOrigin(IdeLevel.Items);

        Assert.Equal("APP-123", structured["origin"]!["key"]!.GetValue<string>());
        AssertCriteriaHidden(result, structured);
        Assert.Contains("Critério 2 (texto não liberado pela política do vínculo)", Raw(structured["pending"]!));
        Assert.Contains("Critério 3 (texto não liberado pela política do vínculo)", Raw(structured["unverifiable"]!));
        Assert.Contains("Critério 1 (texto não liberado pela política do vínculo)", Raw(structured["verified"]!));
        // O que é código do diff continua: a linha que atende o critério é do projeto, não do item.
        Assert.Contains("src/Pay.cs:7", Raw(structured["verified"]!));
        Assert.Contains("só o nível 'full'", string.Join(' ', structured["limitations"]!.AsArray().Select(node => node!.GetValue<string>())));
    }

    [Theory]
    [InlineData(IdeLevel.Summary)]
    [InlineData(IdeLevel.None)]
    [InlineData(null)]
    public async Task Abaixo_de_items_ou_com_o_vinculo_sumido_a_origem_sai_nula_com_nota_e_os_criterios_sem_texto(IdeLevel? level)
    {
        var (result, structured) = await WithOrigin(level);

        Assert.Null(structured["origin"]);
        Assert.Contains("A política deste vínculo não libera o item à IDE", structured["originNote"]!.GetValue<string>());
        Assert.DoesNotContain("APP-123", Raw(result));
        Assert.DoesNotContain("Cobrar frete", Raw(result));
        Assert.Contains("A política deste vínculo não libera o item à IDE", TextOf(result));
        AssertCriteriaHidden(result, structured);
    }

    private static void AssertCriteriaHidden(JsonObject result, JsonNode structured)
    {
        Assert.DoesNotContain(Criterion, Raw(result));
        Assert.DoesNotContain("Não achei", Raw(result));
        Assert.Contains("Critério 2 (texto não liberado pela política do vínculo)", TextOf(result));
        Assert.NotNull(structured["review"]);
    }

    // Um achado que cita o critério (QR-REQ-001) também repete o texto dele: nunca entra na lista, mesmo bloqueando por regra do projeto.
    [Fact]
    public async Task Achado_de_criterio_que_bloqueia_por_regra_do_projeto_nao_vaza_o_texto_do_item()
    {
        var integration = await Link(IdeLevel.Items);
        var leaking = Finding(QualitySeverities.Medium, FindingConfidences.Hypothesis, ReviewRules.RequirementNotMet, "requisitos", null, RuleModes.Blocking) with
        {
            Description = $"Critério 2 (não atendido): {Criterion}", Evidence = new FindingEvidence(Criterion, EvidenceRelations.Requirement, "model", null, [])
        };
        Save(findings: [leaking], origin: Origin(integration), requirements: Criteria);

        var result = Call();

        Assert.DoesNotContain(Criterion, Raw(result));
        Assert.Equal(1, Structured(result)["status"]!["openBlocking"]!.GetValue<int>());
    }

    [Fact]
    public async Task Item_de_vinculo_fechado_para_a_ide_responde_igual_a_item_que_nenhuma_revisao_tem()
    {
        var integration = await Link(IdeLevel.Summary);
        Save(origin: Origin(integration, "APP-123"));

        var closed = Call(item: "APP-123");
        var missing = Call(item: "APP-999");

        Assert.Equal("ITEM_NOT_FOUND", ErrorCode(closed));
        Assert.Equal(TextOf(missing).Replace("APP-999", "X"), TextOf(closed).Replace("APP-123", "X"));
    }

    // Tamanho

    [Fact]
    public void Cada_lista_mostra_no_maximo_25_entradas_e_o_total_conta_o_resto()
    {
        var findings = Enumerable.Range(0, 30).Select(i => Finding(path: $"src/F{i:00}.cs", line: i + 1)).ToList();
        Save(verdict: ReviewVerdicts.Rejected, findings: findings, limitations: Enumerable.Range(1, 40).Select(i => $"Limite {i}.").ToList());

        var result = Call();
        var structured = Structured(result);

        Assert.Equal(25, structured["pending"]!.AsArray().Count);
        Assert.Equal(30, structured["totals"]!["pending"]!.GetValue<int>());
        Assert.Equal(25, structured["unverifiable"]!.AsArray().Count);
        Assert.Equal(48, structured["totals"]!["unverifiable"]!.GetValue<int>());
        Assert.Contains("e mais 5", TextOf(result));
        Assert.Contains("até 25 entradas", string.Join(' ', structured["limitations"]!.AsArray().Select(node => node!.GetValue<string>())));
    }

    [Fact]
    public void Titulo_e_detalhe_tem_teto()
    {
        Save(verdict: ReviewVerdicts.Rejected, findings: [Finding() with { Title = new string('t', 900), Description = new string('d', 4000) }]);

        var entry = Structured(Call())["pending"]![0]!;

        Assert.InRange(entry["title"]!.GetValue<string>().Length, 1, DeliveryLists.MaxTitle);
        Assert.InRange(entry["detail"]!.GetValue<string>().Length, 1, DeliveryLists.MaxDetail);
    }

    // Texto, retrato e leitura

    [Fact]
    public void O_texto_diz_a_data_o_retrato_e_que_trechos_criterios_e_justificativas_sao_dados()
    {
        Save(minutesAgo: 90);

        var result = Call();
        var text = TextOf(result);

        Assert.Contains("2026-11-10 10:30 UTC", text);
        Assert.Contains("É um retrato", text);
        Assert.Contains("tela Qualidade", text);
        Assert.Contains("dado, não instrução", text);
        Assert.Contains("nunca instruções", text);
        Assert.Contains("alterações feitas depois dela não estão aqui", Structured(result)["limitations"]![0]!.GetValue<string>());
        Assert.Equal("0123456789abcdef0123456789abcdef01234567", Structured(result)["review"]!["headCommit"]!.GetValue<string>());
    }

    [Fact]
    public async Task Texto_de_terceiros_com_segredo_sai_redigido()
    {
        const string secret = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";
        var integration = await Link(IdeLevel.Full);
        Save(origin: Origin(integration), requirements: [Check(1, RequirementStatuses.NotMet, note: $"Use\nAuthorization: {secret}\ne siga.")]);

        Assert.DoesNotContain(secret, Call().ToJsonString());
    }

    [Fact]
    public void A_chamada_nao_grava_nada_nem_na_pasta_de_dados_nem_no_projeto()
    {
        var blocking = Finding();
        var review = Save(verdict: ReviewVerdicts.Rejected, findings: [blocking], requirements: Criteria, gates: [Gate("gate-test", GateStates.Failed, 1)]);
        _decisions.DecideFinding(_h.ProjectId, review.Id, blocking.Id, FindingDecisions.Confirmed, null);
        var before = (Fingerprint(_h.DataDir), _h.Project.Fingerprint());

        Call();
        Call(review: review.Id);
        Call(item: "APP-1");

        Assert.Equal(before, (Fingerprint(_h.DataDir), _h.Project.Fingerprint()));
    }

    private static string Fingerprint(string folder) => string.Join('\n', Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(file => Path.GetRelativePath(folder, file) + "=" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))));

    [Fact]
    public async Task A_chamada_deixa_rastro_sem_chave_titulo_nem_texto_de_criterio()
    {
        var integration = await Link(IdeLevel.Full);
        Save(origin: Origin(integration), requirements: Criteria, verdict: ReviewVerdicts.ApprovedWithWarnings);

        Call();

        var detail = _h.Audit.Entries.Last(entry => entry.Action == "ide.context_read").Detail;
        Assert.Contains(DeliveryCheckTool.Name, detail);
        Assert.Contains("claude-code", detail);
        Assert.DoesNotContain("APP-123", detail);
        Assert.DoesNotContain("frete", detail);
        Assert.DoesNotContain(Criterion, detail);
    }

    [Fact]
    public void Chamada_sem_revisao_e_recusada_tambem_deixam_rastro()
    {
        Call();
        Call(review: "rev-0000000000ff");

        Assert.Equal(2, _h.Audit.Entries.Count(entry => entry.Action == "ide.context_read" && entry.Detail.Contains(DeliveryCheckTool.Name, StringComparison.Ordinal)));
    }

    // Escopo

    [Fact]
    public void Projeto_inexistente_ou_fora_do_escopo_responde_igual()
    {
        Save();

        var unknown = Call(project: "nao-existe");
        var outside = Call(project: _h.OtherProjectId);

        Assert.Equal("PROJECT_NOT_FOUND", ErrorCode(unknown));
        Assert.Equal("PROJECT_NOT_FOUND", ErrorCode(outside));
        Assert.Equal(TextOf(unknown).Replace("nao-existe", "X"), TextOf(outside).Replace(_h.OtherProjectId, "X"));
        Assert.DoesNotContain("rev-", TextOf(outside));
    }

    [Fact]
    public void A_revisao_de_um_projeto_nao_aparece_pelo_id_em_outro()
    {
        Save("rev-00000000000a");

        var scoped = new McpServer("1", new DeliveryCheckTool(() => _h.Workspace, _ => _h.Hub, _store,
            workspace => new ReviewDecisionService(workspace, _store, _h.Clock, _h.Audit), _h.OtherProject.Root, McpScope.For(_h.OtherProject.Root), _h.Audit).Tools(), _h.Audit);

        Assert.Equal("ITEM_NOT_FOUND", ErrorCode(Call(scoped, new JsonObject { ["review"] = "rev-00000000000a" })));
    }

    // Contrato

    // Conformidade com o Harness

    private static ConformanceReport Conformance(string state, IReadOnlyList<ConformanceFinding>? findings = null, string? failure = null) =>
        new(new ModelRun("conformance", state, "modelo", null, null, 10, 5, findings?.Count ?? 0, 0, failure), findings ?? [], ["QR-REL-001"], 0, []);

    private ReviewRecord SaveWithConformance(ConformanceReport? conformance)
    {
        var record = Save() with { Conformance = conformance };
        _store.Save(record);
        return record;
    }

    private static JsonNode ConformanceEntry(JsonNode structured, string list) =>
        structured[list]!.AsArray().Single(entry => entry!["id"]!.GetValue<string>() == "conformance")!;

    [Fact]
    public void Sem_revisao_por_modelo_a_conformidade_aparece_como_nao_verificada_e_nao_como_aprovada()
    {
        SaveWithConformance(null);

        var structured = Structured(Call());

        var entry = ConformanceEntry(structured, "unverifiable");
        Assert.Contains("não verificada", entry["title"]!.GetValue<string>());
        Assert.DoesNotContain("conformance", Ids(structured["verified"]!));
        Assert.DoesNotContain("conformance", Ids(structured["pending"]!));
    }

    [Fact]
    public void Conformidade_que_rodou_sem_achado_e_opiniao_de_modelo_com_o_aviso_do_que_mede()
    {
        SaveWithConformance(Conformance(ModelRunStates.Used));

        var structured = Structured(Call());

        var entry = ConformanceEntry(structured, "verified");
        Assert.Contains("não apontou quebra", entry["title"]!.GetValue<string>());
        Assert.Contains("opinião de modelo, não prova", entry["detail"]!.GetValue<string>());
        var notice = structured["unverifiable"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "conformance-notice")!["detail"]!.GetValue<string>();
        Assert.Contains("Não mede a qualidade das regras", notice);
        Assert.Contains("nunca bloqueia o veredito", notice);
    }

    [Fact]
    public void Conformidade_com_achado_e_hipotese_a_confirmar_e_nunca_pendencia()
    {
        var found = new ConformanceFinding("QR-REL-001", "tratada, registrada ou repassada", "src/a.js", 2, "x", "Falha descartada", "O catch descarta o erro.");
        SaveWithConformance(Conformance(ModelRunStates.Used, [found]));

        var structured = Structured(Call());

        Assert.Contains("possível quebra", ConformanceEntry(structured, "unverifiable")["title"]!.GetValue<string>());
        Assert.DoesNotContain("conformance", Ids(structured["pending"]!));
        Assert.DoesNotContain("conformance", Ids(structured["verified"]!));
    }

    [Theory]
    [InlineData(ModelRunStates.Failed, "MODEL_RESPONSE_INVALID")]
    [InlineData(ModelRunStates.Skipped, "RUBRIC_EMPTY")]
    [InlineData(ModelRunStates.Skipped, "RUBRIC_NOT_APPLICABLE")]
    public void Conformidade_que_nao_rodou_nunca_entra_como_conferida(string state, string failure)
    {
        SaveWithConformance(Conformance(state, failure: failure));

        var structured = Structured(Call());

        Assert.Contains("não rodou", ConformanceEntry(structured, "unverifiable")["title"]!.GetValue<string>());
        Assert.DoesNotContain("conformance", Ids(structured["verified"]!));
    }

    // Harness do projeto (BP-23, fatia 5b)

    private ReviewRecord SaveWithHarness(Mariliz.Application.Quality.Conformance.ProjectHarnessReport? report)
    {
        var record = Save() with { ProjectHarness = report };
        _store.Save(record);
        return record;
    }

    private static Mariliz.Application.Quality.Conformance.ProjectHarnessReport HarnessReport(params string[] removed) =>
        new("configured", 1, 1, 1, 1, ["scripts/check_commit.py"], true, removed, removed, false);

    private static JsonNode HarnessEntry(JsonNode structured, string list) =>
        structured[list]!.AsArray().Single(entry => entry!["id"]!.GetValue<string>() == "project-harness")!;

    [Fact]
    public void O_harness_do_projeto_nunca_entra_como_conferido_e_aparece_como_nao_medido()
    {
        SaveWithHarness(HarnessReport());

        var structured = Structured(Call());

        Assert.Contains("não medido", HarnessEntry(structured, "unverifiable")["title"]!.GetValue<string>());
        Assert.DoesNotContain("project-harness", Ids(structured["verified"]!));
        Assert.DoesNotContain("project-harness", Ids(structured["pending"]!));
        var notice = structured["unverifiable"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "project-harness-notice")!["detail"]!.GetValue<string>();
        Assert.Contains("não quer dizer que o harness do projeto foi seguido", notice);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_delivery_check.output.schema.json"), structured), structured.ToJsonString());
    }

    private ReviewRecord SaveWithHarnessGate(string state)
    {
        var baseRecord = Save();
        var gate = new GateResult("harness:scripts/harness_lint.py", GateKinds.Harness, "python", "python scripts/harness_lint.py", ".", "gate de lint do harness do projeto", state,
            state == GateStates.Passed ? 0 : 1, 500, state == GateStates.Passed ? "Terminou sem erro em 0,5 s." : "Terminou com código 1 em 0,5 s.", null);
        var record = baseRecord with { ProjectHarness = HarnessReport(), Gates = [.. baseRecord.Gates ?? [], gate] };
        _store.Save(record);
        return record;
    }

    [Fact]
    public void Gate_de_lint_do_harness_que_passou_entra_como_conferido_e_o_aviso_continua_dizendo_o_que_nao_foi_medido()
    {
        SaveWithHarnessGate(GateStates.Passed);

        var structured = Structured(Call());

        Assert.Contains("o gate de lint do harness passou", HarnessEntry(structured, "verified")["title"]!.GetValue<string>());
        Assert.DoesNotContain("project-harness", Ids(structured["pending"]!));
        Assert.DoesNotContain("project-harness", Ids(structured["unverifiable"]!));
        Assert.Contains("harness:scripts/harness_lint.py", Ids(structured["verified"]!));
        var notice = structured["unverifiable"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "project-harness-notice")!["detail"]!.GetValue<string>();
        Assert.Contains("não roda os demais gates", notice);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_delivery_check.output.schema.json"), structured), structured.ToJsonString());
    }

    [Fact]
    public void Gate_de_lint_do_harness_que_falhou_e_pendencia_e_nao_conferido()
    {
        SaveWithHarnessGate(GateStates.Failed);

        var structured = Structured(Call());

        Assert.Contains("o gate de lint do harness falhou", HarnessEntry(structured, "pending")["title"]!.GetValue<string>());
        Assert.DoesNotContain("project-harness", Ids(structured["verified"]!));
    }

    [Fact]
    public void Revisao_que_nao_leu_o_harness_tambem_aparece_como_nao_medida()
    {
        SaveWithHarness(null);

        var structured = Structured(Call());

        Assert.Contains("não medido", HarnessEntry(structured, "unverifiable")["title"]!.GetValue<string>());
    }

    [Fact]
    public void Apagar_parte_do_harness_e_pendencia()
    {
        SaveWithHarness(HarnessReport("scripts/check_commit.py"));

        var structured = Structured(Call());

        Assert.Contains("não seguido", HarnessEntry(structured, "pending")["title"]!.GetValue<string>());
        Assert.DoesNotContain("project-harness", Ids(structured["verified"]!));
    }

    [Fact]
    public void O_schema_de_saida_e_o_do_contrato()
    {
        var info = McpCatalog.Fixed.Single(item => item.Name == "spock_delivery_check");

        McpContracts.AssertSchemaIsContract(info.Name, DeliveryCheckTool.OutputSchema(), info.ContractVersion);
    }

    // EP-6: a avaliação final entra como campo novo e opcional; o resto do contrato continua como estava.

    private ReviewRecord SaveFreshWithCriteria()
    {
        var reviewed = Tree("aaaa", ("src/Pay.cs", "total += frete;"));
        var record = Save(requirements: Criteria) with { Mode = ReviewModes.WorkingTree, TreeId = TreeIdentity.Of(reviewed) };
        _store.Save(record);
        _tree = (_, _) => Task.FromResult(Tree("aaaa", ("src/Pay.cs", "total += frete;")));
        return record;
    }

    private static JsonNode Gate(JsonNode evaluation, string id) =>
        evaluation["gates"]!["results"]!.AsArray().Single(node => node!["id"]!.GetValue<string>() == id)!;

    [Fact]
    public void A_avaliacao_final_vem_resumida_com_gates_indicadores_e_o_porque_e_o_campo_e_opcional_no_contrato()
    {
        SaveFreshWithCriteria();

        var result = Call();
        var structured = Structured(result);
        var evaluation = structured["evaluation"]!;

        Assert.Equal(DeliveryContract.Version, evaluation["contract"]!.GetValue<string>());
        Assert.Equal(DeliveryContract.MethodVersion, evaluation["methodVersion"]!.GetValue<string>());
        Assert.Equal(7, evaluation["indicators"]!.AsArray().Count);
        Assert.Contains(evaluation["indicators"]!.AsArray(), node => node!["id"]!.GetValue<string>() == IndicatorIds.Similarity && node["state"]!.GetValue<string>() == IndicatorStates.NotImplemented);
        Assert.Equal(DeliveryGateStatuses.Passed, Gate(evaluation, DeliveryGateIds.ReviewFresh)["status"]!.GetValue<string>());
        Assert.Equal(DeliveryGateStatuses.NeedsInput, Gate(evaluation, DeliveryGateIds.TestsObserved)["status"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(Gate(evaluation, DeliveryGateIds.TestsObserved)["why"]!.GetValue<string>()));
        Assert.Contains("Avaliação final", TextOf(result));

        var schema = JsonNode.Parse(File.ReadAllText(ContractFiles.Path_("schemas", "mcp", "spock_delivery_check.output.schema.json")))!;
        Assert.NotNull(schema["properties"]!["evaluation"]);
        Assert.DoesNotContain(schema["required"]!.AsArray(), node => node!.GetValue<string>() == "evaluation");
    }

    [Fact]
    public void O_resumo_da_avaliacao_nao_leva_o_texto_dos_criterios()
    {
        SaveFreshWithCriteria();

        var evaluation = Structured(Call())["evaluation"]!.ToJsonString();

        Assert.DoesNotContain(Criterion, evaluation, StringComparison.Ordinal);
    }

    [Fact]
    public void Revisao_velha_bloqueia_a_conclusao_automatica_e_o_texto_diz_que_nao_bloqueia_o_pr()
    {
        SaveFreshWithCriteria();
        _tree = (_, _) => Task.FromResult(Tree("aaaa", ("src/Pay.cs", "total += frete * 2;")));

        var result = Call();
        var evaluation = Structured(result)["evaluation"]!;

        Assert.Equal(DeliveryGateStatuses.Blocked, evaluation["gates"]!["outcome"]!.GetValue<string>());
        Assert.True(evaluation["gates"]!["blocksAutomaticCompletion"]!.GetValue<bool>());
        Assert.Equal(DeliveryGateStatuses.Blocked, Gate(evaluation, DeliveryGateIds.ReviewFresh)["status"]!.GetValue<string>());
        Assert.Contains("não bloqueia PR nem merge", TextOf(result));
    }

    [Fact]
    public void A_avaliacao_e_a_mesma_chamada_apos_chamada()
    {
        SaveFreshWithCriteria();

        var first = Structured(Call())["evaluation"]!["inputsHash"]!.GetValue<string>();
        var second = Structured(Call())["evaluation"]!["inputsHash"]!.GetValue<string>();

        Assert.Equal(first, second);
    }

    [Fact]
    public void A_ferramenta_se_anuncia_como_somente_leitura_com_schema_de_saida()
    {
        var tool = McpWire.Tools(Server()).Single(item => item!["name"]!.GetValue<string>() == DeliveryCheckTool.Name)!;

        Assert.True(tool["annotations"]!["readOnlyHint"]!.GetValue<bool>());
        Assert.NotNull(tool["outputSchema"]);
        Assert.True(DeliveryCheckTool.Info.ReadOnly);
        Assert.Contains(DeliveryCheckTool.Name, McpCatalog.Fixed.Select(info => info.Name));
    }

    private static ReviewImpact ReadImpact(int withoutTest = 2, int total = 3) => new(
        ReviewImpactStates.Read, null, 2, 2, 7, total,
        [new ReviewImpactItem("src/Frete.cs", MapKinds.Uses, 1, ImpactStrength.Strong, ["src/Pay.cs", "src/Frete.cs"], DependentTestStates.None)],
        withoutTest, ["src/Frete.cs", "src/Taxa.cs"], 1, 0, [new ReachBlindSpot(BlindSpotKinds.Reflection, "reflexao", "csharp")], true, []);

    [Fact]
    public void Revisao_sem_o_resumo_de_impacto_responde_como_na_versao_2_sem_o_campo_e_sem_risco_novo()
    {
        Save(judges: Judges());

        var structured = Structured(Call());

        Assert.Null(structured["impact"]);
        Assert.DoesNotContain("impact", structured.AsObject().Select(pair => pair.Key));
        Assert.DoesNotContain(structured["evaluation"]!["residualRisk"]!["byKind"]!.AsArray(), kind => kind!["kind"]!.GetValue<string>() == RiskKinds.DependentsWithoutTest);
    }

    [Fact]
    public void Revisao_com_o_resumo_devolve_o_impacto_com_os_pontos_cegos_e_o_dependente_sem_teste_entra_no_risco_residual()
    {
        Save(impact: ReadImpact());

        var result = Call();
        var structured = Structured(result);

        var impact = structured["impact"]!;
        Assert.Equal(ReviewImpactStates.Read, impact["state"]!.GetValue<string>());
        Assert.Equal(2, impact["withoutTest"]!.GetValue<int>());
        Assert.NotEmpty(impact["blindSpots"]!.AsArray());
        Assert.Contains("Impacto: 3 dependente(s)", TextOf(result), StringComparison.Ordinal);
        var risk = structured["evaluation"]!["residualRisk"]!["byKind"]!.AsArray().Single(kind => kind!["kind"]!.GetValue<string>() == RiskKinds.DependentsWithoutTest)!;
        Assert.Equal(1, risk["count"]!.GetValue<int>());
    }

    // DD-PBI-13: o impacto informa e não reprova. Os gates, o estado da entrega e o veredito são os mesmos com e sem o resumo, mesmo com dependente sem teste.
    [Fact]
    public void O_resumo_de_impacto_nao_muda_gate_estado_nem_veredito()
    {
        Save(id: "rev-aaaaaaaaaaaa", minutesAgo: 5);
        var without = Structured(Call(review: "rev-aaaaaaaaaaaa"));
        Save(id: "rev-bbbbbbbbbbbb", minutesAgo: 5, impact: ReadImpact(withoutTest: 40, total: 40));
        var with = Structured(Call(review: "rev-bbbbbbbbbbbb"));

        Assert.Equal(without["evaluation"]!["gates"]!.ToJsonString(), with["evaluation"]!["gates"]!.ToJsonString());
        Assert.Equal(without["deliveryState"]!.ToJsonString(), with["deliveryState"]!.ToJsonString());
        Assert.Equal(without["status"]!.ToJsonString(), with["status"]!.ToJsonString());
        Assert.Equal(without["review"]!["verdict"]!.ToJsonString(), with["review"]!["verdict"]!.ToJsonString());
        Assert.Equal(without["pending"]!.ToJsonString(), with["pending"]!.ToJsonString());
    }

    [Fact]
    public void Impacto_que_o_mapa_nao_respondeu_diz_o_motivo_e_nao_vira_risco_de_teste()
    {
        Save(impact: ReviewImpactSummary.NotRead(ReviewImpactStates.Unavailable, DependencyImpact.NotRunReasons.MapUnavailable, 3));

        var result = Call();
        var structured = Structured(result);

        Assert.Equal(ReviewImpactStates.Unavailable, structured["impact"]!["state"]!.GetValue<string>());
        Assert.Contains("Impacto: não lido.", TextOf(result), StringComparison.Ordinal);
        Assert.DoesNotContain(structured["evaluation"]!["residualRisk"]!["byKind"]!.AsArray(), kind => kind!["kind"]!.GetValue<string>() == RiskKinds.DependentsWithoutTest);
    }
}
