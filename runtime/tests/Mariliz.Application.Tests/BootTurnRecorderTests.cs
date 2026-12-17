using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.WorkspaceSession;

namespace Mariliz.Application.Tests;

// O turno do Boot na conversa é do motor (ADR-0019): termina o Boot, entra a pergunta e a resposta, sem depender da tela.
public sealed class BootTurnRecorderTests : IDisposable
{
    private const string Question = "Quais tecnologias o projeto usa?";
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly WorkspaceSessionService _sessions;
    private readonly BootService _boot;
    private readonly string _projectId;
    private Func<string, CancellationToken, JsonObject>? _reply;

    public BootTurnRecorderTests()
    {
        var audit = new MemoryAudit();
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(),
            new ConnectorRegistry([]), engine.Workspace, _clock, audit);
        var profileStore = new FileTechnologyProfileStore(_project.DataDir);
        var harness = new HarnessStatusService(engine.Workspace, new TestFilesFactory(), _clock);
        var registry = new CapabilityRegistry();
        _sessions = new WorkspaceSessionService(engine.Workspace, new FileWorkspaceSessionStore(_project.DataDir), _clock);
        _boot = new BootService(engine.Workspace, registry, new IntentRecognizer(registry),
            new BootFactsProbe(engine.Workspace, null, hub, null, harness, profileStore), new BootPlanner(registry), new FileBootStore(_project.DataDir), _clock, audit,
            new ContextEngine(engine.Workspace, harness, profileStore, new TiktokenTokenizers(), _clock, hub),
            turns: new BootTurnRecorder(_sessions));
        var allMethods = typeof(ProtocolMethods).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        _boot.BindEngine(allMethods, (method, _, ct) => Task.FromResult(_reply?.Invoke(method, ct) ?? Canned(method)));
    }

    public void Dispose() => _project.Dispose();

    private static JsonObject Canned(string method) => method switch
    {
        ProtocolMethods.EngineeringProfile => new JsonObject { ["profile"] = new JsonObject { ["technologies"] = new JsonArray(new JsonObject { ["name"] = ".NET" }), ["tooling"] = new JsonArray() } },
        _ => new JsonObject()
    };

    private Task<BootRecord> Start(string? sessionId, string text = Question, bool continues = false, string origin = "ui",
        IReadOnlyList<BootAttachmentDraft>? attachments = null, CancellationToken ct = default) =>
        _boot.StartAsync(new BootStartRequest(_projectId, text, null, null, AutonomyLevel.Preparation, origin, "test", attachments, null, sessionId, continues), ct);

    private IReadOnlyList<WorkspaceSessionMessage> Messages(string? sessionId = null) => _sessions.Read(_projectId, sessionId).Messages;

    // Cancela dentro do passo da capacidade: o Boot termina interrompido, com plano, e dá para retomar.
    private async Task<BootRecord> Interrupted(string? sessionId)
    {
        using var cancel = new CancellationTokenSource();
        _reply = (method, _) =>
        {
            if (method == ProtocolMethods.EngineeringProfile) cancel.Cancel();
            cancel.Token.ThrowIfCancellationRequested();
            return Canned(method);
        };
        var record = await Start(sessionId, ct: cancel.Token);
        _reply = null;
        return record;
    }

    [Fact]
    public async Task Boot_concluido_deixa_a_pergunta_e_a_resposta_na_conversa_pedida()
    {
        var record = await Start(WorkspaceSessionIds.Default);

        var messages = Messages();
        Assert.Equal([WorkspaceSessionRoles.User, WorkspaceSessionRoles.Assistant], messages.Select(message => message.Role));
        Assert.Equal(Question, messages[0].Text);
        Assert.Null(messages[0].BootId);
        Assert.Equal(record.Id, messages[1].BootId);
        Assert.Equal(record.Result!.Headline, messages[1].Text);
        Assert.Equal(WorkspaceSessionIds.Default, record.SessionId);
    }

    [Fact]
    public async Task Vai_para_a_conversa_informada_e_nao_para_a_padrao()
    {
        var created = _sessions.Create(_projectId);

        await Start(created.SessionId);

        Assert.Equal(2, Messages(created.SessionId).Count);
        Assert.Empty(Messages());
    }

    [Fact]
    public async Task Boot_sem_conversa_nao_grava_turno_nenhum()
    {
        await Start(null, origin: "mcp");

        Assert.Empty(Messages());
    }

    [Fact]
    public async Task Anexo_entra_como_referencia_sem_conteudo()
    {
        await Start(WorkspaceSessionIds.Default, attachments: [new BootAttachmentDraft("erro.log", "text/plain", 120)]);

        var attachment = Assert.Single(Messages()[0].Attachments);
        Assert.Equal(("erro.log", "text/plain", 120L), (attachment.Name, attachment.MediaType, attachment.ByteLength));
    }

    [Fact]
    public async Task Linha_com_cara_de_segredo_nao_chega_a_conversa()
    {
        await Start(WorkspaceSessionIds.Default, "Quais tecnologias o projeto usa?\napi_key = sk-abcdefghijklmnopqrstuvwxyz0123456789ABCD");

        Assert.DoesNotContain("abcdefghijklmnopqrstuvwxyz", Messages()[0].Text);
    }

    [Fact]
    public async Task Pedido_que_continua_um_turno_grava_so_a_resposta()
    {
        await Start(WorkspaceSessionIds.Default);

        var record = await Start(WorkspaceSessionIds.Default, continues: true);

        var messages = Messages();
        Assert.Equal(3, messages.Count);
        Assert.Equal(record.Id, messages[^1].BootId);
        Assert.Single(messages, message => message.Role == WorkspaceSessionRoles.User);
    }

    [Fact]
    public async Task Interrompido_grava_o_turno_e_a_retomada_so_acrescenta_a_resposta()
    {
        var interrupted = await Interrupted(WorkspaceSessionIds.Default);
        Assert.Equal(BootStates.Interrupted, interrupted.State);
        Assert.Equal([WorkspaceSessionRoles.User, WorkspaceSessionRoles.Assistant], Messages().Select(message => message.Role));
        Assert.Equal(interrupted.Id, Messages()[1].BootId);

        var recovered = await _boot.ResumeAsync(_projectId, interrupted.Id, CancellationToken.None);

        var messages = Messages();
        Assert.Equal(3, messages.Count);
        Assert.Equal(recovered.Id, messages[2].BootId);
        Assert.Equal(WorkspaceSessionRoles.Assistant, messages[2].Role);
        Assert.Equal(WorkspaceSessionIds.Default, recovered.SessionId);
    }

    [Fact]
    public async Task Retomada_de_pedido_que_nao_deixou_turno_grava_pergunta_e_resposta()
    {
        // O Boot de origem veio de fora de uma conversa (ou a queda o deixou sem turno): a retomada na conversa aberta traz a pergunta junto.
        var interrupted = await Interrupted(null);
        Assert.Empty(Messages());

        var recovered = await _boot.ResumeAsync(_projectId, interrupted.Id, CancellationToken.None, sessionId: WorkspaceSessionIds.Default);

        Assert.Equal([WorkspaceSessionRoles.User, WorkspaceSessionRoles.Assistant], Messages().Select(message => message.Role));
        Assert.Equal(Question, Messages()[0].Text);
        Assert.Equal(recovered.Id, Messages()[1].BootId);
    }

    [Fact]
    public async Task O_mesmo_Boot_nunca_entra_duas_vezes()
    {
        var record = await Start(WorkspaceSessionIds.Default);

        new BootTurnRecorder(_sessions).Record(record);
        new BootTurnRecorder(_sessions).Record(record);

        Assert.Equal(2, Messages().Count);
    }

    [Fact]
    public async Task Conversa_apagada_nao_falha_o_Boot()
    {
        var created = _sessions.Create(_projectId);
        _sessions.Delete(_projectId, created.SessionId);

        var record = await Start(created.SessionId);

        Assert.Equal(BootStates.Completed, record.State);
        Assert.NotNull(record.Result);
    }

    [Fact]
    public async Task Preparo_do_projeto_nao_e_turno_de_conversa()
    {
        await _boot.StartProjectAsync(_projectId, AutonomyLevel.Preparation, "ui", "test", CancellationToken.None);

        Assert.Empty(Messages());
    }
}
