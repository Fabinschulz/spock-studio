using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Conversation;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;
using Mariliz.Application.Preflight;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.WorkContext;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Tests;

// O contexto do trabalho e a investigação de bloqueantes sobre um repositório git de verdade, arquivos de verdade e o que o GitHub e o Jira
// já sincronizaram. O que se prova: a branch e o pull request são descobertos sem a pessoa dizer, o bloqueio documentado aparece com arquivo e
// linha, o Jira não é exigido nem consultado sem necessidade, e uma fonte que falta é dita, nunca tomada por "sem bloqueios".
public sealed class BlockerInvestigationTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private const string Branch = "feature/APP-12-frete-gratis";
    private readonly IntegrationHarness _h = new();

    public BlockerInvestigationTests()
    {
        _h.Clock.UtcNow = Now;
        _h.Project.Git("init", "-b", "main");
        _h.Project.Write("README.md", "# Loja\n");
        _h.Project.Git("add", "-A");
        _h.Project.Git("commit", "-m", "inicio");
    }

    public void Dispose() => _h.Dispose();

    private BlockerInvestigator Investigator(bool withHub = true)
    {
        var integrations = withHub ? _h.Hub : null;
        var context = new WorkContextService(_h.Workspace, new GitRepositoryReader(new SystemProcessRunner()), integrations, null, _h.Clock);
        return new BlockerInvestigator(_h.Workspace, context, new BlockerDocumentScanner(new TestFilesFactory()), integrations, null);
    }

    private void CommitOnBranch(string path, string content)
    {
        _h.Project.Git("checkout", "-b", Branch);
        _h.Project.Write(path, content);
        _h.Project.Git("add", "-A");
        _h.Project.Git("commit", "-m", "APP-12 frete gratis");
    }

    private static WorkItem PullRequest(string number, string head, string? mergeable = "blocked") =>
        new(DataKinds.PullRequests, number, "APP-12 Frete grátis", "PullRequest", "open", StatusCategories.InProgress, ["ana"], [], Now.AddDays(-3), Now.AddHours(-2), null, null, null,
            "https://github.test/pull/" + number, [],
            PullRequest: new PullRequestDetail(head, "main", "abc1234", mergeable, false, 40, 3, 4, 2, [new PullRequestFile("docs/specs/frete-gratis.md", "added", 10, 0)],
                [new PullRequestReview("bruno", "CHANGES_REQUESTED", Now.AddHours(-5))], ["carla"],
                [new PullRequestCheck("build", "completed", "success", Now.AddHours(-3)), new PullRequestCheck("testes", "completed", "failure", Now.AddHours(-3))], 2, "failure"));

    private static WorkItem Issue(string key, string status, string category, IReadOnlyList<string>? blockedBy = null, IReadOnlyList<string>? labels = null) =>
        new(DataKinds.Issues, key, "Tarefa " + key, "Story", status, category, ["ana"], labels ?? [], Now.AddDays(-10), Now.AddDays(-1), null, null, null,
            "https://jira.test/browse/" + key, [], BlockedBy: blockedBy);

    private async Task<ProjectIntegration> LinkWith(params WorkItem[] items)
    {
        var link = await _h.LinkGitHubAsync();
        var data = new SyncedData();
        foreach (var item in items) data.Upsert(item, Now);
        data.Record(new SyncExecution("sync-0000000000aa", Now, Now, SyncStatus.Succeeded, false, 1, data.Items.Count, data.Items.Count, 0, 0, null));
        new FileSyncedDataStore(_h.DataDir).Write(_h.ProjectId, link.Id, data);
        return link;
    }

    // ---- Cenário A: bloqueantes da atividade atual, numa PR

    [Fact]
    public async Task Numa_pr_descobre_branch_pr_e_tarefa_sem_a_pessoa_dizer_e_traz_o_bloqueio_documentado_com_evidencia()
    {
        // Já está na principal: não é mudança da branch, então não é da atividade.
        _h.Project.Write("docs/decisoes/outro-assunto.md", "- Aguardando aprovação do jurídico para o contrato de transporte.\n");
        _h.Project.Git("add", "-A");
        _h.Project.Git("commit", "-m", "decisoes");
        CommitOnBranch("docs/specs/frete-gratis.md",
            "# Frete grátis\n\nRegra de elegibilidade.\n\n- Bloqueado: aguardando resposta do cliente sobre o valor mínimo do frete grátis.\n- Sem bloqueios no cálculo do CEP.\n");
        await LinkWith(PullRequest("77", Branch), Issue("APP-12", "In Progress", StatusCategories.InProgress, blockedBy: ["APP-3"]),
            Issue("APP-3", "In Progress", StatusCategories.InProgress));

        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Equal(WorkScopes.PullRequest, report.Scope);
        Assert.Equal(Branch, report.Context.Git!.Branch);
        Assert.Equal("77", report.Context.PullRequest!.Number);
        Assert.Equal("APP-12", report.Context.Task!.Key);
        Assert.Equal("branch", report.Context.Task.MatchedBy);

        var document = Assert.Single(report.Items, item => item.Evidence.Source == BlockerSources.Document && item.Relation == BlockerRelations.CurrentWork);
        Assert.Equal(BlockerCategories.ConfirmedBlock, document.Category);
        Assert.Equal("docs/specs/frete-gratis.md", document.Evidence.Path);
        Assert.Equal(5, document.Evidence.Line);
        Assert.Contains("resposta do cliente", document.Evidence.Excerpt);
        Assert.Equal(BlockerImpacts.High, document.Impact);
        Assert.False(string.IsNullOrWhiteSpace(document.NextAction));

        Assert.Contains(report.Items, item => item.Category == BlockerCategories.ConfirmedBlock && item.Title.Contains("bruno") && item.Evidence.Source == BlockerSources.PullRequest);
        Assert.Contains(report.Items, item => item.Category == BlockerCategories.ConfirmedBlock && item.Title.Contains("testes"));
        Assert.DoesNotContain(report.Items, item => item.Title.Contains("\"build\""));
        Assert.Contains(report.Items, item => item.Category == BlockerCategories.PendingDependency && item.Title.Contains("carla"));
        Assert.Contains(report.Items, item => item.Id == "task:APP-12:blockedby:APP-3" && item.Category == BlockerCategories.PendingDependency);
        Assert.All(report.Items, item => Assert.NotEmpty(item.Evidence.Excerpt));

        // O que não tem relação com a atividade fica marcado como do projeto, não misturado a ela.
        Assert.Contains(report.Items, item => item.Evidence.Path == "docs/decisoes/outro-assunto.md" && item.Relation == BlockerRelations.Project);
        // Uma linha que nega o bloqueio ("Sem bloqueios") não é bloqueio.
        Assert.DoesNotContain(report.Items, item => item.Evidence.Excerpt.Contains("Sem bloqueios"));
        Assert.All(report.Sources, source => Assert.NotNull(source.Label));
    }

    // ---- Cenário B: na branch principal, o projeto inteiro

    [Fact]
    public async Task Na_branch_principal_investiga_o_projeto_e_agrupa_o_que_achou()
    {
        _h.Project.Write("docs/specs/pagamento.md", "# Pagamento\n\n- Dependência externa pendente: certificado do adquirente.\n- Risco: queda do provedor em horário de pico.\n");
        _h.Project.Write("docs/specs/frete.md", "**Status:** Bloqueado pela decisão de arquitetura do fornecedor\n");
        await LinkWith(Issue("APP-7", "Blocked", StatusCategories.InProgress), Issue("APP-8", "In Progress", StatusCategories.InProgress));

        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Equal(WorkScopes.DefaultBranch, report.Scope);
        Assert.All(report.Items, item => Assert.Equal(BlockerRelations.Project, item.Relation));
        Assert.Contains(report.Items, item => item.Category == BlockerCategories.ConfirmedBlock && item.Evidence.Path == "docs/specs/frete.md");
        Assert.Contains(report.Items, item => item.Category == BlockerCategories.PendingDependency && item.Evidence.Path == "docs/specs/pagamento.md");
        Assert.Contains(report.Items, item => item.Category == BlockerCategories.Risk && item.Evidence.Excerpt.Contains("provedor"));
        Assert.Contains(report.Items, item => item.Id == "task:APP-7:flag" && item.Category == BlockerCategories.ConfirmedBlock);
        Assert.DoesNotContain(report.Items, item => item.Id.Contains("APP-8"));
        // A ordem põe o bloqueio confirmado antes da pendência e do risco.
        Assert.Equal(BlockerCategories.ConfirmedBlock, report.Items[0].Category);
        Assert.Equal(report.Counts.Total, report.Items.Count);
        Assert.Equal(BlockerSources.Document, report.Sources.First(source => source.Id == BlockerSources.Document).Id);
        Assert.Equal(SourceStates.NotApplicable, report.Sources.Single(source => source.Id == BlockerSources.PullRequest).State);
    }

    // ---- Cenário C: sem Jira nem GitHub vinculados

    [Fact]
    public async Task Sem_jira_nem_github_investiga_so_o_repositorio_e_diz_o_que_nao_consultou()
    {
        _h.Project.Write("docs/pendencias.md", "- Aguardando resposta do cliente sobre o escopo.\n");

        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Contains(report.Items, item => item.Category == BlockerCategories.PendingDependency && item.Evidence.Path == "docs/pendencias.md");
        var tasks = report.Sources.Single(source => source.Id == BlockerSources.Task);
        Assert.Equal(SourceStates.NotLinked, tasks.State);
        Assert.Contains("só com o repositório", tasks.Detail);
        Assert.Equal(SourceStates.NotLinked, report.Sources.Single(source => source.Id == BlockerSources.PullRequest).State);
        // Pedir Jira ou GitHub não é bloqueio do trabalho: nada de "conecte o Jira" como item.
        Assert.DoesNotContain(report.Items, item => item.Category == BlockerCategories.InsufficientInfo);
    }

    [Fact]
    public async Task Sem_bloqueio_nenhum_diz_as_fontes_consultadas_e_nao_inventa_item()
    {
        _h.Project.Write("docs/notas.md", "# Notas\n\nSem bloqueios. Tudo desbloqueado desde ontem.\n");

        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Empty(report.Items);
        Assert.Equal(0, report.Counts.Total);
        Assert.Contains(report.Sources, source => source.Id == BlockerSources.Document && source.State == SourceStates.Consulted);
        Assert.NotEmpty(report.Limitations);
    }

    [Fact]
    public async Task Pr_nao_sincronizada_vira_lacuna_dita_e_nao_ausencia_de_bloqueio()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");
        await LinkWith(Issue("APP-99", "In Progress", StatusCategories.InProgress));

        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Equal(WorkScopes.Branch, report.Scope);
        Assert.Contains(report.Context.Gaps, gap => gap.Code == ContextGapCodes.PullRequestNotSynced);
        Assert.Contains(report.Items, item => item.Category == BlockerCategories.InsufficientInfo && item.Id == "context:" + ContextGapCodes.PullRequestNotSynced);
    }

    [Fact]
    public async Task Sincronizacao_antiga_avisa_que_o_estado_de_agora_pode_ser_outro()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");
        await LinkWith(PullRequest("77", Branch));
        _h.Clock.UtcNow = Now.AddDays(3);

        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Contains(report.Context.Gaps, gap => gap.Code == ContextGapCodes.SyncStale);
    }

    [Fact]
    public async Task Pasta_que_nao_e_repositorio_ainda_investiga_os_documentos()
    {
        using var plain = new TempProject();
        plain.Write("docs/a.md", "- Bloqueado: falta a decisão do comitê.\n");
        var project = _h.Workspace.Authorize(plain.Root).Project!.ProjectId;
        var context = new WorkContextService(_h.Workspace, new GitRepositoryReader(new SystemProcessRunner()), null, null, _h.Clock);

        var report = await new BlockerInvestigator(_h.Workspace, context, new BlockerDocumentScanner(new TestFilesFactory()), null, null)
            .InvestigateAsync(project, CancellationToken.None);

        Assert.Equal(WorkScopes.NoRepository, report.Scope);
        Assert.Null(report.Context.Git);
        Assert.Contains(report.Items, item => item.Evidence.Path == "docs/a.md");
        Assert.Equal(SourceStates.Unavailable, report.Sources.Single(source => source.Id == BlockerSources.Context).State);
    }

    // ---- Cenário F: cada falha de integração aparece com o próprio motivo

    // Com os fatos do Boot, que é de onde o contexto lê a saúde de cada conexão; sem eles o relatório nem sabe que a fonte falhou.
    private BlockerInvestigator InvestigatorWithHealth()
    {
        var context = new WorkContextService(_h.Workspace, new GitRepositoryReader(new SystemProcessRunner()), _h.Hub,
            new BootFactsProbe(_h.Workspace, integrations: _h.Hub), _h.Clock);
        return new BlockerInvestigator(_h.Workspace, context, new BlockerDocumentScanner(new TestFilesFactory()), _h.Hub, null);
    }

    private static ConnectorResponse Failure(int status, params (string Name, string Value)[] headers) =>
        new(status, FakeConnectorTransport.Headers(headers), "{\"message\":\"Bad credentials (texto do provedor)\"}");

    [Fact]
    public async Task Cada_motivo_de_falha_da_integracao_aparece_com_o_proprio_texto_e_os_dados_sincronizados_continuam_valendo()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");
        var link = await LinkWith(PullRequest("77", Branch), Issue("APP-12", "In Progress", StatusCategories.InProgress));
        var cases = new (string Reason, ConnectorResponse Response, string Message)[]
        {
            (PreflightReasons.CredentialRejected, Failure(401), "recusou a credencial"),
            (PreflightReasons.PermissionDenied, Failure(403), "não tem permissão para ler este repositório"),
            (PreflightReasons.RateLimited, Failure(429, ("retry-after", "3600")), "limitou as chamadas"),
            (PreflightReasons.ProviderUnavailable, Failure(503), "não respondeu")
        };

        var messages = new HashSet<string>();
        foreach (var (reason, response, message) in cases)
        {
            _h.Transport.Handler = _ => response;
            await _h.Hub.Connections.TestAsync(link.ConnectionId, CancellationToken.None);

            var report = await InvestigatorWithHealth().InvestigateAsync(_h.ProjectId, CancellationToken.None);

            var gap = Assert.Single(report.Context.Gaps, entry => entry.Code == ContextGapCodes.SourceProblem);
            Assert.Contains(message, gap.Message, StringComparison.Ordinal);
            // O texto é do Spock: o que o provedor escreveu nunca chega à pessoa.
            Assert.DoesNotContain("Bad credentials", gap.Message, StringComparison.Ordinal);
            var item = Assert.Single(report.Items, entry => entry.Id == "context:" + ContextGapCodes.SourceProblem);
            Assert.Equal(BlockerCategories.InsufficientInfo, item.Category);
            Assert.Equal(gap.Message, item.Evidence.Excerpt);
            var integration = report.Context.Integrations.Single(entry => entry.Provider == IntegrationProviders.GitHub);
            Assert.Equal("attention", integration.State);
            Assert.Equal(ConnectionHealth.Of(_h.Hub.Connections.List().Single()).Reason, reason);
            // Fonte com falha não vira bloqueio, e o que já foi sincronizado continua com a data, não some.
            Assert.DoesNotContain(report.Items, entry => entry.Category == BlockerCategories.ConfirmedBlock && entry.Evidence.Source == BlockerSources.Context);
            Assert.Contains(report.Items, entry => entry.Category == BlockerCategories.ConfirmedBlock && entry.Title.Contains("bruno"));
            Assert.Equal("77", report.Context.PullRequest!.Number);
            Assert.True(messages.Add(gap.Message), $"O motivo {reason} repetiu o texto de outro motivo.");
        }
        Assert.Equal(4, messages.Count);
    }

    [Fact]
    public async Task Duas_fontes_com_falha_geram_dois_itens_com_ids_diferentes()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");
        var github = await LinkWith(PullRequest("77", Branch), Issue("APP-12", "In Progress", StatusCategories.InProgress));
        var jira = await _h.Hub.Projects.LinkAsync(_h.ProjectId, (await _h.ConnectJiraAsync()).Id, "APP", [DataKinds.Issues], CancellationToken.None);
        _h.Transport.Handler = request => request.Url.Host == "api.github.com" ? Failure(401) : Failure(403);
        await _h.Hub.Connections.TestAsync(github.ConnectionId, CancellationToken.None);
        await _h.Hub.Connections.TestAsync(jira.ConnectionId, CancellationToken.None);

        var report = await InvestigatorWithHealth().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        var problems = report.Items.Where(entry => entry.Evidence.Source == BlockerSources.Context && entry.Category == BlockerCategories.InsufficientInfo
                                                   && entry.Id.StartsWith("context:" + ContextGapCodes.SourceProblem, StringComparison.Ordinal)).ToList();
        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, entry => entry.Evidence.Excerpt.StartsWith("GitHub", StringComparison.Ordinal) && entry.Evidence.Excerpt.Contains("recusou a credencial"));
        Assert.Contains(problems, entry => entry.Evidence.Excerpt.StartsWith("Jira", StringComparison.Ordinal) && entry.Evidence.Excerpt.Contains("permissão"));
        Assert.Equal(report.Items.Count, report.Items.Select(entry => entry.Id).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task Ferramenta_ausente_e_dita_como_nao_vinculada_e_nao_como_falha_nem_como_bloqueio()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");

        var report = await InvestigatorWithHealth().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.All(report.Context.Integrations, entry => Assert.Equal("not_linked", entry.State));
        Assert.DoesNotContain(report.Context.Gaps, entry => entry.Code == ContextGapCodes.SourceProblem);
        Assert.Equal(SourceStates.NotLinked, report.Sources.Single(source => source.Id == BlockerSources.Task).State);
        Assert.Equal(SourceStates.NotLinked, report.Sources.Single(source => source.Id == BlockerSources.PullRequest).State);
        Assert.DoesNotContain(report.Items, entry => entry.Category == BlockerCategories.InsufficientInfo);
    }

    [Fact]
    public async Task Fonte_vinculada_sem_nenhum_dado_sincronizado_diz_que_nao_ha_dado_e_nao_que_a_conexao_falhou()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");
        await _h.LinkGitHubAsync();

        var report = await InvestigatorWithHealth().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        var github = report.Context.Integrations.Single(entry => entry.Provider == IntegrationProviders.GitHub);
        Assert.Equal("linked", github.State);
        Assert.Null(github.SyncedAt);
        Assert.DoesNotContain(report.Context.Gaps, entry => entry.Code == ContextGapCodes.SourceProblem);
        var item = Assert.Single(report.Items, entry => entry.Category == BlockerCategories.InsufficientInfo);
        Assert.Equal("context:" + ContextGapCodes.PullRequestNotSynced, item.Id);
        Assert.Contains("sincronize o GitHub", item.Evidence.Excerpt, StringComparison.Ordinal);
    }

    // ---- Comentários de revisão: o que a sincronização não lê, o relatório diz

    [Fact]
    public async Task Numa_pr_o_relatorio_diz_que_os_comentarios_de_revisao_nao_sao_lidos_e_nao_inventa_comentario()
    {
        CommitOnBranch("docs/x.md", "texto simples\n");
        await LinkWith(PullRequest("77", Branch));

        var withPull = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.Contains(withPull.Limitations, text => text.Contains("comentários de revisão", StringComparison.Ordinal) && text.Contains("não são lidos", StringComparison.Ordinal));
        // A contagem que o GitHub dá (2) não vira item: sem texto, autor nem estado de resolução não há o que afirmar.
        Assert.DoesNotContain(withPull.Items, item => item.Title.Contains("comentário", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Sem_pr_o_relatorio_nao_fala_de_comentarios_de_revisao()
    {
        var report = await Investigator().InvestigateAsync(_h.ProjectId, CancellationToken.None);

        Assert.DoesNotContain(report.Limitations, text => text.Contains("comentários de revisão", StringComparison.Ordinal));
    }

    // ---- Reconhecimento: o texto natural chega à capacidade certa, sem palavra-chave exata

    [Theory]
    [InlineData("Quais são os bloqueantes da atividade atual?", "engineering.blockers")]
    [InlineData("Liste os bloqueantes da tarefa atual", "engineering.blockers")]
    [InlineData("Quais são as pendências da minha branch?", "engineering.blockers")]
    [InlineData("O que está impedindo a conclusão desta PR?", "engineering.blockers")]
    [InlineData("Existe alguma dependência pendente?", "engineering.blockers")]
    [InlineData("Quais são os bloqueantes do projeto?", "engineering.blockers")]
    [InlineData("Em qual branch estou?", "engineering.work_context")]
    [InlineData("Qual é o pull request atual?", "engineering.work_context")]
    public void O_reconhecedor_entende_a_pergunta_sobre_bloqueantes_e_contexto(string text, string expected)
    {
        var result = new IntentRecognizer(new CapabilityRegistry()).Recognize(new IntentRequest(text, null, null, HasProject: true));

        Assert.Equal(IntentResolution.Resolved, result.Resolution);
        Assert.Equal(expected, result.CapabilityId);
    }

    [Fact]
    public void Tarefas_em_andamento_continua_indo_para_o_jira_e_bloqueantes_nao()
    {
        var recognizer = new IntentRecognizer(new CapabilityRegistry());

        Assert.Equal("management.open_items", recognizer.Recognize(new IntentRequest("Quais tarefas estão em andamento?", null, null, true)).CapabilityId);
        Assert.NotEqual("management.open_items", recognizer.Recognize(new IntentRequest("Liste os bloqueantes da tarefa atual", null, null, true)).CapabilityId);
    }

    // ---- A conversa oferece as duas leituras ao modelo, e nenhuma ferramenta some por teto

    [Fact]
    public void A_conversa_oferece_contexto_e_bloqueantes_sem_cortar_nenhuma_ferramenta_por_teto()
    {
        var registry = new CapabilityRegistry();
        var facts = new BootFactsProbe(_h.Workspace, null, _h.Hub).Read(_h.ProjectId, new HashSet<string>(ProtocolMethods.WorkContext.Concat(ProtocolMethods.Engineering)
            .Concat(ProtocolMethods.Management).Concat(ProtocolMethods.Conversation)));

        var offer = ConversationTools.Offer(registry, facts);

        Assert.NotNull(offer.Find(ConversationTools.ToolName("engineering.blockers")));
        Assert.NotNull(offer.Find(ConversationTools.ToolName("engineering.work_context")));
        Assert.True(offer.Offered.Count < ChatTools.MaxTools, "A oferta bateu no teto de ferramentas: alguma leitura do catálogo foi cortada em silêncio.");
        var prompt = ConversationTurnService.SystemPrompt("Loja", offer);
        Assert.Contains("antes de perguntar qualquer coisa à pessoa", prompt);
    }

    // ---- Pelo protocolo, como a Home pede

    [Fact]
    public void O_metodo_engineering_blockers_responde_pelo_protocolo_com_o_relatorio_tipado()
    {
        _h.Project.Write("docs/a.md", "- Bloqueado: falta a decisão do comitê.\n");
        var context = new WorkContextService(_h.Workspace, new GitRepositoryReader(new SystemProcessRunner()), _h.Hub, null, _h.Clock);
        var blockers = new BlockerInvestigator(_h.Workspace, context, new BlockerDocumentScanner(new TestFilesFactory()), _h.Hub, null);
        var session = new EngineSession("test", workspace: _h.Workspace, integrations: _h.Hub, workContext: context, blockers: blockers);

        var response = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringBlockers, ["params"] = new JsonObject { ["projectId"] = _h.ProjectId }
        }.ToJsonString()).Response;

        var result = response["result"]!;
        Assert.Equal("default_branch", result["scope"]!.GetValue<string>());
        Assert.Equal("confirmed_block", result["items"]![0]!["category"]!.GetValue<string>());
        Assert.Equal("docs/a.md", result["items"]![0]!["evidence"]!["path"]!.GetValue<string>());
        Assert.Contains("Bloqueio confirmado", CapabilitySummaries.Describe("engineering.blockers", result.AsObject()).Evidence.Last(line => line.Contains("docs/a.md")), StringComparison.OrdinalIgnoreCase);
    }

    // O formato que a Home lê: a interface confere o Zod contra este golden, então uma mudança aqui sem ajuste lá reprova.
    [Fact]
    public async Task O_relatorio_de_uma_pr_tem_o_formato_que_a_interface_le()
    {
        _h.Project.Write("docs/decisoes/outro-assunto.md", "- Aguardando aprovação do jurídico para o contrato de transporte.\n");
        _h.Project.Git("add", "-A");
        _h.Project.Git("commit", "-m", "decisoes");
        CommitOnBranch("docs/specs/frete-gratis.md", "- Bloqueado: aguardando resposta do cliente sobre o valor mínimo do frete grátis.\n");
        await LinkWith(PullRequest("77", Branch), Issue("APP-12", "In Progress", StatusCategories.InProgress, blockedBy: ["APP-3"]), Issue("APP-3", "In Progress", StatusCategories.InProgress));
        var context = new WorkContextService(_h.Workspace, new GitRepositoryReader(new SystemProcessRunner()), _h.Hub, null, _h.Clock);
        var blockers = new BlockerInvestigator(_h.Workspace, context, new BlockerDocumentScanner(new TestFilesFactory()), _h.Hub, null);
        var session = new EngineSession("test", workspace: _h.Workspace, integrations: _h.Hub, workContext: context, blockers: blockers);

        var response = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.EngineeringBlockers, ["params"] = new JsonObject { ["projectId"] = _h.ProjectId }
        }.ToJsonString()).Response;

        // Hash e data do commit nascem do relógio do git; o resto do relatório vem do relógio e dos ids fixos do teste.
        var text = GoldenFixtures.Normalize(response["result"]!, _h.ProjectId, Path.GetFileName(_h.Project.Root)).ToJsonString();
        text = System.Text.RegularExpressions.Regex.Replace(text, "\"hash\":\"[0-9a-f]+\"", "\"hash\":\"0000000000\"");
        text = System.Text.RegularExpressions.Regex.Replace(text, "\"date\":\"[^\"]+\"", "\"date\":\"2026-12-17T12:00:00+00:00\"");
        text = System.Text.RegularExpressions.Regex.Replace(text, "pint-[0-9a-f]{12}", "pint-000000000001");
        GoldenFixtures.Check("engineering-blockers", JsonNode.Parse(text)!);
    }
}
