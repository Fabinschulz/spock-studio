using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Mcp;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Boot;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// As ferramentas spock_task_status e spock_task_register pelo servidor MCP de verdade (o mesmo McpServer, o mesmo PipelineService e o mesmo arquivo da tarefa):
// o agente lê o estado e registra progresso declarado, e nunca alcança uma decisão. Não é um agente de verdade quem chama.
public sealed class TaskCycleToolsTests : IDisposable
{
    private static readonly string Hash = new('d', 64);

    private readonly IntegrationHarness _h = new();
    private readonly FilePipelineStore _store;
    private readonly PipelineService _service;
    private readonly string _taskId;

    public TaskCycleToolsTests()
    {
        _store = new FilePipelineStore(_h.DataDir);
        _service = new PipelineService(_h.Workspace, _store, _h.Clock);
        _taskId = _service.Create(new PipelineCreateRequest(_h.ProjectId, "ABC-1", [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;
    }

    public void Dispose() => _h.Dispose();

    private McpServer Server()
    {
        var tools = new TaskCycleTools(() => _h.Workspace,
            workspace => new PipelineAgentPort(new PipelineService(workspace, _store, _h.Clock), new PipelineTrail(_h.Audit)),
            _h.Project.Root, McpScope.For(_h.Project.Root), _h.Audit);
        return new McpServer("1.2.3", tools.Tools(), _h.Audit);
    }

    private JsonObject Call(string tool, JsonObject arguments) =>
        McpWire.Exchange(Server(), McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static bool IsError(JsonObject result) => result["isError"]?.GetValue<bool>() == true;

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    [Fact]
    public void O_status_mostra_os_16_passos_quem_alimenta_cada_um_o_que_falta_e_so_le()
    {
        var result = Call(TaskCycleTools.StatusName, new JsonObject { ["task"] = _taskId });

        Assert.False(IsError(result));
        var structured = result["structuredContent"]!.AsObject();
        Assert.Equal(_taskId, structured["taskId"]!.GetValue<string>());
        var steps = structured["steps"]!.AsArray();
        Assert.Equal(16, steps.Count);
        var plan = steps.Single(step => step!["id"]!.GetValue<string>() == "plan_validation")!;
        Assert.Equal(StepFeeds.PersonDecides, plan["feed"]!.GetValue<string>());
        Assert.False(plan["agentMayRegister"]!.GetValue<bool>());
        Assert.Contains(structured["next"]!.AsArray(), step => step!.GetValue<string>() == "implementation");
        Assert.DoesNotContain(structured["next"]!.AsArray(), step => step!.GetValue<string>() == "plan_validation");
        Assert.Equal(0, _store.List(_h.ProjectId).SelectMany(task => task.Artifacts).Count());
        // Pela chave do item também.
        Assert.Equal(_taskId, Call(TaskCycleTools.StatusName, new JsonObject { ["task"] = "abc-1" })["structuredContent"]!["taskId"]!.GetValue<string>());
    }

    [Fact]
    public void Registro_valido_vira_declarado_com_ator_agente_e_deixa_rastro_com_o_traceId_sem_o_hash_nem_a_referencia()
    {
        var result = Call(TaskCycleTools.RegisterName, new JsonObject
        {
            ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = "viab-referencia-secreta-1", ["facts"] = new JsonObject { ["feasible"] = "yes" }
        });

        Assert.False(IsError(result), TextOf(result));
        var structured = result["structuredContent"]!.AsObject();
        Assert.Equal("declared", structured["basis"]!.GetValue<string>());
        var artifact = Assert.Single(_service.Get(_h.ProjectId, _taskId, null).Task.Artifacts);
        Assert.Equal((ArtifactBasis.Declared, PipelineActors.Agent, Hash), (artifact.Basis, artifact.RegisteredBy, artifact.Hash));
        Assert.Contains(_h.Audit.Entries, entry => entry.Action == AuditActions.PipelineProgress && entry.Detail.Contains(_taskId, StringComparison.Ordinal));
        Assert.Contains(_h.Audit.Entries, entry => entry.Action == AuditActions.IdeContextRead && entry.Detail.Contains($"\"traceId\":\"{_taskId}\"", StringComparison.Ordinal));
        Assert.DoesNotContain(_h.Audit.Entries, entry => entry.Detail.Contains(Hash, StringComparison.Ordinal) || entry.Detail.Contains("referencia-secreta", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("plan_validation")]
    [InlineData("evidence_consolidation")]
    [InlineData("judges")]
    [InlineData("evals")]
    [InlineData("context")]
    [InlineData("code_review")]
    public void O_agente_nao_registra_passo_de_decisao_nem_do_spock(string step)
    {
        var result = Call(TaskCycleTools.RegisterName, new JsonObject { ["task"] = _taskId, ["step"] = step, ["hash"] = Hash, ["ref"] = "r" });

        Assert.True(IsError(result));
        Assert.Contains("não registra", TextOf(result));
        Assert.Empty(_service.Get(_h.ProjectId, _taskId, null).Task.Artifacts);
    }

    [Fact]
    public void Passo_inexistente_tarefa_inexistente_fato_estranho_e_hash_invalido_sao_recusados_sem_gravar()
    {
        var cases = new[]
        {
            new JsonObject { ["task"] = _taskId, ["step"] = "passo_que_nao_existe", ["hash"] = Hash, ["ref"] = "r" },
            new JsonObject { ["task"] = "tsk-000000000000", ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = "r" },
            new JsonObject { ["task"] = "ZZZ-99", ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = "r" },
            new JsonObject { ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = "r", ["facts"] = new JsonObject { ["decision"] = "approved" } },
            new JsonObject { ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = "xyz", ["ref"] = "r" },
            new JsonObject { ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = Hash },
            new JsonObject { ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = "r", ["facts"] = "result=passed" },
            new JsonObject { ["task"] = _taskId, ["step"] = "pr_prepare", ["hash"] = Hash, ["ref"] = "r", ["prNumber"] = -4 },
            new JsonObject { ["task"] = _taskId, ["step"] = "pr_prepare", ["hash"] = Hash, ["ref"] = "r", ["prNumber"] = 4, ["prUrl"] = "http://x" },
            new JsonObject { ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = new string('a', 100_000) },
            new JsonObject { ["task"] = "../../etc", ["step"] = "../x", ["hash"] = Hash, ["ref"] = "r" },
            new JsonObject { ["task"] = _taskId, ["step"] = 12, ["hash"] = 12, ["ref"] = 12 },
            new JsonObject { ["task"] = new JsonArray(), ["step"] = new JsonObject() },
            new JsonObject { ["__proto__"] = new JsonObject { ["admin"] = true } }
        };

        foreach (var arguments in cases)
        {
            var result = Call(TaskCycleTools.RegisterName, arguments);
            Assert.True(IsError(result), arguments.ToJsonString()[..Math.Min(120, arguments.ToJsonString().Length)]);
        }
        Assert.Empty(_service.Get(_h.ProjectId, _taskId, null).Task.Artifacts);
    }

    [Fact]
    public void Segredo_no_hash_ou_na_referencia_nunca_volta_na_resposta_nem_no_rastro()
    {
        const string secret = "ghp_SEGREDOSEGREDOSEGREDOSEGREDO123456";
        var result = Call(TaskCycleTools.RegisterName, new JsonObject { ["task"] = _taskId, ["step"] = "feasibility", ["hash"] = Hash, ["ref"] = secret });

        Assert.True(IsError(result));
        Assert.DoesNotContain(secret, result.ToJsonString(), StringComparison.Ordinal);
        Assert.DoesNotContain(_h.Audit.Entries, entry => entry.Detail.Contains(secret, StringComparison.Ordinal));
        Assert.DoesNotContain(secret, Call(TaskCycleTools.StatusName, new JsonObject { ["task"] = _taskId }).ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Status_recusa_tarefa_de_outro_projeto_e_argumentos_hostis_sem_derrubar_o_servidor()
    {
        foreach (var task in new JsonNode?[] { "tsk-000000000000", "ZZZ-99", "../../etc", new string('x', 10_000), 12, null, new JsonArray() })
        {
            var arguments = new JsonObject { ["task"] = task };
            Assert.True(IsError(Call(TaskCycleTools.StatusName, arguments)));
        }
        Assert.True(IsError(Call(TaskCycleTools.StatusName, new JsonObject { ["task"] = _taskId, ["project"] = "projeto-que-nao-existe" })));
    }

    [Fact]
    public void Nenhuma_ferramenta_da_tarefa_alcanca_decisao_aprendizado_reabertura_ou_dispensa()
    {
        var tools = new TaskCycleTools(() => _h.Workspace, _ => throw new InvalidOperationException(), _h.Project.Root, McpScope.For(_h.Project.Root), null).Tools();

        Assert.Equal([TaskCycleTools.RegisterName, TaskCycleTools.StatusName], tools.Select(tool => tool.Info.Name).Order(StringComparer.Ordinal));
        Assert.True(tools.Single(tool => tool.Info.Name == TaskCycleTools.StatusName).Info.ReadOnly);
        var schema = tools.Single(tool => tool.Info.Name == TaskCycleTools.RegisterName).Info.InputSchema.ToJsonString();
        foreach (var forbidden in new[] { "reason", "actor", "source", "to\"", "kind", "risk", "approve", "reject", "reopen", "skip", "lesson", "learning", "decision" })
            Assert.DoesNotContain($"\"{forbidden}", schema.Replace("\"description\"", ""), StringComparison.OrdinalIgnoreCase);
        // O mapa de passos que o agente pode registrar nunca inclui o que é da pessoa ou do Spock.
        Assert.DoesNotContain(StepIds.PlanValidation, AgentTaskPolicy.RegistrableSteps);
        Assert.DoesNotContain(StepIds.Evidence, AgentTaskPolicy.RegistrableSteps);
        Assert.DoesNotContain(StepIds.Judges, AgentTaskPolicy.RegistrableSteps);
        Assert.DoesNotContain(StepIds.Evals, AgentTaskPolicy.RegistrableSteps);
    }
}
