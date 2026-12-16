using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.AiTools;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Application.Models;
using Mariliz.Application.Preflight;
using Mariliz.Application.Protocol;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// EP-8: a pré-checagem de integrações e permissões. Jira e GitHub são servidores falsos (não há credencial real): o que se prova é a
// lógica de decisão, o corte por propósito, o orçamento de tempo e o sigilo; que o GitHub e o Jira de verdade respondam assim não foi provado.
public sealed class PreflightTests : IDisposable
{
    private const string SignedToken = "SIGNED-TOKEN-77aa88bb";

    private readonly IntegrationHarness _h = new();
    private readonly Fixture _f;

    public PreflightTests() => _f = new Fixture(_h);

    public void Dispose() => _h.Dispose();

    private static PreflightCapability Cap(PreflightReport report, string id) => report.Capabilities.Single(item => item.Id == id);

    // ---- Jira --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Jira_com_tudo_liberado_confirma_item_comentarios_e_download_sem_abrir_o_endereco_assinado()
    {
        await _f.LinkJiraAsync();

        var report = await _f.CheckAsync(PreflightPurposes.Implement, key: "APP-1");

        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.JiraConnected).Status);
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.JiraReadItem).Status);
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.JiraReadComments).Status);
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.JiraReadAttachments).Status);
        // O conteúdo do anexo é pedido com teto de um byte, uma vez, e o redirecionamento assinado nunca é seguido.
        var request = Assert.Single(_f.Files.Requests);
        Assert.Equal(1, _f.Files.MaxBytes.Single());
        Assert.EndsWith("/attachment/content/10001", request.Url.AbsolutePath);
        var text = Everything(report);
        Assert.DoesNotContain(SignedToken, text);
        Assert.DoesNotContain(FakeJira.Token, text);
        Assert.DoesNotContain("media.atlassian.com", text);
    }

    // Defeito #3 da prova real: com o nível «Números e datas» (o padrão de um vínculo novo) a leitura no Jira funciona, mas o agente não
    // recebe o item. A pré-checagem dizia «ok» e o pedido avisava que não havia item nas fontes liberadas.
    [Theory]
    [InlineData(IdeLevel.None)]
    [InlineData(IdeLevel.Summary)]
    public async Task Nivel_da_ide_abaixo_de_items_nao_entrega_o_item_nem_comentarios_nem_anexos(IdeLevel level)
    {
        await _f.LinkJiraAsync(level);

        var report = await _f.CheckAsync(PreflightPurposes.Implement, key: "APP-1");

        foreach (var id in new[] { PreflightCapabilities.JiraReadItem, PreflightCapabilities.JiraReadComments, PreflightCapabilities.JiraReadAttachments })
        {
            var capability = Cap(report, id);
            Assert.Equal(PreflightStatus.Missing, capability.Status);
            Assert.Equal(PreflightReasons.IdeLevelTooLow, capability.Reason!.Code);
            Assert.Equal("connections", capability.Target);
            Assert.Contains("Serviços", capability.Fix);
        }
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.JiraConnected).Status);
        Assert.False(report.CanProceed);
        Assert.Contains(PreflightCapabilities.JiraReadItem, report.Blocking);
        // O nível não é mudado pelo Spock: quem decide é a pessoa.
        Assert.Equal(level, _f.IdeLevelOfJira());
    }

    [Fact]
    public async Task Nivel_items_entrega_o_item_mas_comentarios_e_anexos_pedem_full()
    {
        await _f.LinkJiraAsync(IdeLevel.Items);

        var implement = await _f.CheckAsync(PreflightPurposes.Implement, key: "APP-1");
        Assert.Equal(PreflightStatus.Ok, Cap(implement, PreflightCapabilities.JiraReadItem).Status);
        Assert.Equal(PreflightReasons.IdeLevelNeedsFull, Cap(implement, PreflightCapabilities.JiraReadComments).Reason!.Code);
        Assert.Equal(PreflightReasons.IdeLevelNeedsFull, Cap(implement, PreflightCapabilities.JiraReadAttachments).Reason!.Code);
        Assert.False(implement.CanProceed);

        // Para só ler tarefas, comentários e anexos apenas avisam.
        var read = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: "APP-1");
        Assert.Equal(PreflightStatus.Missing, Cap(read, PreflightCapabilities.JiraReadComments).Status);
        Assert.False(Cap(read, PreflightCapabilities.JiraReadComments).Required);
        Assert.True(read.CanProceed);
    }

    [Fact]
    public async Task Nivel_baixo_nao_esconde_uma_falta_mais_funda_como_a_credencial_recusada()
    {
        await _f.LinkJiraAsync(IdeLevel.Summary);
        _f.JiraOverride = _ => new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{}");

        var report = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: null);

        Assert.All(report.Capabilities, item => Assert.Equal(PreflightReasons.CredentialRejected, item.Reason!.Code));
    }

    [Fact]
    public async Task Anexo_proibido_vira_falta_obrigatoria_no_implement_e_so_aviso_no_read_tasks()
    {
        await _f.LinkJiraAsync();
        _f.Files.Handler = (_, _) => new AttachmentResponse(403, FakeConnectorTransport.Headers(), null);

        var implement = await _f.CheckAsync(PreflightPurposes.Implement, key: "APP-1");
        var attachments = Cap(implement, PreflightCapabilities.JiraReadAttachments);
        Assert.Equal(PreflightStatus.Missing, attachments.Status);
        Assert.Equal(PreflightReasons.PermissionDenied, attachments.Reason!.Code);
        Assert.True(attachments.Required);
        Assert.False(implement.CanProceed);
        Assert.Contains(PreflightCapabilities.JiraReadAttachments, implement.Blocking);

        var read = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: "APP-1");
        Assert.False(Cap(read, PreflightCapabilities.JiraReadAttachments).Required);
        Assert.True(read.CanProceed);
    }

    [Fact]
    public async Task Comentarios_proibidos_e_redirecionamento_para_fora_sao_faltas_com_motivo_proprio()
    {
        await _f.LinkJiraAsync();
        _f.JiraOverride = path => path.EndsWith("/comment", StringComparison.Ordinal) ? new ConnectorResponse(403, FakeConnectorTransport.Headers(), "{}") : null;
        _f.Files.Handler = (_, _) => new AttachmentResponse(303, FakeConnectorTransport.Headers(("Location", "https://evil.example.com/x?token=EVIL")), null);

        var report = await _f.CheckAsync(PreflightPurposes.Implement, key: "APP-1");

        Assert.Equal(PreflightReasons.PermissionDenied, Cap(report, PreflightCapabilities.JiraReadComments).Reason!.Code);
        Assert.Equal(PreflightReasons.RedirectRefused, Cap(report, PreflightCapabilities.JiraReadAttachments).Reason!.Code);
        Assert.DoesNotContain("evil.example.com", Everything(report));
    }

    [Fact]
    public async Task Projeto_sem_item_ou_sem_anexo_deixa_o_que_nao_deu_para_provar_como_nao_verificado()
    {
        await _f.LinkJiraAsync();
        _f.Issues.Clear();

        var empty = await _f.CheckAsync(PreflightPurposes.Implement, key: null);
        Assert.Equal(PreflightStatus.Ok, Cap(empty, PreflightCapabilities.JiraReadItem).Status);
        Assert.Equal(PreflightReasons.NoSample, Cap(empty, PreflightCapabilities.JiraReadComments).Reason!.Code);
        Assert.Equal(PreflightStatus.NotVerified, Cap(empty, PreflightCapabilities.JiraReadAttachments).Status);
        // Não verificado nunca bloqueia.
        Assert.True(empty.CanProceed || empty.Blocking.All(id => !id.StartsWith("jira.", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Credencial_recusada_do_jira_vale_para_tudo_e_limite_de_chamadas_so_nao_verifica()
    {
        await _f.LinkJiraAsync();
        _f.JiraOverride = _ => new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{}");
        var rejected = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: null);
        Assert.All(rejected.Capabilities, item => Assert.Equal(PreflightReasons.CredentialRejected, item.Reason!.Code));
        Assert.False(rejected.CanProceed);

        _f.JiraOverride = _ => new ConnectorResponse(429, FakeConnectorTransport.Headers(("retry-after", "5")), "{}");
        var limited = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: null);
        Assert.All(limited.Capabilities, item =>
        {
            Assert.Equal(PreflightStatus.NotVerified, item.Status);
            Assert.Equal(PreflightReasons.RateLimited, item.Reason!.Code);
        });
        Assert.True(limited.CanProceed);
    }

    [Fact]
    public async Task Sem_jira_vinculado_e_sem_fonte_de_tarefas_e_falta_mas_com_issues_do_github_nao_se_aplica()
    {
        var none = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: null);
        Assert.Equal(PreflightReasons.NoIntegration, Cap(none, PreflightCapabilities.JiraConnected).Reason!.Code);

        await _f.LinkGitHubAsync();
        var github = await _f.CheckAsync(PreflightPurposes.ReadTasks, key: null);
        Assert.Equal(PreflightStatus.NotApplicable, Cap(github, PreflightCapabilities.JiraConnected).Status);
        Assert.True(github.CanProceed);
    }

    // ---- GitHub ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Token_classico_com_repo_e_conta_com_push_confirma_branch_e_pr_e_a_aprovacao_fica_nao_verificada()
    {
        await _f.LinkGitHubAsync();

        var report = await _f.CheckAsync(PreflightPurposes.DeliverPr, key: null);

        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.GitRepositoryAccess).Status);
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.GitPush).Status);
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.GitOpenPullRequest).Status);
        var approve = Cap(report, PreflightCapabilities.GitApprovePullRequest);
        Assert.Equal(PreflightStatus.NotVerified, approve.Status);
        Assert.Equal(PreflightReasons.CannotVerifyWithoutWriting, approve.Reason!.Code);
        Assert.False(approve.Required);
        Assert.True(report.CanProceed);
        Assert.Contains(_f.GitHubPaths, path => path == "/user");
        Assert.DoesNotContain(FakeGitHub.Token, Everything(report));
        // Nenhuma chamada de escrita existe: o transporte só tem GET, e nada além de /user e do repositório foi lido.
        Assert.All(_f.GitHubPaths, path => Assert.True(path is "/user" || path.StartsWith("/repos/acme/app", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Token_sem_escopo_repo_conta_so_leitura_e_repositorio_invisivel_viram_faltas_distintas()
    {
        await _f.LinkGitHubAsync();

        _f.Scopes = "read:org, gist";
        var noScope = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);
        Assert.Equal(PreflightReasons.ScopeMissing, Cap(noScope, PreflightCapabilities.GitPush).Reason!.Code);
        Assert.Equal(PreflightReasons.ScopeMissing, Cap(noScope, PreflightCapabilities.GitOpenPullRequest).Reason!.Code);
        Assert.False(noScope.CanProceed);

        _f.Scopes = "repo";
        _f.Repo["permissions"] = new JsonObject { ["pull"] = true, ["push"] = false };
        var readOnly = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);
        Assert.Equal(PreflightStatus.Ok, Cap(readOnly, PreflightCapabilities.GitRepositoryAccess).Status);
        Assert.Equal(PreflightReasons.PermissionDenied, Cap(readOnly, PreflightCapabilities.GitPush).Reason!.Code);

        _f.GitHubOverride = path => path.StartsWith("/repos/", StringComparison.Ordinal) ? new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}") : null;
        var invisible = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);
        Assert.Equal(PreflightReasons.NotFound, Cap(invisible, PreflightCapabilities.GitRepositoryAccess).Reason!.Code);
        Assert.Equal(PreflightStatus.Missing, Cap(invisible, PreflightCapabilities.GitPush).Status);
        Assert.Contains(PreflightCapabilities.GitRepositoryAccess, invisible.Blocking);
    }

    [Fact]
    public async Task Token_de_acesso_refinado_nao_informa_escopos_e_a_escrita_fica_nao_verificada()
    {
        await _f.LinkGitHubAsync();
        _f.Scopes = null;

        var report = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);

        var push = Cap(report, PreflightCapabilities.GitPush);
        Assert.Equal(PreflightStatus.NotVerified, push.Status);
        Assert.Equal(PreflightReasons.TokenUnscoped, push.Reason!.Code);
        Assert.NotNull(push.Note);
        Assert.True(report.CanProceed);
    }

    [Fact]
    public async Task Repositorio_arquivado_e_sso_exigido_tem_motivo_proprio()
    {
        await _f.LinkGitHubAsync();
        _f.Repo["archived"] = true;
        var archived = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);
        Assert.Equal(PreflightReasons.Archived, Cap(archived, PreflightCapabilities.GitPush).Reason!.Code);

        _f.GitHubOverride = path => path.StartsWith("/repos/", StringComparison.Ordinal)
            ? new ConnectorResponse(403, FakeConnectorTransport.Headers(("x-github-sso", "required; url=https://github.com/orgs/acme/sso?token=SECRET")), "{}")
            : null;
        var sso = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);
        Assert.Equal(PreflightReasons.SsoRequired, Cap(sso, PreflightCapabilities.GitRepositoryAccess).Reason!.Code);
        Assert.DoesNotContain("SECRET", Everything(sso));
    }

    // ---- O corte por propósito ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Cada_proposito_confere_so_o_que_importa_para_ele()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();

        _f.GitHubPaths.Clear();
        var read = await _f.CheckAsync(PreflightPurposes.ReadTasks, "APP-1");
        Assert.All(read.Capabilities, item => Assert.Equal("jira", item.Group));
        Assert.DoesNotContain(_f.GitHubPaths, _ => true);

        var deliver = await _f.CheckAsync(PreflightPurposes.DeliverPr, null);
        Assert.DoesNotContain(deliver.Capabilities, item => item.Group is "jira" or "model");
        Assert.Contains(deliver.Capabilities, item => item.Id == PreflightCapabilities.HarnessPolicyHook && item.Required);

        var qa = await _f.CheckAsync(PreflightPurposes.Qa, "APP-1");
        Assert.DoesNotContain(qa.Capabilities, item => item.Group == "git");
        Assert.Contains(qa.Capabilities, item => item.Id == PreflightCapabilities.ModelJudge && item.Required);
    }

    [Fact]
    public async Task Varios_propositos_somam_as_capacidades_e_a_obrigatoriedade()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();

        var report = await _f.CheckAsync([PreflightPurposes.Implement, PreflightPurposes.DeliverPr], "APP-1");

        // O hook é só aviso no implement e obrigatório no deliver_pr: vale o mais forte.
        Assert.True(Cap(report, PreflightCapabilities.HarnessPolicyHook).Required);
        Assert.Contains(report.Capabilities, item => item.Id == PreflightCapabilities.JiraReadAttachments);
        Assert.Contains(report.Capabilities, item => item.Id == PreflightCapabilities.GitPush);
        Assert.Equal(2, report.Purposes.Count);
    }

    // ---- Modelo, agente, Harness -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sem_modelo_o_juiz_do_qa_e_obrigatorio_e_o_do_implement_so_avisa()
    {
        await _f.LinkJiraAsync();
        _f.Model = new ModelConnection(false, "", [], [], []);

        var qa = await _f.CheckAsync(PreflightPurposes.Qa, "APP-1");
        var judge = Cap(qa, PreflightCapabilities.ModelJudge);
        Assert.Equal(PreflightStatus.Missing, judge.Status);
        Assert.Equal(PreflightReasons.NoModel, judge.Reason!.Code);
        Assert.Equal("models", judge.Target);
        Assert.Contains(PreflightCapabilities.ModelJudge, qa.Blocking);

        await _f.LinkGitHubAsync();
        var implement = await _f.CheckAsync(PreflightPurposes.Implement, "APP-1");
        var workflow = Cap(implement, PreflightCapabilities.ModelWorkflow);
        Assert.Equal(PreflightStatus.Missing, workflow.Status);
        Assert.False(workflow.Required);
        Assert.DoesNotContain(PreflightCapabilities.ModelWorkflow, implement.Blocking);
    }

    [Theory]
    [InlineData("MODEL_AUTH_FAILED", PreflightStatus.Missing)]
    [InlineData("MODEL_RATE_LIMITED", PreflightStatus.Ok)]
    [InlineData("MODEL_UNAVAILABLE", PreflightStatus.Ok)]
    public async Task Chave_de_modelo_recusada_no_ultimo_teste_falta_mas_limite_e_provedor_fora_do_ar_nao(string code, string expected)
    {
        await _f.LinkJiraAsync();
        var openai = new ProviderConnection("openai", "OpenAI", true, true, "error", "vault", null,
            new ModelCheckError(code, "texto do provedor", DateTimeOffset.UnixEpoch), "m", []);
        _f.Model = new ModelConnection(true, "openai", [openai], [new ModelPurposeState(ModelPurposes.Workflow, "w", "d", "openai", "m", true),
            new ModelPurposeState(ModelPurposes.Judge, "j", "d", "openai", "m", true)], []);

        var judge = Cap(await _f.CheckAsync(PreflightPurposes.Qa, "APP-1"), PreflightCapabilities.ModelJudge);

        Assert.Equal(expected, judge.Status);
        if (expected == PreflightStatus.Missing)
        {
            Assert.Equal(PreflightReasons.CredentialRejected, judge.Reason!.Code);
            Assert.Equal("models", judge.Target);
            Assert.Contains("Modelos", judge.Fix, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Agente_hook_e_mcp_saem_do_estado_real_da_ide_do_harness_e_dos_programas()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();
        _f.Ides = [Ide(configured: true, noConnection: true)];
        _f.Tools = [new AiToolStatus("claude-code", "Claude Code", "claude", false, null, true)];
        _f.HookState = null;

        var report = await _f.CheckAsync([PreflightPurposes.Implement, PreflightPurposes.DeliverPr], "APP-1");

        Assert.Equal(PreflightReasons.McpNotRegistered, Cap(report, PreflightCapabilities.AgentMcp).Reason!.Code);
        Assert.Equal(PreflightReasons.NotInstalled, Cap(report, PreflightCapabilities.AgentCli).Reason!.Code);
        Assert.Equal(PreflightReasons.HookMissing, Cap(report, PreflightCapabilities.HarnessPolicyHook).Reason!.Code);
        Assert.Equal("harness", Cap(report, PreflightCapabilities.HarnessPolicyHook).Target);

        _f.Ides = [];
        _f.HookState = "modified";
        var other = await _f.CheckAsync([PreflightPurposes.Implement, PreflightPurposes.DeliverPr], "APP-1");
        Assert.Equal(PreflightReasons.NotPrepared, Cap(other, PreflightCapabilities.AgentMcp).Reason!.Code);
        Assert.Equal(PreflightReasons.HookModified, Cap(other, PreflightCapabilities.HarnessPolicyHook).Reason!.Code);

        _f.Ides = [Ide(configured: true, noConnection: false)];
        _f.Tools = [new AiToolStatus("claude-code", "Claude Code", "claude", true, "2.1.0", true)];
        _f.HookState = "intact";
        var good = await _f.CheckAsync([PreflightPurposes.Implement, PreflightPurposes.DeliverPr], "APP-1");
        Assert.Equal(PreflightStatus.Ok, Cap(good, PreflightCapabilities.AgentMcp).Status);
        Assert.Equal(PreflightStatus.Ok, Cap(good, PreflightCapabilities.AgentCli).Status);
        Assert.Contains("logado", Cap(good, PreflightCapabilities.AgentCli).Note);
        Assert.Equal(PreflightStatus.Ok, Cap(good, PreflightCapabilities.HarnessPolicyHook).Status);
    }

    [Fact]
    public async Task Harness_fora_da_base_so_avisa_e_diz_onde_resolver_sem_bloquear_a_execucao()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();
        _f.Versioning = (_, _) => Task.FromResult(new HarnessVersioning(HarnessVersioningStates.Missing, ["spock.yaml", ".mcp.json"], "texto do motor"));

        var report = await _f.CheckAsync(PreflightPurposes.Implement, "APP-1");

        var capability = Cap(report, PreflightCapabilities.HarnessVersioned);
        Assert.Equal(PreflightStatus.Missing, capability.Status);
        Assert.False(capability.Required);
        Assert.Equal(PreflightReasons.HarnessNotVersioned, capability.Reason!.Code);
        Assert.Equal("harness", capability.Target);
        Assert.Contains("Commite o Harness", capability.Fix);
        Assert.Equal("Faltam na base: spock.yaml, .mcp.json.", capability.Note);
        Assert.DoesNotContain(PreflightCapabilities.HarnessVersioned, report.Blocking);

        _f.Versioning = (_, _) => Task.FromResult(new HarnessVersioning(HarnessVersioningStates.Versioned, [], "ok"));
        Assert.Equal(PreflightStatus.Ok, Cap(await _f.CheckAsync(PreflightPurposes.Implement, "APP-1"), PreflightCapabilities.HarnessVersioned).Status);

        _f.Versioning = (_, _) => Task.FromResult(HarnessVersioningChecker.NotApplied);
        Assert.Equal(PreflightStatus.NotApplicable, Cap(await _f.CheckAsync(PreflightPurposes.Implement, "APP-1"), PreflightCapabilities.HarnessVersioned).Status);

        _f.Versioning = (_, _) => Task.FromResult(HarnessVersioning.Undetermined);
        Assert.Equal(PreflightStatus.NotVerified, Cap(await _f.CheckAsync(PreflightPurposes.Implement, "APP-1"), PreflightCapabilities.HarnessVersioned).Status);
    }

    [Fact]
    public async Task Sem_quem_leia_a_base_a_capacidade_do_harness_versionado_nem_aparece()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();

        var report = await _f.CheckAsync(PreflightPurposes.Implement, "APP-1");

        Assert.DoesNotContain(report.Capabilities, item => item.Id == PreflightCapabilities.HarnessVersioned);
    }

    // ---- Tempo e sigilo ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Chamada_pendurada_passa_do_teto_e_vira_nao_verificado_com_o_que_ja_foi_conferido()
    {
        await _f.LinkGitHubAsync();
        var budget = new PreflightBudget(TimeSpan.FromMilliseconds(150), TimeSpan.FromSeconds(10));
        _f.Hang = path => path.StartsWith("/repos/", StringComparison.Ordinal);

        var report = await _f.CheckAsync([PreflightPurposes.DeliverPr], null, budget);

        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.GitConnected).Status);
        var access = Cap(report, PreflightCapabilities.GitRepositoryAccess);
        Assert.Equal(PreflightStatus.NotVerified, access.Status);
        Assert.Equal(PreflightReasons.Timeout, access.Reason!.Code);
        Assert.Equal(PreflightReasons.Timeout, Cap(report, PreflightCapabilities.GitPush).Reason!.Code);
        Assert.True(report.Partial);
        Assert.True(report.CanProceed);
    }

    [Fact]
    public async Task Orcamento_total_estourado_devolve_parcial_em_vez_de_pendurar()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();
        var budget = new PreflightBudget(TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(300));
        _f.Hang = path => path == "/user";

        var started = DateTime.UtcNow;
        var report = await _f.CheckAsync([PreflightPurposes.Implement], "APP-1", budget);

        Assert.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(10));
        Assert.True(report.Partial);
        Assert.Equal(PreflightStatus.NotVerified, Cap(report, PreflightCapabilities.GitConnected).Status);
        // O que não dependia da chamada pendurada foi conferido.
        Assert.Equal(PreflightStatus.Ok, Cap(report, PreflightCapabilities.JiraReadItem).Status);
        Assert.Contains(PreflightText.Partial, report.Limitations);
    }

    [Fact]
    public async Task Projeto_nao_autorizado_e_propositos_invalidos_sao_recusados()
    {
        var service = _f.Service();
        await Assert.ThrowsAsync<EngineException>(() => service.CheckAsync("p-naoexiste0000", [PreflightPurposes.ReadTasks], null, CancellationToken.None));
        await Assert.ThrowsAsync<EngineException>(() => service.CheckAsync(_h.ProjectId, ["publicar"], null, CancellationToken.None));
        await Assert.ThrowsAsync<EngineException>(() => service.CheckAsync(_h.ProjectId, [], null, CancellationToken.None));
    }

    [Fact]
    public async Task Rota_recusa_parametros_hostis_com_erro_de_parametro()
    {
        var handler = new PreflightRequestHandler(_f.Service());
        async Task Call(JsonObject body) => await handler.HandleAsync(ProtocolMethods.IntegrationPreflight, new RequestParams(body), CancellationToken.None);

        await Assert.ThrowsAsync<ParamException>(() => Call(new JsonObject()));
        await Assert.ThrowsAsync<ParamException>(() => Call(new JsonObject { ["projectId"] = _h.ProjectId }));
        await Assert.ThrowsAsync<ParamException>(() => Call(new JsonObject { ["projectId"] = _h.ProjectId, ["purpose"] = "../../x" }));
        await Assert.ThrowsAsync<ParamException>(() => Call(new JsonObject { ["projectId"] = _h.ProjectId, ["purposes"] = new JsonArray(1, 2) }));
        await Assert.ThrowsAsync<ParamException>(() => Call(new JsonObject { ["projectId"] = _h.ProjectId, ["purposes"] = new JsonArray("qa", "qa", "qa", "qa", "qa") }));
        await Assert.ThrowsAsync<ParamException>(() => Call(new JsonObject { ["projectId"] = 12345, ["purpose"] = "qa" }));
    }

    // ---- O contrato que a interface lê ------------------------------------------------------------------------------------

    [Fact]
    public async Task Contrato_do_metodo_vira_a_fixture_golden_com_os_quatro_estados()
    {
        await _f.LinkJiraAsync();
        await _f.LinkGitHubAsync();
        // Um cenário de cada estado: Jira inteiro ok, anexo proibido (falta), escrita sem escopos informados (não verificado), tarefas do
        // GitHub não se aplicam só quando não há Jira; aqui o não-aplicável vem de um projeto só com GitHub (outro teste).
        _f.Files.Handler = (_, _) => new AttachmentResponse(403, FakeConnectorTransport.Headers(), null);
        _f.Scopes = null;
        _f.Model = new ModelConnection(false, "", [], [], []);

        var handler = new PreflightRequestHandler(_f.Service());
        var response = await handler.HandleAsync(ProtocolMethods.IntegrationPreflight, new RequestParams(new JsonObject
        {
            ["projectId"] = _h.ProjectId, ["purposes"] = new JsonArray("implement", "deliver_pr", "qa"), ["key"] = "APP-1"
        }), CancellationToken.None);

        var statuses = response["preflight"]!["capabilities"]!.AsArray().Select(item => item!["status"]!.GetValue<string>()).ToHashSet();
        Assert.Contains(PreflightStatus.Ok, statuses);
        Assert.Contains(PreflightStatus.Missing, statuses);
        Assert.Contains(PreflightStatus.NotVerified, statuses);
        GoldenFixtures.Check("integration-preflight", GoldenFixtures.Normalize(response, _h.ProjectId, _h.Project.Root));

        var text = response.ToJsonString();
        Assert.DoesNotContain(FakeJira.Token, text);
        Assert.DoesNotContain(FakeGitHub.Token, text);
    }

    // ---- Apoio -------------------------------------------------------------------------------------------------------------

    private static string Everything(PreflightReport report) => IntegrationJson.Node(report)!.ToJsonString();

    private static IdeDiagnostic Ide(bool configured, bool noConnection) => new(
        IdeIds.ClaudeCode, "Claude Code", configured, null, null, null, null, IdeContextStates.Unknown, new IdeDenials(0, null, null, []),
        noConnection ? [new IdeDivergence(IdeDivergenceCodes.NoConnection, "sem servidor")] : [], IdeEndOfTurnModes.Suggested);

    private sealed class FakeAttachments : IAttachmentTransport
    {
        public List<ConnectorRequest> Requests { get; } = [];
        public List<long> MaxBytes { get; } = [];
        public Func<ConnectorRequest, long, AttachmentResponse> Handler { get; set; } = (_, _) => new AttachmentResponse(
            303, FakeConnectorTransport.Headers(("Location", "https://api.media.atlassian.com/file/abc/binary?token=" + SignedToken)), null);

        public Task<AttachmentResponse> GetAsync(ConnectorRequest request, long maxBytes, CancellationToken ct)
        {
            Requests.Add(request);
            MaxBytes.Add(maxBytes);
            return Task.FromResult(Handler(request, maxBytes));
        }
    }

    private sealed class ScriptedTransport(Fixture owner) : IConnectorTransport
    {
        public async Task<ConnectorResponse> GetAsync(ConnectorRequest request, CancellationToken ct)
        {
            var path = request.Url.AbsolutePath;
            if (request.Url.Host == "api.github.com") owner.GitHubPaths.Add(path);
            if (owner.Hang?.Invoke(path) == true) await Task.Delay(Timeout.Infinite, ct);
            return request.Url.Host == "api.github.com" ? owner.GitHub(request) : owner.Jira(request);
        }
    }

    private sealed class Fixture
    {
        private readonly IntegrationHarness _h;
        private readonly IntegrationHub _hub;

        public Fixture(IntegrationHarness h)
        {
            _h = h;
            var client = new ConnectorClient(new ScriptedTransport(this), h.Clock, (_, _) => Task.CompletedTask);
            var connectors = new ConnectorRegistry([new GitHubConnector(client), new JiraConnector(client, h.Clock, null, Files)]);
            _hub = new IntegrationHub(new FileIntegrationStore(h.DataDir), new FileSyncedDataStore(h.DataDir), h.Vault, connectors, h.Workspace,
                h.Clock, h.Audit, null, h.Cli, attachments: new FileAttachmentStorage(h.DataDir));
            Issues.Add(IssueOf("APP-1", withAttachment: true));
            Model = new ModelConnection(true, "openai", [], [new ModelPurposeState(ModelPurposes.Workflow, "w", "d", "openai", "m", true),
                new ModelPurposeState(ModelPurposes.Judge, "j", "d", "openai", "m", true)], []);
            Ides = [Ide(configured: true, noConnection: false)];
            Tools = [new AiToolStatus("claude-code", "Claude Code", "claude", true, "2.1.0", true)];
        }

        public FakeAttachments Files { get; } = new();
        public List<string> GitHubPaths { get; } = [];
        public List<JsonObject> Issues { get; } = [];
        public Func<string, ConnectorResponse?>? JiraOverride { get; set; }
        public Func<string, ConnectorResponse?>? GitHubOverride { get; set; }
        public Func<string, bool>? Hang { get; set; }
        public string? Scopes { get; set; } = "repo, read:org";
        public JsonObject Repo { get; } = new()
        {
            ["full_name"] = FakeGitHub.Repository, ["private"] = true, ["archived"] = false,
            ["permissions"] = new JsonObject { ["pull"] = true, ["push"] = true, ["admin"] = false }
        };
        public ModelConnection Model { get; set; }
        public IReadOnlyList<IdeDiagnostic> Ides { get; set; }
        public IReadOnlyList<AiToolStatus> Tools { get; set; }
        public string? HookState { get; set; } = "intact";

        private static JsonObject IssueOf(string key, bool withAttachment) => new()
        {
            ["key"] = key,
            ["fields"] = new JsonObject
            {
                ["summary"] = "Tarefa " + key,
                ["attachment"] = withAttachment
                    ? new JsonArray(new JsonObject { ["id"] = "10001", ["filename"] = "tela.png", ["size"] = 20 })
                    : new JsonArray()
            }
        };

        public ConnectorResponse Jira(ConnectorRequest request)
        {
            var expected = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{FakeJira.Email}:{FakeJira.Token}"));
            var path = request.Url.AbsolutePath;
            if (JiraOverride?.Invoke(path) is { } forced) return forced;
            if (request.Headers.GetValueOrDefault("Authorization") != expected) return new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{}");
            if (path == "/rest/api/3/myself") return FakeConnectorTransport.Json(new JsonObject { ["displayName"] = "Ana" });
            if (path == "/rest/api/3/project/APP") return FakeConnectorTransport.Json(new JsonObject { ["key"] = "APP", ["name"] = "App" });
            if (path == "/rest/api/3/search/jql")
            {
                var jql = System.Web.HttpUtility.ParseQueryString(request.Url.Query)["jql"] ?? "";
                var wantFiles = jql.Contains("attachments is not EMPTY", StringComparison.Ordinal);
                var pool = Issues.Where(issue => !wantFiles || issue["fields"]!["attachment"]!.AsArray().Count > 0).Take(1);
                return FakeConnectorTransport.Json(new JsonObject { ["issues"] = new JsonArray(pool.Select(issue => issue.DeepClone()).ToArray()), ["isLast"] = true });
            }
            var issuePath = path.Split('/');
            if (path.EndsWith("/comment", StringComparison.Ordinal))
                return FakeConnectorTransport.Json(new JsonObject { ["comments"] = new JsonArray(), ["total"] = 0 });
            if (path.StartsWith("/rest/api/3/issue/", StringComparison.Ordinal) && Issues.FirstOrDefault(issue => issue["key"]!.GetValue<string>() == issuePath[^1]) is { } found)
                return FakeConnectorTransport.Json(found.DeepClone());
            return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}");
        }

        public ConnectorResponse GitHub(ConnectorRequest request)
        {
            var path = request.Url.AbsolutePath;
            if (GitHubOverride?.Invoke(path) is { } forced) return forced;
            if (request.Headers.GetValueOrDefault("Authorization") != "Bearer " + FakeGitHub.Token) return new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{}");
            var headers = Scopes is null ? [] : new[] { ("x-oauth-scopes", Scopes) };
            if (path == "/user") return FakeConnectorTransport.Json(new JsonObject { ["login"] = "octo" }, headers);
            if (path == "/repos/" + FakeGitHub.Repository) return FakeConnectorTransport.Json(Repo.DeepClone(), headers);
            return new ConnectorResponse(404, FakeConnectorTransport.Headers(), "{}");
        }

        // O vínculo nasce no nível Summary; os testes da leitura em si precisam da IDE vendo o ticket inteiro (Full), que é o que o
        // agente exige. Os testes do corte por nível passam o nível que querem.
        public async Task LinkJiraAsync(IdeLevel ide = IdeLevel.Full)
        {
            var connection = await _hub.Connections.CreateAsync(IntegrationProviders.Jira, "Jira",
                new Dictionary<string, string> { ["site"] = FakeJira.Site, ["email"] = FakeJira.Email }, FakeJira.Token, CancellationToken.None);
            var link = await _hub.Projects.LinkAsync(_h.ProjectId, connection.Id, "app", [DataKinds.Issues], CancellationToken.None);
            _hub.Projects.Configure(_h.ProjectId, link.Id, null, null, ide);
        }

        public IdeLevel IdeLevelOfJira() => _hub.Projects.List(_h.ProjectId).Single(item => item.Provider == IntegrationProviders.Jira).Policy.Ide;

        public async Task LinkGitHubAsync()
        {
            var connection = await _hub.Connections.CreateAsync(IntegrationProviders.GitHub, "GitHub", new Dictionary<string, string>(), FakeGitHub.Token, CancellationToken.None);
            await _hub.Projects.LinkAsync(_h.ProjectId, connection.Id, FakeGitHub.Repository, [DataKinds.Issues, DataKinds.PullRequests], CancellationToken.None);
        }

        public PreflightService Service(PreflightBudget? budget = null) => new(
            _h.Workspace, _hub.Projects, _hub.Connections, _hub.Connectors, () => Model,
            projectId => new IdeDiagnosticsReport(projectId, null, _h.Clock.UtcNow, Ides, new IdeOtherClients(0, 0), []),
            projectId => new HarnessStatus(projectId, _h.Clock.UtcNow, true, true, null, null, null,
                HookState is null ? [] : [new HarnessComponentStatus(Catalog.HookPolicy, "Hook", "hook", "1", HookState, true, [])], [], 0, 0, 0, 0),
            _ => Task.FromResult(Tools), _h.Clock, budget, Versioning);

        // Nulo: a montagem não lê a base, e a capacidade nem aparece (os testes antigos não a conhecem).
        public Func<string, CancellationToken, Task<Mariliz.Application.TaskEnvironments.HarnessVersioning>>? Versioning { get; set; }

        public Task<PreflightReport> CheckAsync(string purpose, string? key) => CheckAsync([purpose], key);

        public Task<PreflightReport> CheckAsync(IReadOnlyList<string> purposes, string? key, PreflightBudget? budget = null) =>
            Service(budget).CheckAsync(_h.ProjectId, purposes, key, CancellationToken.None);
    }
}
