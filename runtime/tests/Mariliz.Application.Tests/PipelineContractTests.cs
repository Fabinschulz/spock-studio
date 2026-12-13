using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// O contrato dos métodos pipeline.task.*: validação dos parâmetros e o formato que a tela e o agente vão ler (fixtures em contracts/fixtures/golden).
public sealed class PipelineContractTests : IDisposable
{
    private static readonly string Hash = new('a', 64);

    private readonly TempProject _project = new();
    private readonly string _projectId;
    private readonly PipelineRequestHandler _handler;

    public PipelineContractTests()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var store = new FilePipelineStore(_project.DataDir);
        var service = new PipelineService(workspace, store, _clock);
        var cycle = new PipelineCycle(service, store, new PipelineAttachments(store, _clock), new PipelineTrail(null), _clock);
        _handler = new PipelineRequestHandler(service, cycle);
    }

    private readonly FakeClock _clock = new();

    public void Dispose() => _project.Dispose();

    private Task<JsonObject> Call(string method, JsonObject body)
    {
        body["projectId"] = _projectId;
        return _handler.HandleAsync(method, new RequestParams(body), CancellationToken.None);
    }

    private JsonObject Normalized(JsonNode node)
    {
        var text = node.ToJsonString().Replace(_projectId, "p-000000000000");
        text = Regex.Replace(text, "tsk-[0-9a-f]{12}", "tsk-000000000000");
        return JsonNode.Parse(text)!.AsObject();
    }

    private async Task<JsonObject> Created(string key = "ABC-1") =>
        await Call(ProtocolMethods.PipelineTaskCreate, new JsonObject { ["key"] = key, ["kind"] = "bugfix", ["risk"] = "low", ["actor"] = "person" });

    private static string TaskId(JsonObject response) => response["task"]!["taskId"]!.GetValue<string>();

    [Fact]
    public async Task Criar_devolve_a_tarefa_com_os_16_passos_o_estado_derivado_e_a_prontidao_de_cada_um()
    {
        var response = await Created();

        Assert.True(response["created"]!.GetValue<bool>());
        var task = response["task"]!.AsObject();
        Assert.Equal("pipeline.task.v1", task["contract"]!.GetValue<string>());
        Assert.Equal("open", task["status"]!.GetValue<string>());
        Assert.Equal("intake", task["currentStep"]!.GetValue<string>());
        Assert.Equal(16, task["steps"]!.AsArray().Count);
        Assert.Equal(16, response["readiness"]!.AsArray().Count);
        Assert.Equal("bugfix", task["classification"]!["kind"]!.GetValue<string>());
        var again = await Created();
        Assert.False(again["created"]!.GetValue<bool>());
        Assert.Equal(TaskId(response), TaskId(again));

        GoldenFixtures.Check("pipeline-task-create", Normalized(response));
    }

    [Fact]
    public async Task Registrar_e_avancar_mostram_o_passo_feito_o_artefato_e_o_que_falta_no_seguinte()
    {
        var id = TaskId(await Created());
        var registered = await Call(ProtocolMethods.PipelineTaskRegister, new JsonObject { ["taskId"] = id, ["stepId"] = "intake", ["hash"] = Hash, ["ref"] = "ticket-1", ["actor"] = "agent" });
        Assert.True(registered["created"]!.GetValue<bool>());
        var done = await Call(ProtocolMethods.PipelineTaskAdvance, new JsonObject { ["taskId"] = id, ["stepId"] = "intake", ["to"] = "done", ["actor"] = "agent" });

        Assert.Equal("done", done["task"]!["steps"]![0]!["state"]!.GetValue<string>());
        Assert.Equal("context", done["task"]!["currentStep"]!.GetValue<string>());
        var artifact = done["task"]!["artifacts"]![0]!;
        Assert.Equal(("ticket_snapshot", "declared", Hash), (artifact["kind"]!.GetValue<string>(), artifact["basis"]!.GetValue<string>(), artifact["hash"]!.GetValue<string>()));
        var context = done["readiness"]!.AsArray().Single(item => item!["stepId"]!.GetValue<string>() == "context")!;
        Assert.True(context["canStart"]!.GetValue<bool>());
        Assert.False(context["canComplete"]!.GetValue<bool>());
        Assert.Equal("output", context["missing"]![0]!["kind"]!.GetValue<string>());

        GoldenFixtures.Check("pipeline-task-progress", Normalized(done));
    }

    [Fact]
    public async Task Listar_e_pegar_pela_chave_seguem_o_formato_combinado()
    {
        var id = TaskId(await Created("ABC-1"));
        // A lista vai da atualizada há menos tempo para a mais antiga; sem tempo diferente, o desempate seria o id sorteado.
        _clock.UtcNow = _clock.UtcNow.AddMinutes(5);
        await Created("ABC-2");

        var list = await Call(ProtocolMethods.PipelineTaskList, new JsonObject());
        var byKey = await Call(ProtocolMethods.PipelineTaskGet, new JsonObject { ["key"] = "ABC-1" });
        var filtered = await Call(ProtocolMethods.PipelineTaskList, new JsonObject { ["status"] = "done" });

        Assert.Equal(2, list["tasks"]!.AsArray().Count);
        Assert.Empty(filtered["tasks"]!.AsArray());
        Assert.Equal(id, TaskId(byKey));
        Assert.Equal(["taskId", "key", "kind", "risk", "status", "currentStep", "branch", "pullRequest", "requiredDone", "requiredTotal", "updatedAt"],
            list["tasks"]![0]!.AsObject().Select(pair => pair.Key));

        GoldenFixtures.Check("pipeline-task-list", Normalized(list));
    }

    [Fact]
    public async Task Recusa_da_guarda_chega_como_erro_do_motor_com_codigo_estavel_e_o_que_falta()
    {
        var id = TaskId(await Created());

        var error = await Assert.ThrowsAsync<EngineException>(() => Call(ProtocolMethods.PipelineTaskAdvance, new JsonObject { ["taskId"] = id, ["stepId"] = "intake", ["to"] = "done" }));

        Assert.Equal("TASK_OUTPUT_MISSING", error.Code);
        Assert.Contains("ticket_snapshot", error.Message);
    }

    public static TheoryData<string, string> Obrigatorios => new()
    {
        { ProtocolMethods.PipelineTaskCreate, "key" },
        { ProtocolMethods.PipelineTaskAdvance, "taskId" },
        { ProtocolMethods.PipelineTaskAdvance, "to" },
        { ProtocolMethods.PipelineTaskRegister, "stepId" },
        { ProtocolMethods.PipelineTaskSkip, "taskId" },
        { ProtocolMethods.PipelineTaskReopen, "stepId" }
    };

    [Theory]
    [MemberData(nameof(Obrigatorios))]
    public async Task Parametro_obrigatorio_ausente_e_recusado(string method, string missing)
    {
        var body = new JsonObject { ["key"] = "ABC-1", ["taskId"] = "tsk-000000000000", ["stepId"] = "intake", ["to"] = "done", ["reason"] = "x" };
        body.Remove(missing);

        var error = await Record.ExceptionAsync(() => Call(method, body));

        Assert.True(error is ParamException, $"{method} sem '{missing}': {error?.GetType().Name ?? "respondeu"}");
        Assert.Contains(missing, error!.Message);
    }

    // Parâmetros hostis em todas as rotas: a resposta é um erro de validação ou do motor, nunca uma exceção de outro tipo (INTERNAL_ERROR).
    [Theory]
    [InlineData("{\"key\":null,\"taskId\":null,\"stepId\":null,\"to\":null}")]
    [InlineData("{\"key\":[],\"taskId\":{},\"stepId\":[],\"to\":{},\"keys\":\"x\",\"facts\":[]}")]
    [InlineData("{\"key\":12,\"taskId\":12,\"stepId\":12,\"to\":12,\"hash\":12,\"ref\":12,\"facts\":{\"a\":1}}")]
    [InlineData("{\"key\":\"../../etc\",\"taskId\":\"../../etc\",\"stepId\":\"../x\",\"to\":\"../x\",\"ref\":\"../../x\",\"branch\":\"../x\",\"keys\":[\"../x\"]}")]
    [InlineData("{\"key\":\"ABC-1\",\"kind\":\"x\",\"risk\":\"y\",\"actor\":\"root\",\"planId\":\"pln-000000000000\",\"planVersion\":-3}")]
    [InlineData("{\"key\":\"ABC-1\",\"keys\":[null,1,{}],\"request\":[],\"planId\":123,\"planVersion\":\"1\"}")]
    [InlineData("{\"taskId\":\"tsk-000000000000\",\"stepId\":\"intake\",\"to\":\"done\",\"reason\":[],\"actor\":{},\"source\":{},\"prNumber\":\"7\",\"prUrl\":[],\"sourceVersion\":1.5}")]
    [InlineData("{\"taskId\":\"tsk-000000000000\",\"stepId\":\"pr_prepare\",\"hash\":\"xyz\",\"prNumber\":99999999999,\"prUrl\":\"http://x\",\"facts\":{\"BAD KEY\":\"v\"}}")]
    [InlineData("{\"taskId\":\"tsk-000000000000\",\"stepId\":\"workspace\",\"source\":\"task_environment\",\"branch\":\"../../x\"}")]
    [InlineData("{\"taskId\":\"tsk-000000000000\",\"stepId\":\"risk\",\"kind\":\"x\",\"risk\":\"y\",\"hash\":\"aaaaaaaaaaaaaaaa\",\"ref\":\"r\"}")]
    [InlineData("{\"status\":[],\"key\":[]}")]
    [InlineData("{\"__proto__\":{\"admin\":true},\"$ref\":\"#/x\"}")]
    public async Task Parametros_hostis_em_qualquer_rota_nunca_derrubam_com_excecao_de_outro_tipo(string json)
    {
        foreach (var method in ProtocolMethods.Pipeline)
        {
            var body = JsonNode.Parse(json)!.AsObject();
            var error = await Record.ExceptionAsync(() => Call(method, body));
            Assert.True(error is null or ParamException or EngineException, $"{method}: {error?.GetType().Name}: {error?.Message}");
        }
    }

    [Fact]
    public async Task Texto_enorme_em_qualquer_campo_e_recusado_sem_gravar_nada()
    {
        var huge = new string('A', 100_000);
        // "actor" não entra: o ator vem do canal e o campo do pedido nem é lido.
        foreach (var field in new[] { "key", "kind", "risk", "request", "planId" })
        {
            var body = new JsonObject { ["key"] = "ABC-1", [field] = huge };
            var error = await Record.ExceptionAsync(() => Call(ProtocolMethods.PipelineTaskCreate, body));
            Assert.True(error is ParamException or EngineException, $"create/{field}: {error?.GetType().Name ?? "respondeu"}");
        }
        var id = TaskId(await Created());
        foreach (var field in new[] { "hash", "ref", "branch", "prUrl", "sourceId", "kind", "risk", "source" })
        {
            var body = new JsonObject { ["taskId"] = id, ["stepId"] = "intake", [field] = huge };
            var error = await Record.ExceptionAsync(() => Call(ProtocolMethods.PipelineTaskRegister, body));
            Assert.True(error is ParamException or EngineException, $"register/{field}: {error?.GetType().Name ?? "respondeu"}");
        }
        var reason = await Record.ExceptionAsync(() => Call(ProtocolMethods.PipelineTaskReopen, new JsonObject { ["taskId"] = id, ["stepId"] = "intake", ["reason"] = huge }));
        Assert.True(reason is EngineException);
        var snapshot = await Call(ProtocolMethods.PipelineTaskGet, new JsonObject { ["taskId"] = id });
        Assert.Empty(snapshot["task"]!["artifacts"]!.AsArray());
    }

    [Fact]
    public async Task Projeto_nao_autorizado_e_recusado_em_todas_as_rotas()
    {
        foreach (var method in ProtocolMethods.Pipeline)
        {
            var body = new JsonObject { ["projectId"] = "p-000000000000", ["key"] = "ABC-1", ["taskId"] = "tsk-000000000000", ["stepId"] = "intake", ["to"] = "done", ["reason"] = "x" };
            var error = await Record.ExceptionAsync(() => _handler.HandleAsync(method, new RequestParams(body), CancellationToken.None));
            Assert.True(error is EngineException, $"{method}: {error?.GetType().Name ?? "respondeu"}");
        }
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, "projects", "p-000000000000")));
    }

    [Fact]
    public void Os_metodos_estao_na_lista_do_protocolo_e_o_registrar_tem_prazo_proprio()
    {
        Assert.Equal(10, ProtocolMethods.Pipeline.Count);
        Assert.All(ProtocolMethods.Pipeline, method => Assert.StartsWith("pipeline.task.", method));
        Assert.Contains(ProtocolMethods.PipelineTaskRegister, ProtocolMethods.Slow);
        Assert.True(ProtocolDeadlines.ByMethod.ContainsKey(ProtocolMethods.PipelineTaskRegister));
        Assert.DoesNotContain(ProtocolMethods.PipelineTaskAdvance, ProtocolMethods.Slow);
        // Sincronizar lê git e o índice como o registrar: mesmo prazo, e é lento.
        Assert.Contains(ProtocolMethods.PipelineTaskSync, ProtocolMethods.Slow);
        Assert.Equal(ProtocolDeadlines.ByMethod[ProtocolMethods.PipelineTaskRegister], ProtocolDeadlines.ByMethod[ProtocolMethods.PipelineTaskSync]);
    }

    [Fact]
    public async Task Abrir_nunca_vira_erro_de_criacao_e_sincronizar_e_o_handoff_devolvem_o_formato_que_a_tela_le()
    {
        var opened = await Call(ProtocolMethods.PipelineTaskOpen, new JsonObject { ["key"] = "ABC-1", ["runId"] = "run-1" });
        Assert.True(opened["created"]!.GetValue<bool>());
        Assert.Null(opened["warning"]);
        Assert.StartsWith("tsk-", opened["taskId"]!.GetValue<string>());
        var again = await Call(ProtocolMethods.PipelineTaskOpen, new JsonObject { ["key"] = "abc-1" });
        Assert.False(again["created"]!.GetValue<bool>());
        Assert.Equal(opened["taskId"]!.GetValue<string>(), again["taskId"]!.GetValue<string>());
        GoldenFixtures.Check("pipeline-task-open", Normalized(opened));

        var synced = await Call(ProtocolMethods.PipelineTaskSync, new JsonObject { ["key"] = "ABC-1" });
        Assert.Equal(16, synced["task"]!["steps"]!.AsArray().Count);
        Assert.Equal(PipelineCycle.Feeds.Count, synced["items"]!.AsArray().Count);
        Assert.All(synced["items"]!.AsArray(), item => Assert.NotEqual("registered", item!["result"]!.GetValue<string>()));
        GoldenFixtures.Check("pipeline-task-sync", Normalized(synced));

        var handoff = await Call(ProtocolMethods.PipelineTaskHandoff, new JsonObject { ["key"] = "ABC-1", ["agent"] = "claude" });
        Assert.True(handoff["registered"]!.GetValue<bool>());
        Assert.True(handoff["changed"]!.GetValue<bool>());
        GoldenFixtures.Check("pipeline-task-handoff", Normalized(handoff));
        var task = await Call(ProtocolMethods.PipelineTaskGet, new JsonObject { ["key"] = "ABC-1" });
        Assert.Contains(task["task"]!["artifacts"]!.AsArray(), artifact => artifact!["kind"]!.GetValue<string>() == "agent_handoff");
    }

    [Fact]
    public async Task Abrir_com_chave_hostil_devolve_aviso_ou_erro_de_parametro_nunca_cria_nada()
    {
        var error = await Record.ExceptionAsync(() => Call(ProtocolMethods.PipelineTaskOpen, new JsonObject { ["key"] = "../../etc" }));
        Assert.True(error is ParamException or EngineException);
        var listed = await Call(ProtocolMethods.PipelineTaskList, new JsonObject());
        Assert.Empty(listed["tasks"]!.AsArray());
    }
}
