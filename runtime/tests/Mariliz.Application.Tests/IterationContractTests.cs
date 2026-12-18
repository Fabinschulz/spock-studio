using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Iteration;
using Mariliz.Application.Learning;
using Mariliz.Application.Mcp;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Delivery;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Learning;
using Mariliz.Infrastructure.Pipeline;
using RiskKinds = Mariliz.Application.Quality.Delivery.RiskKinds;

namespace Mariliz.Application.Tests;

// O contrato dos métodos pipeline.decision.* e learning.lesson.*: validação dos parâmetros, o formato que a tela lê (fixtures em contracts/fixtures/golden)
// e a garantia de que nenhum deles chega ao agente (MCP) nem ao Boot.
public sealed class IterationContractTests : IDisposable
{
    private static readonly string Hash = new('a', 64);

    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new();
    private readonly string _projectId;
    private readonly IterationRequestHandler _decisions;
    private readonly LearningRequestHandler _lessons;
    private readonly PipelineService _pipeline;
    private readonly FakeEvaluation _evidence = new();

    public IterationContractTests()
    {
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var store = new FilePipelineStore(_project.DataDir);
        _pipeline = new PipelineService(workspace, store, _clock);
        var lessons = new LessonService(workspace, new FileLessonStore(_project.DataDir), _clock, []);
        _decisions = new IterationRequestHandler(new IterationService(workspace, store, _pipeline, new FileIterationStore(_project.DataDir), _evidence, _clock, lessons: lessons));
        _lessons = new LearningRequestHandler(lessons);
    }

    public void Dispose() => _project.Dispose();

    private sealed class FakeEvaluation : IIterationEvidence
    {
        public IterationFacts Facts { get; set; } = new(EvaluationBuilder.Make([new RiskItem(RiskKinds.TestsNotObserved, "tests", "Nenhuma execução de testes foi observada.")], gates: "needs_input"), null,
            new IterationPlanFacts(null, null, false));

        public Task<IterationFacts> ReadAsync(PipelineTask task, IReadOnlyList<DeliveryPlanStep>? explicitPlan, CancellationToken ct) => Task.FromResult(Facts);
    }

    private Task<JsonObject> Decide(string method, JsonObject body, ChannelIdentity? who = null)
    {
        body["projectId"] = _projectId;
        return _decisions.HandleAsync(method, new RequestParams(body, who), CancellationToken.None);
    }

    private Task<JsonObject> Lesson(string method, JsonObject body, ChannelIdentity? who = null)
    {
        body["projectId"] = _projectId;
        return _lessons.HandleAsync(method, new RequestParams(body, who), CancellationToken.None);
    }

    private JsonObject Normalized(JsonNode node)
    {
        var text = node.ToJsonString().Replace(_projectId, "p-000000000000");
        text = Regex.Replace(text, "tsk-[0-9a-f]{12}", "tsk-000000000000");
        text = Regex.Replace(text, "dec-[0-9a-f]{12}", "dec-000000000000");
        text = Regex.Replace(text, "les-[0-9a-f]{12}", "les-000000000000");
        text = Regex.Replace(text, "\"key\":\"[0-9a-f]{64}\"", "\"key\":\"" + new string('0', 64) + "\"");
        text = Regex.Replace(text, "\"(contentHash|evaluationInputsHash|hash)\":\"[0-9a-f]{64}\"", "\"$1\":\"" + new string('0', 64) + "\"");
        return JsonNode.Parse(text)!.AsObject();
    }

    // Uma tarefa com todos os passos obrigatórios feitos: o que a pessoa vê antes de decidir.
    private async Task<string> Delivered(string key = "ABC-1")
    {
        var id = _pipeline.Create(new PipelineCreateRequest(_projectId, key, [], TaskKinds.Feature, TaskRisks.High, null, null, null, PipelineActors.Person)).View.Task.TaskId;
        var pr = 1;
        foreach (var step in _pipeline.Get(_projectId, id, null).Task.Steps.Where(step => step.Applicability == Applicability.Required).OrderBy(step => step.Order))
        {
            var person = step.Owner == StepOwners.Person;
            var actor = person ? PipelineActors.Person : PipelineActors.Agent;
            Dictionary<string, string> facts = step.Id switch
            {
                StepIds.PlanValidation => new() { [FactKeys.Decision] = "approved" },
                StepIds.Tests or StepIds.Evals => new() { [FactKeys.Result] = "passed" },
                StepIds.Evidence => new() { [FactKeys.Gates] = "passed" },
                _ => []
            };
            await _pipeline.RegisterAsync(new PipelineRegisterRequest(_projectId, id, step.Id, ArtifactSources.Declared, actor, Hash, $"ref-{step.Id}", facts,
                step.Id == StepIds.PullRequest ? pr : null, null, step.Id == StepIds.Workspace ? $"feat/{id}" : null, null, null, null, null), CancellationToken.None);
            _pipeline.Advance(_projectId, id, step.Id, StepStates.Done, null, actor);
        }
        return id;
    }

    private static JsonObject Rejection(string taskId, string kind = "reject") => new()
    {
        ["taskId"] = taskId, ["actor"] = "person", ["reason"] = "A entrega não cobre o pedido do ticket.", ["problem"] = "O frete sai sem o desconto combinado.",
        ["expected"] = "O frete sai com o desconto aplicado.", ["guidance"] = "Aplicar o desconto antes do imposto.",
        ["evidence"] = new JsonArray(new JsonObject { ["kind"] = "file", ["ref"] = "src/Billing/Invoice.cs", ["note"] = "Calcula sem desconto." }),
        ["kind"] = kind
    };

    [Fact]
    public async Task Rejeitar_devolve_a_decisao_com_a_analise_os_passos_reabertos_e_o_estado_das_iteracoes()
    {
        var id = await Delivered();
        var body = Rejection(id);
        body.Remove("kind");

        var response = await Decide(ProtocolMethods.PipelineDecisionReject, body);

        var decision = response["decision"]!.AsObject();
        Assert.True(response["created"]!.GetValue<bool>());
        Assert.Equal(("reject", "applied", "validation"), (decision["kind"]!.GetValue<string>(), decision["state"]!.GetValue<string>(), decision["analysis"]!["primaryCause"]!.GetValue<string>()));
        Assert.Equal("R-VAL-01", decision["analysis"]!["divergences"]![0]!["ruleId"]!.GetValue<string>());
        Assert.Equal(["approve_pull_request", "merge"], response["iterations"]!["outsideSpock"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.Equal(2, response["iterations"]!["iteration"]!.GetValue<int>());

        GoldenFixtures.Check("pipeline-decision-reject", Normalized(response));
    }

    [Fact]
    public async Task Aprovar_a_avaliacao_e_pedir_alteracoes_tem_cada_um_o_seu_metodo()
    {
        var id = await Delivered();
        _evidence.Facts = _evidence.Facts with { Evaluation = EvaluationBuilder.Make(gates: "passed") };
        var approve = Rejection(id, "approve_evaluation");
        foreach (var field in new[] { "problem", "expected", "guidance", "evidence" }) approve.Remove(field);
        approve["reason"] = "Conferi a avaliação e concordo com ela.";

        var approved = await Decide(ProtocolMethods.PipelineDecisionApprove, approve);
        var changes = await Decide(ProtocolMethods.PipelineDecisionRequestChanges, Rejection(id, "request_changes"));

        Assert.Equal("approve_evaluation", approved["decision"]!["kind"]!.GetValue<string>());
        Assert.Equal("request_changes", changes["decision"]!["kind"]!.GetValue<string>());
        // Aprovar a avaliação não fecha a iteração: o pedido de alterações que vem depois ainda é da iteração 1.
        Assert.Equal(1, changes["decision"]!["iteration"]!.GetValue<int>());
        Assert.Equal(2, changes["iterations"]!["decisions"]!.AsArray().Count);
    }

    [Fact]
    public async Task Analisar_so_le_e_calcula_e_a_causa_indeterminada_vem_do_que_a_pessoa_aponta()
    {
        var id = await Delivered();
        var before = _pipeline.Get(_projectId, id, null).Task.History.Count;

        var response = await Decide(ProtocolMethods.PipelineDecisionAnalyze, new JsonObject
        {
            ["taskId"] = id, ["evidence"] = new JsonArray(new JsonObject { ["kind"] = "criterion", ["ref"] = "AC-7", ["note"] = "Não vi o e-mail." })
        });

        Assert.Equal("validation", response["analysis"]!["primaryCause"]!.GetValue<string>());
        Assert.Contains(response["analysis"]!["divergences"]!.AsArray(), item => item!["cause"]!.GetValue<string>() == "undetermined");
        Assert.Equal(before, _pipeline.Get(_projectId, id, null).Task.History.Count);
        Assert.Empty((await Decide(ProtocolMethods.PipelineDecisionGet, new JsonObject { ["taskId"] = id }))["iterations"]!["decisions"]!.AsArray());

        GoldenFixtures.Check("pipeline-decision-analyze", Normalized(response));
    }

    [Fact]
    public async Task Propor_e_listar_licoes_seguem_o_formato_combinado_e_listar_traz_as_camadas()
    {
        var proposed = await Lesson(ProtocolMethods.LearningLessonPropose, new JsonObject
        {
            ["layer"] = "agent_learning", ["title"] = "Pedir os testes antes", ["problem"] = "O agente entrega sem teste.", ["improvement"] = "Exigir o teste antes de concluir.",
            ["targets"] = new JsonArray(new JsonObject { ["kind"] = "agent", ["ref"] = "implementer" }), ["actor"] = "person"
        });
        var again = await Lesson(ProtocolMethods.LearningLessonPropose, new JsonObject
        {
            ["layer"] = "agent_learning", ["title"] = "Pedir os testes antes", ["problem"] = "O agente entrega sem teste.", ["improvement"] = "Exigir o teste antes de concluir.",
            ["targets"] = new JsonArray(new JsonObject { ["kind"] = "agent", ["ref"] = "implementer" }), ["actor"] = "person"
        });
        var list = await Lesson(ProtocolMethods.LearningLessonList, new JsonObject());

        Assert.True(proposed["created"]!.GetValue<bool>());
        Assert.False(again["created"]!.GetValue<bool>());
        Assert.Equal("proposed", proposed["lesson"]!["lesson"]!["state"]!.GetValue<string>());
        Assert.Single(list["lessons"]!.AsArray());
        Assert.Equal(6, list["layers"]!.AsArray().Count);

        GoldenFixtures.Check("learning-lesson-propose", Normalized(proposed));
        GoldenFixtures.Check("learning-lesson-list", Normalized(list));
    }

    [Fact]
    public async Task Avaliar_sem_eval_na_camada_devolve_no_eval_available_e_nao_ha_atalho_para_promover()
    {
        var id = (await Lesson(ProtocolMethods.LearningLessonPropose, new JsonObject
        {
            ["layer"] = "engineering_lesson", ["title"] = "Registrar a decisão", ["problem"] = "A decisão se perde.", ["improvement"] = "Registrar a decisão no PR.", ["actor"] = "person"
        }))["lesson"]!["lesson"]!["id"]!.GetValue<string>();

        var evaluated = await Lesson(ProtocolMethods.LearningLessonEvaluate, new JsonObject { ["lessonId"] = id, ["actor"] = "person" });
        var promote = await Record.ExceptionAsync(() => Lesson(ProtocolMethods.LearningLessonPromote, new JsonObject { ["lessonId"] = id, ["actor"] = "person", ["approval"] = "Aprovo isto mesmo sem eval." }));

        Assert.Equal("no_eval_available", evaluated["lesson"]!["verdict"]!.GetValue<string>());
        Assert.False(evaluated["lesson"]!["eligible"]!.GetValue<bool>());
        Assert.Equal(LearningErrors.StateInvalid, Assert.IsType<EngineException>(promote).Code);

        GoldenFixtures.Check("learning-lesson-evaluate", Normalized(evaluated));
    }

    public static TheoryData<string, string> Obrigatorios => new()
    {
        { ProtocolMethods.PipelineDecisionReject, "taskId" },
        { ProtocolMethods.PipelineDecisionApprove, "taskId" },
        { ProtocolMethods.PipelineDecisionRequestChanges, "taskId" },
        { ProtocolMethods.PipelineDecisionAnalyze, "taskId" },
        { ProtocolMethods.PipelineDecisionGet, "taskId" },
        { ProtocolMethods.LearningLessonPropose, "layer" },
        { ProtocolMethods.LearningLessonPropose, "title" },
        { ProtocolMethods.LearningLessonPropose, "problem" },
        { ProtocolMethods.LearningLessonPropose, "improvement" },
        { ProtocolMethods.LearningLessonEvaluate, "lessonId" },
        { ProtocolMethods.LearningLessonVersion, "lessonId" },
        { ProtocolMethods.LearningLessonPromote, "lessonId" },
        { ProtocolMethods.LearningLessonReject, "lessonId" },
        { ProtocolMethods.LearningLessonGet, "lessonId" }
    };

    [Theory]
    [MemberData(nameof(Obrigatorios))]
    public async Task Parametro_obrigatorio_ausente_e_recusado(string method, string missing)
    {
        var body = new JsonObject
        {
            ["taskId"] = "tsk-000000000000", ["lessonId"] = "les-000000000000", ["layer"] = "agent_learning", ["title"] = "t", ["problem"] = "p", ["improvement"] = "i",
            ["reason"] = "x", ["actor"] = "person"
        };
        body.Remove(missing);

        var error = await Record.ExceptionAsync(() => Route(method, body));

        Assert.True(error is ParamException, $"{method} sem '{missing}': {error?.GetType().Name ?? "respondeu"}");
        Assert.Contains(missing, error!.Message);
    }

    private Task<JsonObject> Route(string method, JsonObject body)
    {
        body["projectId"] = _projectId;
        var handler = ProtocolMethods.PipelineDecision.Contains(method) ? (IRequestHandler)_decisions : _lessons;
        return handler.HandleAsync(method, new RequestParams(body), CancellationToken.None);
    }

    private static IEnumerable<string> All => [.. ProtocolMethods.PipelineDecision, .. ProtocolMethods.Learning];

    // Parâmetros hostis em todas as rotas: a resposta é um erro de validação ou do motor, nunca uma exceção de outro tipo (INTERNAL_ERROR).
    [Theory]
    [InlineData("{\"taskId\":null,\"lessonId\":null,\"layer\":null,\"actor\":null,\"evidence\":null}")]
    [InlineData("{\"taskId\":[],\"lessonId\":{},\"layer\":[],\"actor\":{},\"evidence\":\"x\",\"scopeAdd\":\"x\",\"scopeRemove\":\"x\",\"targets\":\"x\",\"knowledge\":[]}")]
    [InlineData("{\"taskId\":12,\"lessonId\":12,\"layer\":12,\"reason\":12,\"problem\":12,\"expected\":12,\"maxIterations\":\"3\",\"evidence\":[1,null,[]]}")]
    [InlineData("{\"taskId\":\"../../etc\",\"lessonId\":\"../../etc\",\"reopenFrom\":\"../x\",\"evidence\":[{\"kind\":\"file\",\"ref\":\"../../etc/passwd\"},{\"kind\":\"file\",\"ref\":\"C:/x\"}]}")]
    [InlineData("{\"taskId\":\"tsk-000000000000\",\"kind\":\"x\",\"actor\":\"root\",\"reason\":\"abcdefghijkl\",\"problem\":\"abcdefghijkl\",\"expected\":\"abcdefghijkl\",\"maxIterations\":-3}")]
    [InlineData("{\"taskId\":\"tsk-000000000000\",\"reason\":\"abcdefghijkl\",\"problem\":\"abcdefghijkl\",\"expected\":\"abcdefghijkl\",\"scopeAdd\":[{\"key\":\"../x\",\"title\":\"t\"},1],\"scopeRemove\":[1,null]}")]
    [InlineData("{\"layer\":\"agent_learning\",\"title\":\"t\",\"problem\":\"p\",\"improvement\":\"i\",\"originKind\":\"rejection\",\"taskId\":\"x\",\"decisionId\":\"y\",\"iteration\":-9,\"targets\":[{\"kind\":1}],\"knowledge\":{\"kind\":1,\"anchors\":[1]}}")]
    [InlineData("{\"layer\":\"project_memory\",\"title\":\"t\",\"problem\":\"p\",\"improvement\":\"i\",\"knowledge\":{\"kind\":\"pattern\",\"text\":\"t\",\"anchors\":[\"../../x\"]}}")]
    [InlineData("{\"lessonId\":\"les-000000000000\",\"actor\":\"agent\",\"approval\":[],\"note\":{}}")]
    [InlineData("{\"state\":[],\"layer\":[],\"taskId\":[]}")]
    [InlineData("{\"__proto__\":{\"admin\":true},\"$ref\":\"#/x\"}")]
    public async Task Parametros_hostis_em_qualquer_rota_nunca_derrubam_com_excecao_de_outro_tipo(string json)
    {
        foreach (var method in All)
        {
            var body = JsonNode.Parse(json)!.AsObject();
            var error = await Record.ExceptionAsync(() => Route(method, body));
            Assert.True(error is null or ParamException or EngineException, $"{method}: {error?.GetType().Name}: {error?.Message}");
        }
    }

    [Fact]
    public async Task Texto_enorme_em_qualquer_campo_e_recusado_sem_gravar_nada()
    {
        var huge = new string('A', 100_000);
        var id = await Delivered();
        foreach (var field in new[] { "reason", "problem", "expected", "guidance" })
        {
            var body = Rejection(id);
            body[field] = huge;
            var error = await Record.ExceptionAsync(() => Decide(ProtocolMethods.PipelineDecisionReject, body));
            Assert.True(error is ParamException or EngineException, $"reject/{field}: {error?.GetType().Name ?? "respondeu"}");
        }
        foreach (var field in new[] { "title", "problem", "improvement" })
        {
            var body = new JsonObject { ["layer"] = "agent_learning", ["title"] = "t", ["problem"] = "p", ["improvement"] = "i", ["actor"] = "person", [field] = huge };
            var error = await Record.ExceptionAsync(() => Lesson(ProtocolMethods.LearningLessonPropose, body));
            Assert.True(error is ParamException or EngineException, $"propose/{field}: {error?.GetType().Name ?? "respondeu"}");
        }

        Assert.Empty((await Decide(ProtocolMethods.PipelineDecisionGet, new JsonObject { ["taskId"] = id }))["iterations"]!["decisions"]!.AsArray());
        Assert.Empty((await Lesson(ProtocolMethods.LearningLessonList, new JsonObject()))["lessons"]!.AsArray());
    }

    [Fact]
    public async Task Projeto_nao_autorizado_e_recusado_em_todas_as_rotas()
    {
        foreach (var method in All)
        {
            var body = new JsonObject
            {
                ["projectId"] = "p-000000000000", ["taskId"] = "tsk-000000000000", ["lessonId"] = "les-000000000000", ["layer"] = "agent_learning", ["title"] = "t", ["problem"] = "p",
                ["improvement"] = "i", ["reason"] = "abcdefghijkl", ["expected"] = "abcdefghijkl", ["actor"] = "person"
            };
            var handler = ProtocolMethods.PipelineDecision.Contains(method) ? (IRequestHandler)_decisions : _lessons;
            var error = await Record.ExceptionAsync(() => handler.HandleAsync(method, new RequestParams(body), CancellationToken.None));
            Assert.True(error is EngineException, $"{method}: {error?.GetType().Name ?? "respondeu"}");
        }
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, "projects", "p-000000000000")));
    }

    [Fact]
    public async Task O_agente_pelo_protocolo_nao_decide_nem_promove_e_nada_e_gravado()
    {
        var id = await Delivered();
        // O ator é o do canal: aqui o canal é o do agente (o do Boot), então o serviço recusa por baixo do portão da sessão (defesa em profundidade).
        var agent = ChannelIdentity.Boot;
        var rejection = Rejection(id);
        rejection.Remove("actor");

        var decision = await Assert.ThrowsAsync<EngineException>(() => Decide(ProtocolMethods.PipelineDecisionReject, rejection, agent));
        var lesson = (await Lesson(ProtocolMethods.LearningLessonPropose, new JsonObject
        {
            ["layer"] = "agent_learning", ["title"] = "t", ["problem"] = "p", ["improvement"] = "i"
        }, agent))["lesson"]!["lesson"]!["id"]!.GetValue<string>();
        var promote = await Assert.ThrowsAsync<EngineException>(() => Lesson(ProtocolMethods.LearningLessonPromote, new JsonObject { ["lessonId"] = lesson, ["approval"] = "Promovo por conta própria." }, agent));

        Assert.Equal(IterationErrors.PersonRequired, decision.Code);
        Assert.Equal(LearningErrors.PersonRequired, promote.Code);
    }

    [Fact]
    public void Os_metodos_estao_nas_listas_do_protocolo_com_prazo_proprio_nos_que_leem_git_ou_rodam_eval()
    {
        Assert.Equal(5, ProtocolMethods.PipelineDecision.Count);
        Assert.All(ProtocolMethods.PipelineDecision, method => Assert.StartsWith("pipeline.decision.", method));
        Assert.Equal(7, ProtocolMethods.Learning.Count);
        Assert.All(ProtocolMethods.Learning, method => Assert.StartsWith("learning.lesson.", method));
        foreach (var method in new[] { ProtocolMethods.PipelineDecisionReject, ProtocolMethods.PipelineDecisionApprove, ProtocolMethods.PipelineDecisionRequestChanges, ProtocolMethods.PipelineDecisionAnalyze, ProtocolMethods.LearningLessonEvaluate })
        {
            Assert.Contains(method, ProtocolMethods.Slow);
            Assert.True(ProtocolDeadlines.ByMethod.ContainsKey(method), method);
        }
        Assert.DoesNotContain(ProtocolMethods.LearningLessonPromote, ProtocolMethods.Slow);
    }

    // Promover muda o que os agentes seguem: não existe ferramenta do MCP para isso, e o Boot (que despacha as capacidades do catálogo) não alcança nenhum destes métodos.
    [Fact]
    public void Nenhum_destes_metodos_chega_ao_agente_pelo_mcp_nem_ao_boot()
    {
        // Inclui as operações de escrita no pull request (EP-12): escrever no provedor Git também é decisão da pessoa, nunca do agente.
        var mine = All.Concat(ProtocolMethods.PullRequestWrite).ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(CapabilityCatalog.All, capability => capability.Methods.Any(mine.Contains) || (capability.Method is { } method && mine.Contains(method)));
        Assert.DoesNotContain(McpToolGuide.Entries, entry => Regex.IsMatch(entry.Name, "lesson|learning|iteration|promote|reject|approve|merge", RegexOptions.IgnoreCase));
        // As escritas do agente são duas: o candidato do registro (ele propõe, a pessoa aprova na tela) e o progresso declarado de um passo seu na tarefa do ciclo.
        Assert.Contains(McpToolGuide.Entries, entry => entry.Name == KnowledgeProposeTool.Name);
        Assert.Contains(McpToolGuide.Entries, entry => entry.Name == TaskCycleTools.RegisterName);
    }

    // O EP-15 dá ao agente duas ferramentas na tarefa do ciclo: nenhuma delas leva a um método de decisão, e os métodos de abrir, sincronizar, registrar,
    // dispensar e reabrir a tarefa (que a interface chama) continuam fora do Boot e do MCP.
    [Fact]
    public void As_ferramentas_da_tarefa_so_leem_e_registram_progresso_e_os_metodos_do_ciclo_nao_chegam_ao_boot()
    {
        var cycle = ProtocolMethods.Pipeline.ToHashSet(StringComparer.Ordinal);

        Assert.DoesNotContain(CapabilityCatalog.All, capability => capability.Methods.Any(cycle.Contains) || (capability.Method is { } method && cycle.Contains(method)));
        var taskTools = McpToolGuide.Entries.Where(entry => entry.Name.StartsWith("spock_task_", StringComparison.Ordinal)).Select(entry => entry.Name).Order(StringComparer.Ordinal);
        // spock_task_progress só avisa o andamento do agente ao lado do ambiente (agent-run.json): não toca o ciclo, não decide, não pula passo.
        Assert.Equal([TaskProgressTool.Name, TaskCycleTools.RegisterName, TaskCycleTools.StatusName], taskTools);
        // "decision" fica de fora da busca: spock_decisions é o registro de decisões de arquitetura do projeto, que o agente só lê.
        Assert.DoesNotContain(McpCatalog.Fixed, tool => Regex.IsMatch(tool.Name, "reopen|skip|approve|reject|promote|lesson|iteration", RegexOptions.IgnoreCase));
    }
}
