using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Boot;
using Mariliz.Application.Iteration;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Protocol;
using Mariliz.Application.PullRequestOps;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Pipeline;
using RiskKinds = Mariliz.Application.Quality.Delivery.RiskKinds;

namespace Mariliz.Application.Tests;

// O contrato dos métodos management.pullrequest.prepare/confirm/cancel: validação dos parâmetros, o formato que a tela lê (fixtures em contracts/fixtures/golden),
// a garantia de que nenhum deles chega ao agente (MCP) nem ao Boot, e a independência entre aprovar a avaliação do Spock, aprovar o PR e mesclar.
// O provedor é FALSO: nada daqui foi provado contra o GitHub real.
public sealed class PullRequestOpsContractTests : IDisposable
{
    private PrOpsHarness? _p;
    private PullRequestOpsRequestHandler _handler = null!;

    private async Task<PrOpsHarness> Start()
    {
        _p = await PrOpsHarness.CreateAsync();
        _handler = new PullRequestOpsRequestHandler(_p.Service);
        return _p;
    }

    public void Dispose() => _p?.Dispose();

    private Task<JsonObject> Call(string method, JsonObject body, ChannelIdentity? who = null)
    {
        body["projectId"] = _p!.ProjectId;
        return _handler.HandleAsync(method, new RequestParams(body, who), CancellationToken.None);
    }

    private JsonObject Normalized(JsonNode node)
    {
        var text = node.ToJsonString().Replace(_p!.ProjectId, "p-000000000000");
        text = Regex.Replace(text, "pint-[0-9a-f]{12}", "pint-000000000001");
        text = Regex.Replace(text, "tsk-[0-9a-f]{12}", "tsk-000000000000");
        text = Regex.Replace(text, "prc-[0-9a-f]{32}", "prc-" + new string('0', 32));
        text = Regex.Replace(text, "\"(contentHash|hash)\":\"[0-9a-f]{64}\"", "\"$1\":\"" + new string('0', 64) + "\"");
        return JsonNode.Parse(text)!.AsObject();
    }

    private static JsonObject Prepare(string action, int? number = null, string? body = null) =>
        new() { ["action"] = action, ["number"] = number, ["body"] = body, ["actor"] = "person" };

    private async Task<JsonObject> Prepared(string action, int? number = null, string? body = null) =>
        (await Call(ProtocolMethods.ManagementPullRequestPrepare, Prepare(action, number, body)))["proposal"]!.AsObject();

    private static JsonObject ConfirmBody(JsonObject proposal) => new()
    {
        ["confirmationId"] = proposal["confirmationId"]!.GetValue<string>(), ["action"] = proposal["action"]!.GetValue<string>(),
        ["number"] = proposal["target"]!["number"]?.DeepClone(), ["contentHash"] = proposal["contentHash"]!.GetValue<string>(), ["actor"] = "person"
    };

    // ------------------------------------------------------------------------------------------------------------------------------
    // Formato que a tela lê
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Revisar_o_merge_devolve_as_precondicoes_o_resumo_e_a_confirmacao_no_formato_do_contrato()
    {
        var p = await Start();
        p.Repo.Pulls[7].Reviews.Add(("dev-bia", "APPROVED"));

        var response = await Call(ProtocolMethods.ManagementPullRequestPrepare, Prepare(PrActions.Merge, 7));

        var proposal = response["proposal"]!;
        Assert.True(proposal["canConfirm"]!.GetValue<bool>());
        Assert.Equal("always", proposal["level"]!.GetValue<string>());
        Assert.StartsWith("prc-", proposal["confirmationId"]!.GetValue<string>());
        Assert.Equal("squash", proposal["mergeSummary"]!["method"]!.GetValue<string>());
        Assert.Contains("MESCLA", proposal["distinction"]!.GetValue<string>());
        GoldenFixtures.Check("pr-ops-prepare-merge", Normalized(response));
    }

    [Fact]
    public async Task Revisar_o_comentario_e_confirmar_devolve_o_resultado_no_formato_do_contrato()
    {
        var p = await Start();
        var proposal = await Prepared(PrActions.Comment, 7, "Conferi o cálculo do frete.");
        GoldenFixtures.Check("pr-ops-prepare-comment", Normalized(new JsonObject { ["proposal"] = proposal.DeepClone() }));

        var response = await Call(ProtocolMethods.ManagementPullRequestConfirm, ConfirmBody(proposal));

        Assert.Equal("open", response["result"]!["state"]!.GetValue<string>());
        GoldenFixtures.Check("pr-ops-confirm-comment", Normalized(response));
        Assert.Single(p.Repo.Writes);
    }

    [Fact]
    public async Task Criar_na_tarefa_devolve_o_vinculo_com_o_ciclo()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);
        var task = await p.ReadyTaskAsync();
        var body = Prepare(PrActions.Create);
        body["title"] = "ABC-1: frete com desconto";
        body["body"] = "Aplica o desconto antes do imposto.";
        body["head"] = "feat/frete";
        body["taskId"] = task;
        var proposal = (await Call(ProtocolMethods.ManagementPullRequestPrepare, body))["proposal"]!.AsObject();

        var response = await Call(ProtocolMethods.ManagementPullRequestConfirm, ConfirmBody(proposal));

        Assert.True(response["result"]!["cycle"]!["stepAdvanced"]!.GetValue<bool>());
        GoldenFixtures.Check("pr-ops-confirm-create", Normalized(response));
    }

    [Fact]
    public async Task Cancelar_devolve_se_revogou()
    {
        await Start();
        var proposal = await Prepared(PrActions.Comment, 7, "Um comentário.");

        var first = await Call(ProtocolMethods.ManagementPullRequestCancel, new JsonObject { ["confirmationId"] = proposal["confirmationId"]!.GetValue<string>() });
        var second = await Call(ProtocolMethods.ManagementPullRequestCancel, new JsonObject { ["confirmationId"] = proposal["confirmationId"]!.GetValue<string>() });

        Assert.True(first["revoked"]!.GetValue<bool>());
        Assert.False(second["revoked"]!.GetValue<bool>());
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Parâmetros hostis
    // ------------------------------------------------------------------------------------------------------------------------------

    public static TheoryData<string, string, string> HostileBodies => new()
    {
        { ProtocolMethods.ManagementPullRequestPrepare, "action", "\"; DROP TABLE\"" },
        { ProtocolMethods.ManagementPullRequestPrepare, "action", "42" },
        { ProtocolMethods.ManagementPullRequestPrepare, "number", "\"7\"" },
        { ProtocolMethods.ManagementPullRequestPrepare, "number", "-5" },
        { ProtocolMethods.ManagementPullRequestPrepare, "number", "0" },
        { ProtocolMethods.ManagementPullRequestPrepare, "number", "99999999999" },
        { ProtocolMethods.ManagementPullRequestPrepare, "body", "{\"a\":1}" },
        { ProtocolMethods.ManagementPullRequestPrepare, "draft", "\"yes\"" },
        { ProtocolMethods.ManagementPullRequestPrepare, "mergeMethod", "\"force\"" },
        { ProtocolMethods.ManagementPullRequestPrepare, "head", "\"../../etc/passwd\"" },
        { ProtocolMethods.ManagementPullRequestPrepare, "taskId", "\"../tarefa\"" },
        { ProtocolMethods.ManagementPullRequestPrepare, "integrationId", "\"../../x\"" },
        { ProtocolMethods.ManagementPullRequestConfirm, "confirmationId", "{\"a\":1}" },
        { ProtocolMethods.ManagementPullRequestConfirm, "contentHash", "123" },
        { ProtocolMethods.ManagementPullRequestConfirm, "number", "\"x\"" },
        { ProtocolMethods.ManagementPullRequestConfirm, "actor", "\"agent\"" },
        { ProtocolMethods.ManagementPullRequestCancel, "confirmationId", "[1]" }
    };

    [Theory]
    [MemberData(nameof(HostileBodies))]
    public async Task Parametros_hostis_sao_recusados_sem_escrever_nada_no_provedor(string method, string field, string rawValue)
    {
        var p = await Start();
        var body = method == ProtocolMethods.ManagementPullRequestPrepare
            ? Prepare(PrActions.Comment, 7, "Um comentário.")
            : new JsonObject { ["confirmationId"] = "prc-" + new string('0', 32), ["action"] = "comment", ["number"] = 7, ["contentHash"] = new string('a', 64), ["actor"] = "person" };
        body[field] = JsonNode.Parse(rawValue);

        var error = await Record.ExceptionAsync(() => Call(method, body));

        Assert.True(error is ParamException or EngineException, $"{method}/{field}: {error?.GetType().Name ?? "respondeu"}");
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Texto_enorme_e_recusado_e_nada_e_gravado()
    {
        var p = await Start();
        var huge = new string('x', 5_000_000);

        var comment = await Record.ExceptionAsync(() => Call(ProtocolMethods.ManagementPullRequestPrepare, Prepare(PrActions.Comment, 7, huge)));
        var create = Prepare(PrActions.Create);
        create["head"] = "feat/frete";
        create["title"] = huge;
        var title = await Record.ExceptionAsync(() => Call(ProtocolMethods.ManagementPullRequestPrepare, create));

        Assert.IsType<EngineException>(comment);
        Assert.IsType<EngineException>(title);
        Assert.Empty(p.Repo.Writes);
        Assert.Equal(0, p.Confirmations.Open);
    }

    [Fact]
    public async Task Projeto_nao_autorizado_e_recusado_em_todas_as_rotas()
    {
        var p = await Start();
        foreach (var method in ProtocolMethods.PullRequestWrite)
        {
            var body = new JsonObject
            {
                ["projectId"] = "p-000000000000", ["action"] = "comment", ["number"] = 7, ["body"] = "x", ["actor"] = "person", ["confirmationId"] = "prc-" + new string('0', 32),
                ["contentHash"] = new string('a', 64)
            };
            var error = await Record.ExceptionAsync(() => _handler.HandleAsync(method, new RequestParams(body), CancellationToken.None));
            Assert.True(error is EngineException, $"{method}: {error?.GetType().Name ?? "respondeu"}");
        }
        Assert.Empty(p.Repo.Reads);
        Assert.Empty(p.Repo.Writes);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Protocolo e agente
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Os_metodos_estao_na_lista_do_protocolo_e_os_que_falam_com_o_provedor_tem_prazo_proprio()
    {
        Assert.Equal(3, ProtocolMethods.PullRequestWrite.Count);
        Assert.All(ProtocolMethods.PullRequestWrite, method => Assert.StartsWith("management.pullrequest.", method));
        Assert.DoesNotContain(ProtocolMethods.PullRequestWrite, method => ProtocolMethods.PullRequest.Contains(method));
        foreach (var method in new[] { ProtocolMethods.ManagementPullRequestPrepare, ProtocolMethods.ManagementPullRequestConfirm })
        {
            Assert.Contains(method, ProtocolMethods.Slow);
            Assert.True(ProtocolDeadlines.ByMethod.ContainsKey(method), method);
        }
        Assert.DoesNotContain(ProtocolMethods.ManagementPullRequestCancel, ProtocolMethods.Slow);
    }

    // Escrever no provedor é da pessoa: nenhum destes métodos está no catálogo do Boot nem numa ferramenta do MCP.
    [Fact]
    public void Nenhum_destes_metodos_chega_ao_agente_pelo_mcp_nem_ao_boot()
    {
        var mine = ProtocolMethods.PullRequestWrite.ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(CapabilityCatalog.All, capability => capability.Methods.Any(mine.Contains) || (capability.Method is { } method && mine.Contains(method)));
        // O que o agente tem de pull request é a leitura do estado (spock_pull_request_status); nenhuma ferramenta cria, comenta, aprova ou mescla.
        const string writes = "merge|approve|comment|(create|update|open)_?(pull|pr)|pull_?request_(create|update|open|review|approve|merge|comment)";
        Assert.DoesNotContain(McpToolGuide.Entries, entry => Regex.IsMatch(entry.Name, writes, RegexOptions.IgnoreCase));
        Assert.DoesNotContain(McpCatalog.Fixed, tool => Regex.IsMatch(tool.Name, writes, RegexOptions.IgnoreCase));
    }

    // O agente não escreve no provedor nem pelo protocolo: sem o ator "person" nada é lido nem enviado.
    [Fact]
    public async Task O_agente_pelo_protocolo_nao_tem_este_caminho()
    {
        var p = await Start();
        var body = Prepare(PrActions.Merge, 7);
        body.Remove("actor");

        // O ator vem do canal: com o canal do agente (Boot) o serviço recusa por baixo do portão da sessão (defesa em profundidade).
        var error = await Assert.ThrowsAsync<EngineException>(() => Call(ProtocolMethods.ManagementPullRequestPrepare, body, ChannelIdentity.Boot));

        Assert.Equal(PrErrors.PersonRequired, error.Code);
        Assert.Empty(p.Repo.Reads);
        Assert.Empty(p.Repo.Writes);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Aprovar a avaliação do Spock × aprovar o PR × mesclar
    // ------------------------------------------------------------------------------------------------------------------------------

    private sealed class FakeEvaluation : IIterationEvidence
    {
        public IterationFacts Facts { get; set; } = new(EvaluationBuilder.Make(gates: "passed"), null, new IterationPlanFacts(null, null, false));

        public Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct) => Task.FromResult(Facts);
    }

    private IterationRequestHandler Decisions(PrOpsHarness p) => new(new IterationService(
        p.H.Workspace, p.PipelineStore, p.Pipeline, new FileIterationStore(p.H.DataDir), new FakeEvaluation(), p.H.Clock));

    [Fact]
    public async Task Aprovar_a_avaliacao_do_spock_nao_aprova_nem_mescla_o_pr_e_nao_fala_com_o_provedor()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync(deliveredPullRequest: 7);
        var decisions = Decisions(p);
        p.Repo.Reads.Clear();

        var response = await decisions.HandleAsync(ProtocolMethods.PipelineDecisionApprove, new RequestParams(new JsonObject
        {
            ["projectId"] = p.ProjectId, ["taskId"] = task, ["actor"] = "person", ["reason"] = "Conferi a avaliação e concordo com ela."
        }), CancellationToken.None);

        Assert.Equal("approve_evaluation", response["decision"]!["kind"]!.GetValue<string>());
        Assert.Equal(["approve_pull_request", "merge"], response["iterations"]!["outsideSpock"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Empty(p.Repo.Reads);
        Assert.Empty(p.Repo.Writes);
        Assert.Empty(p.Repo.Pulls[7].Reviews);
        Assert.False(p.Repo.Pulls[7].Merged);
        Assert.Equal("open", p.Repo.Pulls[7].State);
    }

    [Fact]
    public async Task Aprovar_o_pr_e_mesclar_nao_registram_decisao_nenhuma_sobre_a_avaliacao_nem_mexem_nos_passos()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync(deliveredPullRequest: 7);
        var decisions = Decisions(p);
        var stepsBefore = p.TaskOf(task).Steps.Select(step => (step.Id, step.State)).ToList();

        await p.RunAsync(PrActions.Approve, 7, taskId: task);
        await p.RunAsync(PrActions.Merge, 7, taskId: task);

        Assert.True(p.Repo.Pulls[7].Merged);
        var view = await decisions.HandleAsync(ProtocolMethods.PipelineDecisionGet, new RequestParams(new JsonObject { ["projectId"] = p.ProjectId, ["taskId"] = task }), CancellationToken.None);
        Assert.Empty(view["iterations"]!["decisions"]!.AsArray());
        Assert.Equal(stepsBefore, p.TaskOf(task).Steps.Select(step => (step.Id, step.State)).ToList());
        // O merge fica como artefato auxiliar; nada vira "aprovado" na avaliação.
        Assert.DoesNotContain(p.TaskOf(task).Artifacts, artifact => artifact.Facts.TryGetValue("decision", out var decision) && decision == "approved" && artifact.Source == "spock");
    }

    [Fact]
    public void O_vocabulario_das_acoes_de_pr_nao_tem_a_aprovacao_da_avaliacao_e_o_da_decisao_nao_tem_acao_de_pr()
    {
        Assert.DoesNotContain(PrActions.All, action => action.Contains("evaluation", StringComparison.OrdinalIgnoreCase) || action.Contains("reject", StringComparison.OrdinalIgnoreCase));
        // "request_changes" existe nos dois lados com sentidos diferentes (alterações na avaliação × revisão no provedor): são métodos diferentes, de telas diferentes.
        var decisionKinds = new[] { DecisionKinds.ApproveEvaluation, DecisionKinds.RequestChanges, DecisionKinds.Reject };
        Assert.DoesNotContain(decisionKinds, kind => kind is "approve" or "merge");
        Assert.DoesNotContain(DecisionKinds.ApproveEvaluation, PrActions.All);
        Assert.Empty(ProtocolMethods.PullRequestWrite.Intersect(ProtocolMethods.PipelineDecision));
    }
}
