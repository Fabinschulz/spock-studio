using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Trace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// INT-13: o trace diz quando a sessão tem uma lição a guardar (correção revisada), quantas propostas ela fez e, no projeto, quantas sugestões de
// agentes a pessoa aprovou e quantas voltaram como evidência em outra sessão. Tudo é leitura do que já foi gravado.
public sealed class KnowledgeLessonTraceTests : IDisposable
{
    private static readonly DateTimeOffset Base = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);
    private const string Cx = "cx-0123456789ab";
    private const string Title = "Frete arredondado para cima";
    private const string Secret = "regra-secreta-do-frete-123";

    private readonly IntegrationHarness _h = new();
    private readonly FileBootStore _boots;
    private readonly FileContextDeliveryStore _deliveries;
    private readonly FileReviewStore _reviews;
    private readonly FileKnowledgeStore _knowledge;

    public KnowledgeLessonTraceTests()
    {
        _boots = new FileBootStore(_h.DataDir);
        _deliveries = new FileContextDeliveryStore(_h.DataDir);
        _reviews = new FileReviewStore(_h.DataDir);
        _knowledge = new FileKnowledgeStore(_h.DataDir);
    }

    public void Dispose() => _h.Dispose();

    private void At(double minutes) => _h.Clock.UtcNow = Base.AddMinutes(minutes);

    private void Mcp(double minutes, string action, JsonObject detail, string connection = Cx)
    {
        At(minutes);
        detail["projectId"] = _h.ProjectId;
        detail["connectionId"] = connection;
        detail["origin"] = "mcp";
        detail["client"] = "claude-code";
        _h.Audit.Record(action, detail);
    }

    private void Boot(double minutes, string kind, string connection = Cx, string bootId = "boot-0123456789ab")
    {
        _boots.Save(new BootRecord
        {
            Id = bootId, ProjectId = _h.ProjectId, State = BootStates.Completed, CreatedAt = Base.AddMinutes(minutes), UpdatedAt = Base.AddMinutes(minutes),
            FinishedAt = Base.AddMinutes(minutes), Request = "pedido"
        });
        Mcp(minutes, AuditActions.IdeBoot, new JsonObject
        {
            ["tool"] = "spock_boot", ["mode"] = "request", ["bootId"] = bootId, ["state"] = "completed", ["outcome"] = "handoff", ["capabilities"] = new JsonArray(),
            ["brief"] = new JsonObject
            {
                ["capability"] = "agent.task_brief", ["outcome"] = "prepared", ["kind"] = kind, ["risk"] = "medium",
                ["steps"] = new JsonArray("context", "tests", "review", "delivery", "knowledge"), ["required"] = new JsonArray("review")
            }
        }, connection);
    }

    private void Review(double minutes, string connection = Cx)
    {
        var created = Base.AddMinutes(minutes);
        _reviews.Save(new ReviewRecord(ReviewContract.Version, "rev-000000000001", _h.ProjectId, "working_tree", "main", null, null, "abc123", created - TimeSpan.FromSeconds(2),
            created, ReviewVerdicts.Approved, "Resumo.", new ReviewCounts(1, 1, 0, 0, 0, 0, new Dictionary<string, int>()), [], [], [], [], [], [], [], TreeId: "0123456789abcdef"));
        Mcp(minutes, AuditActions.QualityReviewed, new JsonObject { ["reviewId"] = "rev-000000000001", ["mode"] = "working_tree", ["verdict"] = ReviewVerdicts.Approved, ["files"] = 1, ["findings"] = 0 }, connection);
    }

    private void ProposeCall(double minutes, string outcome = "ok", string connection = Cx) =>
        Mcp(minutes, AuditActions.IdeContextRead, new JsonObject { ["tool"] = KnowledgeProposeTool.Name, ["outcome"] = outcome, ["durationMs"] = 20 }, connection);

    private void Proposed(double minutes, string entryId, string connection = Cx) =>
        Mcp(minutes, AuditActions.KnowledgeProposed, new JsonObject { ["entryId"] = entryId, ["kind"] = "known-problem", ["source"] = "ide", ["conflicts"] = 0 }, connection);

    private KnowledgeEntry Entry(string id, string state, string classification, double? decidedAt, string source = KnowledgeProposeTool.IdeSource) =>
        new(id, _h.ProjectId, KnowledgeKinds.KnownProblem, Title, Secret, state, classification, [], null, null, [], new KnowledgeOrigin(source, null, "claude-code"),
            Base, Base, decidedAt is { } m ? Base.AddMinutes(m) : null, null, false);

    private void Deliver(double minutes, string channel, string entryId, string section = "knowledge")
    {
        var at = Base.AddMinutes(minutes);
        _deliveries.Append(new ContextDeliveryRecord(ContextDeliveryIds.New(at), at, _h.ProjectId, ContextIntents.Bootstrap, null, new ContextDestination(channel, "claude-code"),
            ContextConsumer.Ide, "ctx-abc", null, 4000, 1000, "tiktoken", at, false, "0123456789abcdef",
            [new ContextDeliverySource(section, "knowledge", entryId, "0123456789abcdef", ContextClassifications.Approved, "fresh", null)], 0));
    }

    private ExecutionTraces Read(double nowMinutes, bool deliveries = true, bool knowledge = true)
    {
        At(nowMinutes);
        return new ExecutionTraceService(_h.Workspace, _h.Clock, _h.Audit, _boots, deliveries ? _deliveries : null, _reviews, knowledge ? _knowledge : null).Read(_h.ProjectId, null, null);
    }

    [Fact]
    public void Correcao_revisada_sem_proposta_e_um_sinal_de_licao_e_a_proposta_do_agente_aparece_no_trace()
    {
        Boot(1, "bugfix");
        Review(10);

        var before = Assert.Single(Read(20).Traces);
        Assert.Equal(new TraceLesson(TraceLessonSignals.RootCauseFix, 0), before.Lesson);
        Assert.DoesNotContain("knowledge", before.Plan!.Done);

        ProposeCall(12);
        Proposed(12, "kn-000000000001");
        var after = Assert.Single(Read(30).Traces);
        Assert.Equal(new TraceLesson(TraceLessonSignals.RootCauseFix, 1), after.Lesson);
        Assert.Contains("knowledge", after.Plan!.Done);
        // O passo é opcional: propor ou não nunca vira lacuna do trace.
        Assert.DoesNotContain(after.Gaps, gap => gap.Contains("knowledge", StringComparison.Ordinal));
        Assert.DoesNotContain(before.Gaps, gap => gap.Contains("knowledge", StringComparison.Ordinal));
    }

    [Fact]
    public void Proposta_recusada_pela_fila_cheia_nao_conta_como_feita_e_so_correcao_revisada_vira_sinal()
    {
        Boot(1, "bugfix");
        Review(10);
        ProposeCall(12, "refused");

        var refused = Assert.Single(Read(20).Traces);
        Assert.Equal(new TraceLesson(TraceLessonSignals.RootCauseFix, 0), refused.Lesson);
        Assert.DoesNotContain("knowledge", refused.Plan!.Done);
    }

    [Theory]
    [InlineData("feature")]
    [InlineData("refactor")]
    [InlineData("investigation")]
    public void Outros_tipos_nao_viram_sinal_de_licao_porque_a_decisao_de_projeto_nao_tem_registro_no_trace(string kind)
    {
        Boot(1, kind);
        Review(10);

        Assert.Equal(TraceLessonSignals.None, Assert.Single(Read(20).Traces).Lesson.Signal);
    }

    [Fact]
    public void Correcao_sem_revisao_ainda_nao_tem_sinal()
    {
        Boot(1, "bugfix");

        Assert.Equal(TraceLessonSignals.None, Assert.Single(Read(5).Traces).Lesson.Signal);
    }

    [Fact]
    public void A_metrica_conta_propostas_aprovadas_e_as_que_voltaram_como_evidencia_em_outra_sessao()
    {
        Boot(1, "bugfix");
        Proposed(2, "kn-00000000000a");
        Proposed(3, "kn-00000000000b");
        Proposed(4, "kn-00000000000c");
        Proposed(5, "kn-00000000000d");
        Review(6);
        _knowledge.Save(Entry("kn-00000000000a", KnowledgeStates.Valid, ContextClassifications.Approved, 100));
        _knowledge.Save(Entry("kn-00000000000b", KnowledgeStates.Valid, ContextClassifications.Approved, 101));
        _knowledge.Save(Entry("kn-00000000000c", KnowledgeStates.Candidate, ContextClassifications.Inferred, null));
        _knowledge.Save(Entry("kn-00000000000d", KnowledgeStates.Invalidated, ContextClassifications.Inferred, 102));
        // Da pessoa: não é sugestão de agente e não entra na métrica.
        _knowledge.Save(Entry("kn-00000000000e", KnowledgeStates.Valid, ContextClassifications.Approved, 100, KnowledgeRegistryService.PersonSource));

        // A volta de A: depois da aprovação, a IDE, fora da janela da sessão que o propôs (que vai até o minuto 6, mais a margem do hook).
        Deliver(200, ContextChannels.McpTool, "kn-00000000000a");
        Deliver(500, ContextChannels.SessionHook, "kn-00000000000a");
        // Não contam: antes da aprovação, dentro da janela da sessão que propôs, fora da IDE, como "não vale mais" e de outro conhecimento.
        Deliver(50, ContextChannels.McpTool, "kn-00000000000b");
        Deliver(7, ContextChannels.McpTool, "kn-00000000000b");
        Deliver(300, ContextChannels.Internal, "kn-00000000000b");
        Deliver(301, ContextChannels.McpTool, "kn-00000000000b", "retired");
        Deliver(302, ContextChannels.McpTool, "kn-00000000000e");

        var lessons = Read(600).Lessons!;

        Assert.Equal((KnowledgeProposeTool.MaxPendingFromIde, 4, 1, 2, 1, 1), (lessons.Limit, lessons.Proposed, lessons.Waiting, lessons.Approved, lessons.Rejected, lessons.ReappearedApproved));
        Assert.Equal(["kn-00000000000b", "kn-00000000000a"], lessons.Entries.Select(entry => entry.EntryId));
        var a = lessons.Entries.Single(entry => entry.EntryId == "kn-00000000000a");
        Assert.Equal((2, Base.AddMinutes(500)), (a.Reappeared, a.LastReappearedAt));
        var b = lessons.Entries.Single(entry => entry.EntryId == "kn-00000000000b");
        Assert.Equal((0, (DateTimeOffset?)null), (b.Reappeared, b.LastReappearedAt));
        Assert.Contains(TraceNotCovered.LessonReuseCountsDeliveries, Read(600).NotCovered);
    }

    [Fact]
    public void Sem_a_sessao_que_propos_vale_qualquer_entrega_de_IDE_depois_da_aprovacao()
    {
        _knowledge.Save(Entry("kn-00000000000a", KnowledgeStates.Valid, ContextClassifications.Approved, 100));
        Deliver(120, ContextChannels.McpResource, "kn-00000000000a");

        var lessons = Read(200).Lessons!;

        Assert.Equal(1, lessons.ReappearedApproved);
        Assert.Equal(1, lessons.Entries.Single().Reappeared);
    }

    [Fact]
    public void Sem_as_entregas_a_reaparicao_e_desconhecida_e_nunca_zero()
    {
        _knowledge.Save(Entry("kn-00000000000a", KnowledgeStates.Valid, ContextClassifications.Approved, 100));

        var lessons = Read(200, deliveries: false).Lessons!;

        Assert.Equal(1, lessons.Approved);
        Assert.Null(lessons.ReappearedApproved);
        Assert.Null(lessons.Entries.Single().Reappeared);
    }

    [Fact]
    public void Sem_o_registro_de_conhecimento_nao_ha_metrica_e_com_a_fonte_quebrada_ela_aparece_indisponivel()
    {
        var without = Read(10, knowledge: false);
        Assert.Null(without.Lessons);
        Assert.DoesNotContain(without.Sources, source => source.Kind == TraceSources.Knowledge);

        var broken = new ExecutionTraceService(_h.Workspace, _h.Clock, _h.Audit, _boots, _deliveries, _reviews, new BrokenKnowledge()).Read(_h.ProjectId, null, null);
        Assert.Null(broken.Lessons);
        Assert.Contains(broken.Sources, source => source is { Kind: TraceSources.Knowledge, Available: false });
    }

    [Fact]
    public void A_resposta_nunca_leva_titulo_nem_texto_do_conhecimento_e_nada_e_gravado()
    {
        Boot(1, "bugfix");
        Proposed(2, "kn-00000000000a");
        _knowledge.Save(Entry("kn-00000000000a", KnowledgeStates.Valid, ContextClassifications.Approved, 100));
        Deliver(200, ContextChannels.McpTool, "kn-00000000000a");
        var before = Fingerprint();

        var json = IntegrationJson.Node(Read(300))!.ToJsonString();

        Assert.DoesNotContain(Title, json, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, json, StringComparison.Ordinal);
        Assert.Equal(before, Fingerprint());
    }

    [Fact]
    public void A_pessoa_continua_sendo_quem_aprova_a_leitura_nao_muda_o_estado_de_nenhum_candidato()
    {
        _knowledge.Save(Entry("kn-00000000000c", KnowledgeStates.Candidate, ContextClassifications.Inferred, null));

        Read(10);

        var entry = _knowledge.Get(_h.ProjectId, "kn-00000000000c")!;
        Assert.Equal((KnowledgeStates.Candidate, ContextClassifications.Inferred, (DateTimeOffset?)null), (entry.State, entry.Classification, entry.DecidedAt));
    }

    [Fact]
    public void A_lista_de_aprovados_e_limitada_mas_os_totais_contam_todos()
    {
        for (var i = 0; i < ExecutionTraceService.MaxLessonEntries + 5; i++)
            _knowledge.Save(Entry($"kn-{i:x12}", KnowledgeStates.Valid, ContextClassifications.Approved, 100 + i));

        var lessons = Read(1000).Lessons!;

        Assert.Equal(ExecutionTraceService.MaxLessonEntries + 5, lessons.Approved);
        Assert.Equal(ExecutionTraceService.MaxLessonEntries, lessons.Entries.Count);
    }

    private string Fingerprint() => string.Join("|",
        Directory.EnumerateFiles(_h.DataDir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Select(path => $"{path}:{File.GetLastWriteTimeUtc(path).Ticks}:{new FileInfo(path).Length}"));

    private sealed class BrokenKnowledge : IKnowledgeStore
    {
        public IReadOnlyList<KnowledgeEntry> List(string projectId) => throw new IOException("falhou");
        public KnowledgeEntry? Get(string projectId, string entryId) => throw new IOException("falhou");
        public void Save(KnowledgeEntry entry) => throw new IOException("falhou");
    }
}
