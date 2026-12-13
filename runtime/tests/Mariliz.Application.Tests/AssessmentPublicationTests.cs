using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Publication;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Fase 8: publicar o resultado de uma avaliação no Jira, com prévia, confirmação por publicação e histórico. O Jira é um transporte de
// mentira que só guarda o que o motor tentou enviar: o Jira de verdade nunca é chamado, e o que ele faria com cada campo não é provado aqui.
public sealed class AssessmentPublicationTests : IDisposable
{
    private const string Password = "Zx9-senha/secreta&de teste";
    private static readonly string Token = "ghp_" + new string('a', 36);

    private const string Plan = """
        { "contract": "quality.plan.v1", "scenarios": [
          { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } } ] },
          { "id": "login", "title": "Entrar", "objective": "Entrar com a conta de teste", "criticality": "critical", "risk": "Ninguém acessa o sistema",
            "acceptance": [ "Vê a mensagem de boas-vindas" ], "writes": [ { "method": "POST", "path": "/login" } ], "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "fill", "target": { "by": "label", "value": "Senha" }, "secret": "password" },
            { "kind": "click", "target": { "by": "role", "role": "button", "value": "Entrar" } },
            { "kind": "wait_text", "text": "Bem-vinda" } ] } ] }
        """;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly FakeResolver _resolver = new();
    private readonly MemoryVault _vault = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeJira _jira = new();
    private readonly FakeConnectorTransport _reads = new();
    private readonly FakeWriteTransport _writes = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly WorkspaceAuthorizer _workspace;
    private readonly AssessmentPublicationService _publication;
    private readonly string _projectId;
    private string _integrationId = "";
    private string _assessmentId = "";

    public AssessmentPublicationTests()
    {
        _audit.Now = () => _clock.UtcNow;
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _reads.Handler = request => _jira.Respond(request);
        _service = new QualityAssessmentService(_workspace, new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), _secrets, _clock, _audit);
        _execution = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), _store, _secrets, _clock),
            new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
        _publication = Service(Hub(_writes));
    }

    public void Dispose() => _project.Dispose();

    private IntegrationHub Hub(IConnectorWriteTransport? writes)
    {
        var client = new ConnectorClient(_reads, _clock, (_, _) => Task.CompletedTask);
        var connectors = new ConnectorRegistry([new GitHubConnector(client), new JiraConnector(client, _clock, null, null, writes)]);
        return new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), _vault, connectors, _workspace, _clock, _audit);
    }

    private AssessmentPublicationService Service(IntegrationHub hub) =>
        new(_service, _store, new FilePublicationStore(_project.DataDir), hub.Projects, hub.Connections, hub.Connectors, _secrets, _clock, _audit);

    private async Task LinkJiraAsync(IntegrationHub hub, IReadOnlyDictionary<string, string>? extra = null)
    {
        var settings = new Dictionary<string, string> { ["site"] = FakeJira.Site, ["email"] = FakeJira.Email };
        foreach (var (name, value) in extra ?? new Dictionary<string, string>()) settings[name] = value;
        var connection = await hub.Connections.CreateAsync(IntegrationProviders.Jira, "Jira da equipe", settings, FakeJira.Token, CancellationToken.None);
        _integrationId = (await hub.Projects.LinkAsync(_projectId, connection.Id, "app", [DataKinds.Issues], CancellationToken.None)).Id;
    }

    private async Task NewAssessmentAsync()
    {
        _assessmentId = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;
    }

    private StoredPlan SetPlan()
    {
        var plan = _execution.SetPlan(_projectId, _assessmentId, JsonNode.Parse(Plan));
        Assert.True(plan.Accepted, string.Join("; ", plan.Problems.Select(problem => problem.Message)));
        return plan.Stored!;
    }

    private EvidenceRef Shot(string scenario, string name, int step, byte[]? bytes = null)
    {
        var stored = _store.WriteEvidenceImage(_projectId, _assessmentId, scenario, name, bytes ?? Png);
        return new EvidenceRef("ev-" + scenario + step, "screenshot", stored.File, stored.Sha256, stored.Bytes, step, _clock.UtcNow);
    }

    // Uma avaliação com o resultado gravado: "home" passou e "login" falhou, cada um com imagens. Montado direto, sem navegador.
    private async Task<ExecutionRecord> ResultAsync(string loginReason = "O texto «Bem-vinda» não apareceu.", string stepDetail = "O texto não apareceu na página.")
    {
        await NewAssessmentAsync();
        var plan = SetPlan();
        var scenarios = new List<ScenarioResult>
        {
            new("home", "Abrir o painel", ScenarioStates.Passed, null, null,
                [new StepResult(0, StepKinds.Open, StepStates.Done, null, null, 10), new StepResult(1, StepKinds.WaitVisible, StepStates.Done, null, null, 10)],
                [Shot("home", "02-screenshot.png", 1, [.. Png, 7])], []),
            new("login", "Entrar", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, loginReason,
                [new StepResult(0, StepKinds.Open, StepStates.Done, null, null, 10), new StepResult(1, StepKinds.Fill, StepStates.Done, null, null, 10),
                 new StepResult(2, StepKinds.Click, StepStates.Done, null, null, 10), new StepResult(3, StepKinds.WaitText, StepStates.Unmet, ExecutionCodes.ExpectationNotMet, stepDetail, 10)],
                [Shot("login", "03-screenshot.png", 2), Shot("login", "04-screenshot.png", 3, [.. Png, 9])], [])
        };
        var execution = new ExecutionRecord(ExecutionContract.Version, _assessmentId, "run-0123456789ab", plan.Hash, ExecutionStates.Finished, _clock.UtcNow,
            _clock.UtcNow.AddMinutes(2), null, scenarios, ExecutionTotals.Of(scenarios), ["Sem isolamento de rede."]);
        _store.SaveExecution(_projectId, _assessmentId, execution);
        return execution;
    }

    private string AssessmentFile(string name) =>
        Path.Combine(_project.DataDir, "projects", _projectId, "assessments", _assessmentId, name.Replace('/', Path.DirectorySeparatorChar));

    private PublicationOptions Options(bool summary = true, string[]? defects = null, string[]? images = null, string? task = "APP-12") =>
        new(_integrationId, task, summary, defects ?? ["login"], "Bug", images ?? []);

    private async Task<PublicationRecord> Ready(PublicationOptions? options = null)
    {
        await LinkJiraAsync(Hub(_writes));
        await ResultAsync();
        return _publication.Preview(_projectId, _assessmentId, options ?? Options());
    }

    private Task<PublicationRecord> Confirm(PublicationRecord preview, bool confirmed = true) =>
        _publication.ConfirmAsync(_projectId, _assessmentId, preview.Id, preview.PreviewHash, confirmed, CancellationToken.None);

    private EngineException PreviewFails(PublicationOptions options) =>
        Assert.Throws<EngineException>(() => _publication.Preview(_projectId, _assessmentId, options));

    private static string TextOf(IEnumerable<RichBlock> blocks) => string.Join('\n', blocks.Select(block => block.Text + " " + string.Join(' ', block.Items ?? [])));

    private static async Task<EngineException> FailsWith(Func<Task> action, string code)
    {
        var error = await Assert.ThrowsAsync<EngineException>(action);
        Assert.Equal(code, error.Code);
        return error;
    }

    [Fact]
    public async Task A_previa_mostra_o_que_vai_sem_chamar_o_jira_e_fica_gravada()
    {
        var preview = await Ready();

        Assert.Equal(PublicationStates.Previewed, preview.State);
        Assert.Empty(_writes.Requests);
        var summary = preview.Items.Single(item => item.Id == "summary");
        var defect = preview.Items.Single(item => item.Id == "defect:login");
        Assert.Equal((PublicationItemKinds.Comment, "APP-12"), (summary.Kind, summary.Destination));
        Assert.Equal((PublicationItemKinds.Issue, "APP", "Bug"), (defect.Kind, defect.Destination, defect.IssueType));
        Assert.Equal("[QA] Entrar", defect.Title);
        Assert.Contains("1 passaram, 1 falharam", TextOf(summary.Body), StringComparison.Ordinal);
        Assert.Contains("O texto «Bem-vinda» não apareceu.", TextOf(defect.Body), StringComparison.Ordinal);
        Assert.Contains("Critério: Vê a mensagem de boas-vindas", TextOf(defect.Body), StringComparison.Ordinal);
        Assert.Contains("Criticidade: crítica", TextOf(defect.Body), StringComparison.Ordinal);
        // O passo vem do plano aprovado e o valor digitado fica de fora.
        Assert.Contains("preencher «Senha»", TextOf(defect.Body), StringComparison.Ordinal);
        Assert.Equal(["spock-qa"], defect.Labels);
        Assert.Equal("acme.atlassian.net", preview.Destination.Site);
        Assert.All(preview.Items, item => Assert.Equal(PublicationItemStates.Pending, item.State));

        var stored = Assert.Single(_publication.List(_projectId, _assessmentId));
        Assert.Equal(preview.Id, stored.Id);
        Assert.Equal(preview.PreviewHash, stored.PreviewHash);
    }

    [Fact]
    public async Task A_previa_e_deterministica_e_a_nova_substitui_a_que_ninguem_confirmou()
    {
        var first = await Ready();
        var second = _publication.Preview(_projectId, _assessmentId, Options());

        Assert.Equal(first.PreviewHash, second.PreviewHash);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(second.Id, Assert.Single(_publication.List(_projectId, _assessmentId)).Id);
        var other = _publication.Preview(_projectId, _assessmentId, Options(summary: false));
        Assert.NotEqual(first.PreviewHash, other.PreviewHash);
    }

    [Fact]
    public async Task Sem_confirmacao_nada_sai()
    {
        var preview = await Ready();

        await FailsWith(() => Confirm(preview, confirmed: false), PublicationErrors.NotConfirmed);
        await FailsWith(() => _publication.ConfirmAsync(_projectId, _assessmentId, preview.Id, new string('0', 64), true, CancellationToken.None), PublicationErrors.PreviewChanged);
        await FailsWith(() => _publication.ConfirmAsync(_projectId, _assessmentId, "pub-000000000000", preview.PreviewHash, true, CancellationToken.None), PublicationErrors.NotFound);

        Assert.Empty(_writes.Requests);
        Assert.Equal(PublicationStates.Previewed, Assert.Single(_publication.List(_projectId, _assessmentId)).State);
        Assert.DoesNotContain(_audit.Entries, entry => entry.Action == AuditActions.QualityPublicationConfirmed);
    }

    [Fact]
    public async Task A_confirmacao_envia_o_comentario_e_o_defeito_com_o_texto_da_previa_e_registra_o_que_voltou()
    {
        var preview = await Ready();

        var done = await Confirm(preview);

        Assert.Equal(PublicationStates.Published, done.State);
        var comment = Assert.Single(_writes.Comments);
        Assert.Equal("https://acme.atlassian.net/rest/api/3/issue/APP-12/comment", comment.Url.ToString());
        Assert.Equal("Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{FakeJira.Email}:{FakeJira.Token}")), comment.Headers["Authorization"]);
        var adf = JsonNode.Parse(comment.JsonBody!)!["body"]!;
        Assert.Equal("doc", adf["type"]!.GetValue<string>());
        Assert.Equal("Spock Studio: avaliação do sistema", adf["content"]![0]!["content"]![0]!["text"]!.GetValue<string>());

        var created = JsonNode.Parse(Assert.Single(_writes.Created).JsonBody!)!["fields"]!;
        Assert.Equal("APP", created["project"]!["key"]!.GetValue<string>());
        Assert.Equal("Bug", created["issuetype"]!["name"]!.GetValue<string>());
        Assert.Equal("[QA] Entrar", created["summary"]!.GetValue<string>());
        Assert.Equal("spock-qa", created["labels"]![0]!.GetValue<string>());
        Assert.Empty(_writes.Attachments);

        var summary = done.Items.Single(item => item.Id == "summary");
        var defect = done.Items.Single(item => item.Id == "defect:login");
        Assert.Equal(("APP-12", "https://acme.atlassian.net/browse/APP-12?focusedCommentId=10001"), (summary.Result!.Key, summary.Result.Url));
        Assert.Equal(("APP-101", "https://acme.atlassian.net/browse/APP-101"), (defect.Result!.Key, defect.Result.Url));
        Assert.Equal(_clock.UtcNow, done.ConfirmedAt);

        var history = Assert.Single(_publication.List(_projectId, _assessmentId));
        Assert.Equal(PublicationStates.Published, history.State);
        Assert.Equal("APP-101", history.Items.Single(item => item.Id == "defect:login").Result!.Key);
    }

    [Fact]
    public async Task A_auditoria_registra_a_confirmacao_antes_do_envio_e_o_desfecho_com_as_chaves_sem_o_texto()
    {
        var preview = await Ready();

        await Confirm(preview);

        var actions = _audit.Entries.Select(entry => entry.Action).Where(action => action.StartsWith("quality.publication", StringComparison.Ordinal)).ToList();
        Assert.Equal([AuditActions.QualityPublicationConfirmed, AuditActions.QualityPublicationFinished], actions);
        var finished = _audit.Entries.Single(entry => entry.Action == AuditActions.QualityPublicationFinished).Detail;
        Assert.Contains("APP-101", finished, StringComparison.Ordinal);
        Assert.Contains("https://acme.atlassian.net/browse/APP-101", finished, StringComparison.Ordinal);
        Assert.Contains("\"state\":\"published\"", finished.Replace(" ", ""), StringComparison.Ordinal);
        Assert.DoesNotContain("Bem-vinda", finished, StringComparison.Ordinal);
        Assert.DoesNotContain(FakeJira.Token, string.Join('\n', _audit.Entries.Select(entry => entry.Detail)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_confirmacao_vale_so_para_aquela_publicacao()
    {
        var preview = await Ready();
        await Confirm(preview);
        var sent = _writes.Requests.Count;

        await FailsWith(() => Confirm(preview), PublicationErrors.AlreadyUsed);
        Assert.Equal(sent, _writes.Requests.Count);

        // O mesmo conteúdo, numa prévia nova, já está publicado: aparece como duplicado e não sai de novo.
        var again = _publication.Preview(_projectId, _assessmentId, Options());
        Assert.All(again.Items, item => Assert.Equal(PublicationItemStates.Duplicate, item.State));
        Assert.Contains("APP-101", again.Items.Single(item => item.Id == "defect:login").Result!.Message, StringComparison.Ordinal);
        await FailsWith(() => Confirm(again), PublicationErrors.NothingToSend);
        Assert.Equal(sent, _writes.Requests.Count);
    }

    [Fact]
    public async Task Segredo_nunca_sai_nem_a_senha_de_teste_nem_um_formato_de_chave()
    {
        await LinkJiraAsync(Hub(_writes));
        await NewAssessmentAsync();
        _service.SetCredentials(_projectId, _assessmentId, "ana.teste@exemplo.test", Password);
        var plan = SetPlan();
        // O resultado carrega a senha e uma chave onde o executor não as tinha trocado: a publicação é a segunda barreira.
        var scenarios = new List<ScenarioResult>
        {
            new("login", "Entrar", ScenarioStates.Failed, ExecutionCodes.ExpectationNotMet, $"A página mostrou {Password} e o token {Token}.",
                [new StepResult(3, StepKinds.WaitText, StepStates.Unmet, ExecutionCodes.ExpectationNotMet, $"Header Authorization com {Password}", 10)], [], [])
        };
        _store.SaveExecution(_projectId, _assessmentId, new ExecutionRecord(ExecutionContract.Version, _assessmentId, "run-0123456789ab", plan.Hash,
            ExecutionStates.Finished, _clock.UtcNow, _clock.UtcNow.AddMinutes(1), null, scenarios, ExecutionTotals.Of(scenarios), []));

        var preview = _publication.Preview(_projectId, _assessmentId, Options());

        var everything = string.Join('\n', preview.Items.Select(item => item.Title + "\n" + TextOf(item.Body)));
        Assert.DoesNotContain(Password, everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, everything, StringComparison.Ordinal);
        Assert.Contains("[segredo omitido]", everything, StringComparison.Ordinal);
        Assert.True(preview.Items.Sum(item => item.Redactions) > 0);
        Assert.Contains(preview.Warnings, warning => warning.Contains("omitido", StringComparison.Ordinal));

        await Confirm(preview);

        Assert.DoesNotContain(Password, _writes.Everything, StringComparison.Ordinal);
        Assert.DoesNotContain(Token, _writes.Everything, StringComparison.Ordinal);
        Assert.DoesNotContain("ana.teste@exemplo.test:" + Password, _writes.Everything, StringComparison.Ordinal);
        // O redator não destrói o resto do texto.
        Assert.Contains("[QA] Entrar", _writes.Everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Sem_a_senha_na_memoria_a_barreira_por_formato_ainda_tira_a_chave()
    {
        await LinkJiraAsync(Hub(_writes));
        await ResultAsync($"Vazou {Token} aqui.");

        var preview = _publication.Preview(_projectId, _assessmentId, Options());
        await Confirm(preview);

        Assert.DoesNotContain(Token, _writes.Everything, StringComparison.Ordinal);
        Assert.Contains("[segredo omitido]", _writes.Everything, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Imagem_so_sai_se_a_pessoa_marcou_e_so_a_que_o_resultado_registrou()
    {
        await LinkJiraAsync(Hub(_writes));
        var execution = await ResultAsync();
        var shots = execution.Scenarios.Single(scenario => scenario.ScenarioId == "login").Evidence;

        var without = _publication.Preview(_projectId, _assessmentId, Options());
        Assert.All(without.Items, item => Assert.Empty(item.Images));
        await Confirm(without);
        Assert.Empty(_writes.Attachments);

        // Marcando uma só: só ela sai, no defeito do cenário dela, com o nome e o tipo certos. O resumo muda e o comentário não é duplicado.
        var marked = _publication.Preview(_projectId, _assessmentId, Options(summary: false, images: [shots[0].File]));
        var image = Assert.Single(marked.Items.Single().Images);
        Assert.Equal(shots[0].Sha256, image.Sha256);
        var done = await Confirm(marked);
        var upload = Assert.Single(_writes.Attachments);
        Assert.Equal("spock-login-03-screenshot.png", upload.Upload!.FileName);
        Assert.Equal("image/png", upload.Upload.ContentType);
        Assert.Equal(Png, upload.Upload.Content);
        Assert.Equal("no-check", upload.Headers["X-Atlassian-Token"]);
        Assert.Equal(PublicationImageStates.Sent, done.Items.Single().Images.Single().State);
        Assert.EndsWith($"/rest/api/3/issue/{done.Items.Single().Result!.Key}/attachments", upload.Url.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Imagem_que_o_resultado_nao_registrou_ou_que_mudou_no_disco_e_recusada_sem_enviar_nada()
    {
        await LinkJiraAsync(Hub(_writes));
        var execution = await ResultAsync();
        var shot = execution.Scenarios.Single(scenario => scenario.ScenarioId == "login").Evidence[0];

        Assert.Equal(PublicationErrors.ImageUnknown, PreviewFails(Options(images: ["evidence/login/99-screenshot.png"])).Code);
        Assert.Equal(PublicationErrors.ImageUnknown, PreviewFails(Options(images: ["../../assessment.json"])).Code);

        // O arquivo mudou depois do resultado: não confere com o hash e não sai.
        File.WriteAllBytes(AssessmentFile(shot.File), [1, 2, 3]);
        Assert.Equal(PublicationErrors.ImageUnknown, PreviewFails(Options(images: [shot.File])).Code);
        Assert.Empty(_writes.Requests);
    }

    [Fact]
    public async Task Imagem_de_um_cenario_que_nao_vai_ao_jira_so_cabe_no_resumo()
    {
        await LinkJiraAsync(Hub(_writes));
        var execution = await ResultAsync();
        var homeShot = execution.Scenarios.Single(scenario => scenario.ScenarioId == "home").Evidence[0];

        // Sem o resumo, a imagem do cenário que passou não tem onde ser anexada.
        Assert.Equal(PublicationErrors.ImageWithoutTarget, PreviewFails(Options(summary: false, images: [homeShot.File])).Code);

        var withSummary = _publication.Preview(_projectId, _assessmentId, Options(images: [homeShot.File]));
        Assert.Single(withSummary.Items.Single(item => item.Id == "summary").Images);
        Assert.Empty(withSummary.Items.Single(item => item.Id == "defect:login").Images);
    }

    [Fact]
    public async Task A_falha_do_jira_deixa_a_previa_e_o_historico_e_nao_toca_na_avaliacao()
    {
        var preview = await Ready();
        var assessmentBefore = File.ReadAllText(AssessmentFile("assessment.json"));
        var executionBefore = File.ReadAllText(AssessmentFile("execution.json"));
        _writes.Handler = _ => FakeWriteTransport.Status(403, """{"errorMessages":["texto do provedor com dados"]}""");

        var done = await Confirm(preview);

        Assert.Equal(PublicationStates.Failed, done.State);
        Assert.Equal("INTEGRATION_FORBIDDEN", done.Code);
        Assert.Contains("write:jira-work", done.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("texto do provedor", done.Message, StringComparison.Ordinal);
        var summary = done.Items.Single(item => item.Id == "summary");
        Assert.Equal(PublicationItemStates.Failed, summary.State);
        // A prévia continua inteira no histórico, com o que ia ser enviado, e o item seguinte nem foi tentado.
        Assert.Contains("Spock Studio: avaliação do sistema", TextOf(summary.Body), StringComparison.Ordinal);
        Assert.Equal(PublicationItemStates.NotSent, done.Items.Single(item => item.Id == "defect:login").State);
        Assert.Single(_writes.Requests);

        var stored = Assert.Single(_publication.List(_projectId, _assessmentId));
        Assert.Equal(PublicationStates.Failed, stored.State);
        Assert.Equal(TextOf(summary.Body), TextOf(stored.Items.Single(item => item.Id == "summary").Body));
        Assert.Equal(assessmentBefore, File.ReadAllText(AssessmentFile("assessment.json")));
        Assert.Equal(executionBefore, File.ReadAllText(AssessmentFile("execution.json")));
        Assert.Contains("\"state\":\"failed\"", _audit.Entries.Single(entry => entry.Action == AuditActions.QualityPublicationFinished).Detail.Replace(" ", ""), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(401, "INTEGRATION_AUTH_FAILED")]
    [InlineData(404, "INTEGRATION_RESOURCE_NOT_FOUND")]
    [InlineData(429, "INTEGRATION_RATE_LIMITED")]
    [InlineData(400, "INTEGRATION_WRITE_REJECTED")]
    [InlineData(503, "INTEGRATION_WRITE_UNCERTAIN")]
    public async Task Cada_recusa_do_jira_vira_um_motivo_em_portugues_sem_o_texto_do_provedor(int status, string code)
    {
        var preview = await Ready();
        _writes.Handler = _ => FakeWriteTransport.Status(status, """{"errors":{"issuetype":"texto secreto do provedor"}}""");

        var done = await Confirm(preview);

        Assert.Equal(PublicationStates.Failed, done.State);
        Assert.Equal(code, done.Code);
        Assert.DoesNotContain("secreto", done.Message, StringComparison.Ordinal);
        Assert.Single(_writes.Requests);
    }

    [Fact]
    public async Task O_corte_da_rede_nao_repete_o_envio_e_manda_conferir_no_jira()
    {
        var preview = await Ready();
        _writes.Failure = new ConnectorTransportException("HttpRequestException");

        var done = await Confirm(preview);

        Assert.Equal("INTEGRATION_WRITE_UNCERTAIN", done.Code);
        Assert.Contains("Confira no Jira", done.Message, StringComparison.Ordinal);
        Assert.Single(_writes.Requests);
    }

    [Fact]
    public async Task Um_item_que_falha_depois_do_primeiro_deixa_o_estado_parcial_com_o_que_ja_saiu()
    {
        var preview = await Ready();
        _writes.Handler = request => request.Url.AbsolutePath == "/rest/api/3/issue"
            ? FakeWriteTransport.Status(400, """{"errors":{"customfield_10020":"texto do provedor"}}""")
            : FakeWriteTransport.Status(201, """{"id":"10001"}""");

        var done = await Confirm(preview);

        Assert.Equal(PublicationStates.Partial, done.State);
        Assert.Equal(PublicationItemStates.Sent, done.Items.Single(item => item.Id == "summary").State);
        var defect = done.Items.Single(item => item.Id == "defect:login");
        Assert.Equal(PublicationItemStates.Failed, defect.State);
        Assert.Contains("customfield_10020", defect.Result!.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("texto do provedor", defect.Result.Message, StringComparison.Ordinal);

        // Publicar de novo não duplica o comentário que já saiu: só o defeito volta a ser pendente.
        var retry = _publication.Preview(_projectId, _assessmentId, Options());
        Assert.Equal(PublicationItemStates.Duplicate, retry.Items.Single(item => item.Id == "summary").State);
        Assert.Equal(PublicationItemStates.Pending, retry.Items.Single(item => item.Id == "defect:login").State);
    }

    [Fact]
    public async Task Imagem_que_nao_anexou_deixa_o_estado_parcial_e_o_item_criado_continua_valendo()
    {
        await LinkJiraAsync(Hub(_writes));
        var execution = await ResultAsync();
        var shots = execution.Scenarios.Single(scenario => scenario.ScenarioId == "login").Evidence;
        var preview = _publication.Preview(_projectId, _assessmentId, Options(summary: false, images: [shots[0].File, shots[1].File]));
        var original = _writes.Handler;
        _writes.Handler = request => request.Upload is not null ? FakeWriteTransport.Status(403) : original(request);

        var done = await Confirm(preview);

        Assert.Equal(PublicationStates.Partial, done.State);
        var item = done.Items.Single();
        Assert.Equal(PublicationItemStates.Sent, item.State);
        Assert.Equal([PublicationImageStates.Failed, PublicationImageStates.NotSent], item.Images.Select(image => image.State));
        Assert.Equal(2, _writes.Requests.Count);
    }

    [Fact]
    public async Task Se_o_resultado_mudou_depois_da_previa_nada_e_enviado()
    {
        var preview = await Ready();
        var execution = _execution.GetExecution(_projectId, _assessmentId)!;
        _store.SaveExecution(_projectId, _assessmentId, execution with { RunId = "run-ffffffffffff" });

        var error = await FailsWith(() => Confirm(preview), PublicationErrors.PreviewChanged);

        Assert.Contains("Nada foi enviado", error.Message, StringComparison.Ordinal);
        Assert.Empty(_writes.Requests);
        Assert.Equal(PublicationStates.Failed, _publication.List(_projectId, _assessmentId).Single().State);
    }

    [Fact]
    public async Task Sem_escrita_a_tela_diz_o_motivo_e_nada_e_enviado()
    {
        var readOnly = Hub(null);
        await LinkJiraAsync(readOnly);
        await ResultAsync();
        var service = Service(readOnly);

        var target = Assert.Single(service.Targets(_projectId));

        Assert.False(target.Writable);
        Assert.Contains("não publica", target.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<EngineException>(() => service.Preview(_projectId, _assessmentId, Options()));
        Assert.Equal(PublicationErrors.NotAllowed, error.Code);
        Assert.Empty(_writes.Requests);
    }

    [Fact]
    public void O_login_com_a_conta_so_le_e_o_conector_diz_isso()
    {
        var connector = new JiraConnector(new ConnectorClient(_reads, _clock), _clock, null, null, _writes);

        var ability = connector.Ability(new Dictionary<string, string> { ["site"] = FakeJira.Site, ["accessMode"] = "oauth" });

        Assert.False(ability.Allowed);
        Assert.Contains("write:jira-work", ability.Reason, StringComparison.Ordinal);
        Assert.True(connector.Ability(new Dictionary<string, string> { ["site"] = FakeJira.Site, ["accessMode"] = "scoped" }).Allowed);
        Assert.True(connector.Ability(new Dictionary<string, string> { ["site"] = FakeJira.Site }).Allowed);
        Assert.Contains("write:jira-work", JiraConnector.PublishScopes);
        Assert.DoesNotContain("write:jira-work", JiraConnector.RequiredScopes);
        Assert.Equal(JiraConnector.PublishScopes, connector.Descriptor.ScopedToken!.PublishScopes);
    }

    [Fact]
    public async Task O_destino_lista_o_projeto_o_site_e_o_escopo_que_falta_conferir()
    {
        await LinkJiraAsync(Hub(_writes), new Dictionary<string, string> { ["accessMode"] = "scoped" });

        var target = Assert.Single(_publication.Targets(_projectId));

        Assert.Equal(("acme.atlassian.net", "APP", "scoped", true), (target.Site, target.ProjectKey, target.AccessMode, target.Writable));
        Assert.Equal(["write:jira-work"], target.RequiredScopes);
    }

    [Fact]
    public async Task O_token_com_escopos_escreve_pelo_gateway_e_o_clasico_pelo_site()
    {
        // O gateway endereça o site pelo identificador da nuvem, que a leitura do conector já sabe buscar sem credencial.
        await LinkJiraAsync(Hub(_writes), new Dictionary<string, string> { ["accessMode"] = "scoped" });
        await ResultAsync();
        var preview = _publication.Preview(_projectId, _assessmentId, Options(defects: []));

        await Confirm(preview);

        Assert.Equal($"https://api.atlassian.com/ex/jira/{FakeJira.CloudId}/rest/api/3/issue/APP-12/comment", Assert.Single(_writes.Requests).Url.ToString());
    }

    [Fact]
    public async Task Escolhas_invalidas_sao_recusadas_antes_de_montar_a_previa()
    {
        await LinkJiraAsync(Hub(_writes));
        await ResultAsync();

        Assert.Equal(PublicationErrors.TaskRequired, PreviewFails(Options(task: null)).Code);
        Assert.Equal(PublicationErrors.TaskInvalid, PreviewFails(Options(task: "app 12")).Code);
        Assert.Equal(PublicationErrors.ScenarioPassed, PreviewFails(Options(defects: ["home"])).Code);
        Assert.Equal(PublicationErrors.ScenarioUnknown, PreviewFails(Options(defects: ["nao-existe"])).Code);
        Assert.Equal(PublicationErrors.NothingSelected, PreviewFails(Options(summary: false, defects: [])).Code);
        Assert.Equal(PublicationErrors.TooManyImages, PreviewFails(Options(images: [.. Enumerable.Range(0, 11).Select(index => $"evidence/login/{index:00}-screenshot.png")])).Code);
        Assert.Equal(PublicationErrors.IssueTypeInvalid, PreviewFails(Options() with { IssueType = new string('x', 80) }).Code);
        Assert.Empty(_writes.Requests);
    }

    [Fact]
    public async Task Avaliacao_sem_resultado_nao_publica()
    {
        await LinkJiraAsync(Hub(_writes));
        await NewAssessmentAsync();

        Assert.Equal(PublicationErrors.NoResult, PreviewFails(Options()).Code);
    }

    [Fact]
    public async Task A_integracao_de_outro_projeto_nao_existe_para_este()
    {
        await LinkJiraAsync(Hub(_writes));
        await ResultAsync();

        Assert.Equal("INTEGRATION_NOT_FOUND", PreviewFails(Options() with { IntegrationId = "pint-000000000000" }).Code);
    }

    [Fact]
    public async Task Um_envio_que_a_queda_do_motor_deixou_no_meio_aparece_como_desconhecido_e_manda_conferir()
    {
        var preview = await Ready();
        // Como o disco ficaria se o motor fosse encerrado depois de gravar «enviando» e antes do desfecho.
        new FilePublicationStore(_project.DataDir).Save(preview with { State = PublicationStates.Sending, ConfirmedAt = _clock.UtcNow });

        var listed = Assert.Single(_publication.List(_projectId, _assessmentId));

        Assert.Equal(PublicationStates.Unknown, listed.State);
        Assert.Equal(PublicationErrors.Interrupted, listed.Code);
        Assert.Contains("Confira no Jira", listed.Message, StringComparison.Ordinal);
        Assert.All(listed.Items, item => Assert.Equal(PublicationItemStates.NotSent, item.State));
        await FailsWith(() => Confirm(preview), PublicationErrors.AlreadyUsed);
        Assert.Empty(_writes.Requests);
    }

    [Fact]
    public async Task Apagar_a_avaliacao_apaga_o_historico_e_uma_nova_execucao_nao()
    {
        var preview = await Ready();
        await Confirm(preview);
        var folder = AssessmentFile("publications");
        Assert.Single(Directory.GetFiles(folder));

        _store.ClearExecution(_projectId, _assessmentId);
        Assert.Single(Directory.GetFiles(folder));

        _store.Delete(_projectId, _assessmentId);
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Um_arquivo_de_historico_que_diz_outra_avaliacao_e_ignorado()
    {
        var preview = await Ready();
        var forged = AssessmentFile("publications/pub-aaaaaaaaaaaa.json");
        File.WriteAllText(forged, System.Text.Json.JsonSerializer.Serialize(preview with { Id = "pub-aaaaaaaaaaaa", AssessmentId = "asm-aaaaaaaaaaaa" }, IntegrationJson.Options));

        var listed = _publication.List(_projectId, _assessmentId);

        Assert.Equal(preview.Id, Assert.Single(listed).Id);
    }

    [Fact]
    public void O_protocolo_expoe_so_a_interface_e_confirmar_e_lento()
    {
        Assert.All(ProtocolMethods.QualityPublication, method => Assert.StartsWith("quality.publication.", method, StringComparison.Ordinal));
        Assert.Contains(ProtocolMethods.QualityPublicationConfirm, ProtocolMethods.Slow);
        Assert.DoesNotContain(ProtocolMethods.QualityPublicationPreview, ProtocolMethods.Slow);
        // Nenhum entra no catálogo do Boot, que é o que as IDEs enxergam.
        Assert.DoesNotContain(Mariliz.Application.Boot.CapabilityCatalog.All.SelectMany(capability => capability.Methods),
            method => method.StartsWith("quality.publication.", StringComparison.Ordinal));
    }

    [Fact]
    public void O_motor_dos_MCPs_monta_o_conector_sem_transporte_de_escrita()
    {
        using var transport = new Mariliz.Infrastructure.Integrations.HttpsConnectorTransport();
        var hub = Mariliz.Infrastructure.Integrations.LocalIntegrationHub.Create(_project.DataDir, _workspace, _clock, transport);

        var connector = (IIssuePublisher)hub.Connectors.Require(IntegrationProviders.Jira);

        Assert.False(connector.Ability(new Dictionary<string, string> { ["site"] = FakeJira.Site }).Allowed);
    }

    [Fact]
    public async Task O_protocolo_responde_destinos_previa_confirmacao_e_historico_com_a_forma_das_fixtures()
    {
        await LinkJiraAsync(Hub(_writes));
        await ResultAsync();
        var session = new EngineSession("test", workspace: _workspace, qualityAssessment: _service, qualityExecution: _execution, qualityPublication: _publication);
        JsonNode Ask(string method, JsonObject args)
        {
            args["projectId"] = _projectId;
            var response = session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = args }.ToJsonString()).Response;
            Assert.Null(response["error"]);
            return response["result"]!;
        }
        static JsonNode Scrub(JsonNode node) => JsonNode.Parse(System.Text.RegularExpressions.Regex.Replace(
            System.Text.RegularExpressions.Regex.Replace(node.ToJsonString(), "(asm|pub|run)-[0-9a-f]{12}", "$1-000000000000"), "[0-9a-f]{64}", new string('0', 64)))!;

        var targets = Ask(ProtocolMethods.QualityPublicationTargets, new JsonObject());
        var preview = Ask(ProtocolMethods.QualityPublicationPreview, new JsonObject
        {
            ["assessmentId"] = _assessmentId, ["integrationId"] = _integrationId, ["taskKey"] = "APP-12", ["summary"] = true, ["issueType"] = "Bug",
            ["defectScenarioIds"] = new JsonArray("login"), ["imageFiles"] = new JsonArray()
        })["publication"]!;
        var confirmed = Ask(ProtocolMethods.QualityPublicationConfirm, new JsonObject
        {
            ["assessmentId"] = _assessmentId, ["publicationId"] = preview["id"]!.GetValue<string>(), ["previewHash"] = preview["previewHash"]!.GetValue<string>(), ["confirm"] = true
        });
        var list = Ask(ProtocolMethods.QualityPublicationList, new JsonObject { ["assessmentId"] = _assessmentId });

        Assert.Equal("APP-101", confirmed["publication"]!["items"]!.AsArray().Single(item => item!["id"]!.GetValue<string>() == "defect:login")!["result"]!["key"]!.GetValue<string>());
        GoldenFixtures.Check("quality-publication-targets", Scrub(targets));
        GoldenFixtures.Check("quality-publication-preview", Scrub(new JsonObject { ["publication"] = preview.DeepClone() }));
        GoldenFixtures.Check("quality-publication-confirm", Scrub(confirmed));
        GoldenFixtures.Check("quality-publication-list", Scrub(list));
    }
}
