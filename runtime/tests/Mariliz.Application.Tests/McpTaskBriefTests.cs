using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Cloud;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// INT-07: o brief da tarefa em spock_boot. Pedido de mudança ou de investigação ganha tipo, risco, contexto, restrições e um plano que muda
// com o pedido; sem modelo, sem escrita no projeto, sem o texto do pedido na trilha nem em ficha persistida.
public sealed class McpTaskBriefTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly TiktokenTokenizers Tokenizers = new();
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private IKnowledgeSearchRuntime? _search;
    private TimeSpan? _budget;

    // Os seis pedidos do cenário R4 da auditoria (docs/integration-audit/spock-integration-audit.md, §9).
    private const string Bug = "corrigir o bug do botão salvar";
    private const string Security = "corrigir a vulnerabilidade de SQL injection na tela de login";
    private const string Feature = "criar uma nova funcionalidade para exportar o relatório em CSV";
    private const string MultiModule = "alterar o contexto, a busca e a interface para mostrar a data de cada trecho";
    private const string Refactor = "refatorar o serviço de Boot";
    private const string Investigation = "investigar por que a busca demora, sem alterar nada";

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private BootService Compose(WorkspaceAuthorizer workspace, string projectId)
    {
        var files = new TestFilesFactory();
        var hub = new IntegrationHub(new FileIntegrationStore(_project.DataDir), new FileSyncedDataStore(_project.DataDir), new MemoryVault(), new ConnectorRegistry([]),
            workspace, _clock, _audit);
        var profiles = new FileTechnologyProfileStore(_project.DataDir);
        var harness = new HarnessStatusService(workspace, files, _clock);
        return McpBootComposer.Create(projectId, workspace, _clock, _audit, new FileBootStore(_project.DataDir),
            new ContextEngine(workspace, harness, profiles, Tokenizers, _clock, hub), files, profiles, new FileRunStore(_project.DataDir), hub,
            LocalCloudHub.Create(_project.DataDir, workspace, _clock, _audit), new ManagementService(workspace, hub, _clock),
            (id, _) => Task.FromResult(new KnowledgeRefresh(id, KnowledgeRefreshOutcomes.UpToDate, Now, 0, 0, 0, 0, 0, 0, 0, true)));
    }

    private TaskBriefReader? Reader(WorkspaceAuthorizer workspace)
    {
        var files = new TestFilesFactory();
        var prompts = _search is null ? null : new PromptBriefService(workspace, files, new FileDecisionStore(_project.DataDir), _search, _project.DataDir);
        return new TaskBriefReader(prompts, new FileTechnologyProfileStore(_project.DataDir), new HarnessStatusService(workspace, files, _clock), _budget);
    }

    private McpServer Server(bool withBrief = true) =>
        new("1.2.3", new BootTool(Workspace, Compose, _project.Root, McpScope.For(_project.Root), _audit, withBrief ? Reader : null).Tools());

    private JsonObject Call(string request, bool withBrief = true) =>
        McpWire.Exchange(Server(withBrief), McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = BootTool.Name, ["arguments"] = new JsonObject { ["request"] = request } }))[^1]["result"]!.AsObject();

    private static JsonObject? Brief(JsonObject result) => result["structuredContent"]!["brief"]?.AsObject();

    private static string[] Strings(JsonNode? node) => [.. node!.AsArray().Select(item => item!.GetValue<string>())];

    private static string[] StepIds(TaskBrief brief) => [.. brief.Plan.Steps.Select(step => step.Id)];

    private static string[] StepIds(JsonObject brief) => [.. brief["plan"]!["steps"]!.AsArray().Select(step => step!["id"]!.GetValue<string>())];

    private static string Text(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static bool Valid(JsonObject result) => ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_boot.output.schema.json"), result["structuredContent"]);

    private IReadOnlyList<string> DataFiles() =>
        [.. Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_project.DataDir, path).Replace('\\', '/')).Order(StringComparer.Ordinal)];

    private JsonObject Hit(string path, string body, int line = 1, string heading = "")
    {
        _project.Write(path, body);
        return new JsonObject { ["filePath"] = path, ["hash"] = Hashing.Sha256(body), ["heading"] = heading, ["startLine"] = line, ["kind"] = "code", ["body"] = body };
    }

    // ---------- tipo e risco, só pelo pedido ----------

    [Theory]
    [InlineData(Bug, TaskKinds.Bugfix, TaskRisks.Low)]
    [InlineData(Security, TaskKinds.Security, TaskRisks.High)]
    [InlineData(Feature, TaskKinds.Feature, TaskRisks.Medium)]
    [InlineData(MultiModule, TaskKinds.Feature, TaskRisks.Medium)]
    [InlineData(Refactor, TaskKinds.Refactor, TaskRisks.Medium)]
    [InlineData(Investigation, TaskKinds.Investigation, TaskRisks.Low)]
    [InlineData("investigue por que a gravação do pedido falha", TaskKinds.Investigation, TaskRisks.Low)]
    [InlineData("investigar e corrigir o bug da gravação do pedido", TaskKinds.Bugfix, TaskRisks.Low)]
    [InlineData("fix the null reference in the order service", TaskKinds.Bugfix, TaskRisks.Low)]
    [InlineData("corrigir a validação do token no login", TaskKinds.Bugfix, TaskRisks.High)]
    [InlineData("atualizar as dependências do package.json", TaskKinds.Feature, TaskRisks.Medium)]
    [InlineData("Quais tecnologias o projeto usa?", TaskKinds.Other, TaskRisks.Low)]
    [InlineData("Configurar meu ambiente de engenharia", TaskKinds.Other, TaskRisks.Low)]
    public void O_tipo_e_o_risco_saem_das_palavras_do_pedido_sem_modelo(string request, string kind, string risk)
    {
        var read = TaskSignalReader.Read(request);

        Assert.Equal((kind, risk), (read.Kind, read.Risk));
    }

    [Fact]
    public void Os_sinais_sao_vocabulario_fechado_e_o_pedido_nao_volta_neles()
    {
        var read = TaskSignalReader.Read("corrigir o upload de ZEBRA-AZUL em src/Pedidos/Frete.cs e no package.json, mudando o contrato da API publica");

        Assert.Contains("security:upload", read.Signals);
        Assert.Contains("contract:public", read.Signals);
        Assert.Contains("manifest:package.json", read.Signals);
        Assert.Contains("size:cited_files=2", read.Signals);
        Assert.Equal(["src/Pedidos/Frete.cs", "package.json"], read.CitedPaths);
        Assert.DoesNotContain(read.Signals, signal => signal.Contains("ZEBRA", StringComparison.OrdinalIgnoreCase) || signal.Contains("Frete", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(@"corrigir o erro em C:\Users\pessoa\app\segredo.cs")]
    [InlineData("corrigir o erro em /etc/passwd")]
    [InlineData("corrigir o erro em ../fora/arquivo.cs")]
    public void Caminho_absoluto_ou_fora_do_projeto_e_descartado_e_nao_volta_na_resposta(string request)
    {
        var read = TaskSignalReader.Read(request);

        Assert.Empty(read.CitedPaths);
        Assert.NotEmpty(read.IgnoredPaths);
        var brief = TaskBriefComposer.Compose(request, new TaskBriefSources([], [], [], []));
        Assert.Contains(brief.Limitations, item => item.Contains("ignorado", StringComparison.Ordinal));
        Assert.DoesNotContain("passwd", string.Join("\n", brief.Signals.Concat(brief.Limitations)));
        Assert.DoesNotContain("segredo.cs", string.Join("\n", brief.Signals.Concat(brief.Limitations)));
    }

    // ---------- a tabela do plano ----------

    private static TaskBrief Plain(string request, params TaskBriefEvidence[] evidence) =>
        TaskBriefComposer.Compose(request, new TaskBriefSources([], evidence, [], []));

    [Fact]
    public void Investigacao_so_tem_contexto_e_nenhum_passo_de_verificacao()
    {
        var brief = Plain(Investigation);

        Assert.Equal(["context"], brief.Plan.Steps.Select(step => step.Id));
        Assert.Equal("investigation", brief.Context.Intent);
        var forbidden = new[] { "review", "tests", "delivery", "version_check", "architecture_assessment" };
        Assert.Empty(brief.Plan.Steps.Select(step => step.Id).Intersect(forbidden));
        Assert.Empty(brief.Plan.Required.Intersect(forbidden));
        Assert.DoesNotContain(brief.Constraints, item => item.Contains("QR-", StringComparison.Ordinal));
    }

    [Fact]
    public void Seguranca_exige_a_revisao_e_diz_que_a_varredura_e_da_pessoa()
    {
        var brief = Plain(Security);

        Assert.Equal(TaskRisks.High, brief.Risk);
        Assert.Contains("review", brief.Plan.Required);
        Assert.Contains(brief.Plan.Steps, step => step.Id == "review" && step.Why.Contains("QR-SEC", StringComparison.Ordinal));
        Assert.Contains(brief.Approvals, item => item.Contains("/seguranca", StringComparison.Ordinal));
        Assert.Contains(brief.Constraints, item => item.Contains("QR-SEC-001", StringComparison.Ordinal));
        Assert.Contains("security:sql", brief.Signals);
        Assert.Contains("security:auth", brief.Signals);
    }

    [Fact]
    public void Correcao_pequena_fica_no_plano_minimo()
    {
        var brief = Plain(Bug);

        Assert.Equal(["context", "tests", "review", "delivery", "knowledge"], StepIds(brief));
        Assert.Equal(["review"], brief.Plan.Required);
        Assert.DoesNotContain("impact", brief.Plan.Steps.Select(step => step.Id));
        Assert.Equal(TaskRisks.Low, brief.Risk);
    }

    [Fact]
    public void Manifesto_no_caminho_acrescenta_a_conferencia_de_versao_como_obrigatoria()
    {
        var brief = Plain("atualizar a versão do pacote no package.json");

        Assert.Contains("version_check", brief.Plan.Required);
        Assert.Contains(brief.Constraints, item => item.Contains("QR-CMP-001", StringComparison.Ordinal));
    }

    [Fact]
    public void Mais_de_um_modulo_pede_impacto_antes_e_avaliacao_de_arquitetura_depois()
    {
        var brief = Plain(MultiModule, new TaskBriefEvidence("runtime/Mariliz.Application/Context/A.cs", 1, null),
            new TaskBriefEvidence("desktop/ui/src/B.tsx", 4, "Busca"), new TaskBriefEvidence("runtime/Mariliz.Infrastructure/C.cs", 9, null));

        Assert.Contains("scope:multi_module", brief.Signals);
        Assert.Contains("touches:runtime/Mariliz.Application", brief.Signals);
        Assert.Contains("touches:desktop", brief.Signals);
        Assert.Contains("impact", brief.Plan.Required);
        Assert.Contains("architecture_assessment", brief.Plan.Steps.Select(step => step.Id));
        var impact = brief.Plan.Steps.Single(step => step.Id == "impact");
        Assert.Equal(("spock_impact", TaskBriefWhen.BeforeEdit), (impact.Tool, impact.When));
    }

    [Fact]
    public void O_passo_do_impacto_recomenda_depth_e_testes_e_leva_o_alvo_so_quando_o_brief_o_sabe()
    {
        var withTarget = Plain(MultiModule, new TaskBriefEvidence("runtime/Mariliz.Application/Context/A.cs", 1, null),
            new TaskBriefEvidence("desktop/ui/src/B.tsx", 4, "Busca"), new TaskBriefEvidence("runtime/Mariliz.Infrastructure/C.cs", 9, null));
        var noTarget = Plain("alterar o endpoint publico de pedidos e o contrato da API");

        var known = withTarget.Plan.Steps.Single(step => step.Id == "impact");
        Assert.Equal("runtime/Mariliz.Application", known.Args!["target"]);
        Assert.Equal(("2", "tests"), (known.Args["depth"], known.Args["include"]));
        Assert.Contains("pontos cegos", known.Why);
        var open = noTarget.Plan.Steps.Single(step => step.Id == "impact");
        Assert.False(open.Args!.ContainsKey("target"));
        Assert.Equal(("2", "tests"), (open.Args["depth"], open.Args["include"]));
    }

    [Fact]
    public void Contrato_publico_pede_impacto_obrigatorio_e_entrega_conferida()
    {
        var brief = Plain("alterar o endpoint publico de pedidos e o contrato da API");

        Assert.Contains("impact", brief.Plan.Required);
        Assert.Contains(brief.Plan.Steps, step => step.Id == "delivery" && step.Why.Contains("Contrato público", StringComparison.Ordinal));
    }

    [Fact]
    public void Refatoracao_consulta_o_padrao_e_avalia_a_arquitetura()
    {
        var brief = Plain(Refactor);

        Assert.Contains("architecture_reference", StepIds(brief));
        Assert.Contains("architecture_assessment", StepIds(brief));
        Assert.Contains("review", brief.Plan.Required);
    }

    [Fact]
    public void Os_planos_dos_seis_pedidos_do_R4_sao_diferentes_entre_si()
    {
        var multi = new[]
        {
            new TaskBriefEvidence("runtime/Mariliz.Application/A.cs", 1, null), new TaskBriefEvidence("desktop/ui/B.tsx", 1, null)
        };
        var plans = new[] { Plain(Bug), Plain(Security), Plain(Feature), Plain(MultiModule, multi), Plain(Refactor), Plain(Investigation) }
            .Select(brief => string.Join(",", brief.Plan.Steps.Select(step => $"{step.Id}{(brief.Plan.Required.Contains(step.Id) ? "!" : "")}"))).ToList();

        Assert.Equal(plans.Count, plans.Distinct().Count());
    }

    // ---------- pelo spock_boot ----------

    [Fact]
    public void Os_seis_pedidos_do_R4_devolvem_brief_com_planos_diferentes_e_a_tela_segue_como_alternativa()
    {
        Authorize();
        var single = Hit("runtime/Mariliz.Application/Context/Busca.cs", "class Busca {}\n", 3, "Busca");
        var second = Hit("desktop/ui/src/Tela.tsx", "export const Tela = 1;\n", 5);
        var before = _project.Fingerprint();
        var dataBefore = DataFiles();

        // O índice devolve um trecho só, exceto no pedido que mexe em contexto, busca e interface: os módulos tocados vêm das evidências.
        var results = new[] { Bug, Security, Feature, MultiModule, Refactor, Investigation }.Select(request =>
        {
            _search = request == MultiModule ? new Search(single, second) : new Search(single);
            return (request, result: Call(request));
        }).ToList();

        Assert.All(results, item =>
        {
            Assert.False(item.result["isError"]!.GetValue<bool>(), item.request);
            Assert.True(Valid(item.result), item.request + item.result["structuredContent"]);
            var brief = Brief(item.result);
            Assert.NotNull(brief);
            Assert.Equal(("agent.task_brief", "prepared"), (brief["capability"]!.GetValue<string>(), brief["outcome"]!.GetValue<string>()));
            Assert.Contains("## Brief da tarefa", Text(item.result));
            Assert.DoesNotContain(item.request, brief.ToJsonString());
        });
        var kinds = results.Select(item => Brief(item.result)!["kind"]!.GetValue<string>()).ToArray();
        Assert.Equal(["bugfix", "security", "feature", "feature", "refactor", "investigation"], kinds);
        var plans = results.Select(item => string.Join(",", StepIds(Brief(item.result)!))).ToList();
        Assert.Equal(plans.Count, plans.Distinct().Count());

        var investigation = Brief(results[5].result)!;
        Assert.Equal(["context"], StepIds(investigation));
        Assert.Contains("review", Strings(Brief(results[1].result)!["plan"]!["required"]));
        Assert.Contains("impact", Strings(Brief(results[3].result)!["plan"]!["required"]));
        Assert.Contains(Brief(results[3].result)!["context"]!["evidence"]!.AsArray(), item => item!["path"]!.GetValue<string>() == "desktop/ui/src/Tela.tsx");

        // O encaminhamento à tela continua à mão, como alternativa, e nada foi gravado fora dos registros do Boot.
        var bug = results[0].result;
        Assert.Contains("Alternativa: aprovação na tela", Text(bug));
        Assert.Equal("/pedido", bug["structuredContent"]!["boot"]!["result"]!["route"]!.GetValue<string>());
        Assert.Equal(before, _project.Fingerprint());
        Assert.All(DataFiles().Except(dataBefore), path => Assert.Contains("/boots/", path));
    }

    [Fact]
    public void Sem_modelo_e_sem_indice_o_brief_ainda_sai_com_as_limitacoes_dizendo_o_que_falta()
    {
        Authorize();
        _search = null;

        var result = Call(Bug);

        var brief = Brief(result)!;
        Assert.Equal("bugfix", brief["kind"]!.GetValue<string>());
        var limitations = Strings(brief["limitations"]);
        Assert.Contains(limitations, item => item.StartsWith("[CONTEXT_UNAVAILABLE]", StringComparison.Ordinal));
        Assert.Contains(limitations, item => item.Contains("sem modelo", StringComparison.Ordinal));
        Assert.NotEqual("used", result["structuredContent"]!["boot"]!["intent"]!["modelStage"]!.GetValue<string>());
        Assert.Empty(brief["context"]!["evidence"]!.AsArray());
    }

    [Fact]
    public void Indice_nao_montado_vira_limitacao_com_codigo()
    {
        Authorize();
        _search = new Search { Indexed = false };

        var limitations = Strings(Brief(Call(Bug))!["limitations"]);

        Assert.Contains(limitations, item => item.StartsWith("[INDEX_NOT_BUILT]", StringComparison.Ordinal));
    }

    [Fact]
    public void Indice_sem_resposta_do_runtime_vira_limitacao_com_o_codigo_do_motor()
    {
        Authorize();
        _search = new Search { Failure = EngineErrors.AiRuntimeUnavailable("fora do ar") };

        var result = Call(Feature);

        Assert.False(result["isError"]!.GetValue<bool>());
        var limitations = Strings(Brief(result)!["limitations"]);
        Assert.Contains(limitations, item => item.StartsWith("[AI_RUNTIME_UNAVAILABLE]", StringComparison.Ordinal));
        Assert.DoesNotContain(limitations, item => item.Contains("fora do ar", StringComparison.Ordinal));
    }

    // R7: o tempo que o cliente HTTP do runtime estoura chegava como OperationCanceledException e derrubava a chamada inteira.
    [Fact]
    public void Timeout_do_indice_que_nao_e_do_cliente_vira_limitacao_e_o_brief_sai()
    {
        Authorize();
        _search = new Search { Failure = new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 10 seconds elapsing.") };

        var result = Call(Bug);

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Contains(Strings(Brief(result)!["limitations"]), item => item.StartsWith("[CONTEXT_TIMEOUT]", StringComparison.Ordinal));
    }

    [Fact]
    public void Indice_lento_estoura_o_orcamento_e_o_boot_nao_espera()
    {
        Authorize();
        _search = new Search { Hang = true };
        _budget = TimeSpan.FromMilliseconds(150);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var result = Call(Bug);

        watch.Stop();
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"o brief esperou {watch.Elapsed.TotalSeconds:F1}s pelo índice");
        Assert.Contains(Strings(Brief(result)!["limitations"]), item => item.StartsWith("[CONTEXT_TIMEOUT]", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Quais tecnologias o projeto usa?")]
    [InlineData("Configurar meu ambiente de engenharia")]
    [InlineData("Provisionar a infraestrutura na nuvem")]
    public void Pedido_sem_verbo_de_trabalho_segue_como_antes_sem_brief(string request)
    {
        Authorize();
        _search = new Search();

        var result = Call(request);

        Assert.Null(Brief(result));
        Assert.DoesNotContain("## Brief da tarefa", Text(result));
        Assert.True(Valid(result));
    }

    [Fact]
    public void Escolha_direta_por_capabilityId_e_a_ferramenta_sem_o_leitor_nao_ganham_brief()
    {
        Authorize();
        _search = new Search();
        var direct = McpWire.Exchange(Server(), McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = BootTool.Name, ["arguments"] = new JsonObject { ["request"] = Bug, ["capabilityId"] = "engineering.request" } }))[^1]["result"]!.AsObject();

        Assert.Null(Brief(direct));
        Assert.Null(Brief(Call(Bug, withBrief: false)));
        Assert.True(Valid(Call(Bug, withBrief: false)));
    }

    [Fact]
    public void O_brief_nao_deixa_texto_do_pedido_nem_caminho_absoluto_na_auditoria_nem_nas_fichas_gravadas()
    {
        Authorize();
        _search = new Search();
        const string marker = "ZEBRA-AZUL-DO-PEDIDO";
        var secret = "ghp_" + new string('a', 36);

        var result = Call($"corrigir o bug {marker} do login em C:\\Users\\pessoa\\app\\login.cs e em src/Login.cs\n{secret}");

        var brief = Brief(result)!;
        Assert.DoesNotContain(marker, brief.ToJsonString());
        Assert.DoesNotContain(secret, result.ToJsonString());
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains(marker, StringComparison.Ordinal) || entry.Detail.Contains(secret, StringComparison.Ordinal));
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains(_project.Root, StringComparison.OrdinalIgnoreCase) || entry.Detail.Contains("pessoa", StringComparison.Ordinal));
        var entryWithBrief = Assert.Single(_audit.ReadAll(), record => record.Action == AuditActions.IdeBoot);
        Assert.Equal(("agent.task_brief", "bugfix"), (entryWithBrief.Detail["brief"]!["capability"]!.GetValue<string>(), entryWithBrief.Detail["brief"]!["kind"]!.GetValue<string>()));
        foreach (var file in Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories))
        {
            var content = File.ReadAllText(file);
            Assert.DoesNotContain(secret, content);
            Assert.DoesNotContain("agent.task_brief", content);
            // O registro de projetos autorizados guarda a raiz por desenho (comportamento anterior); o que o brief toca são as fichas do Boot.
            if (file.Contains("boots", StringComparison.OrdinalIgnoreCase))
                Assert.DoesNotContain(_project.Root.Replace("\\", "\\\\"), content, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void Brief_so_cita_arquivo_que_existe_e_usa_o_primeiro_como_foco()
    {
        Authorize();
        _search = new Search();
        _project.Write("src/Pedidos/Frete.cs", "class Frete {}\n");

        var brief = Brief(Call("corrigir o cálculo em src/Pedidos/Frete.cs e em src/Nao/Existe.cs"))!;

        Assert.Equal("src/Pedidos/Frete.cs", brief["context"]!["focus"]!.GetValue<string>());
        Assert.Contains(Strings(brief["signals"]), signal => signal == "touches:src/Pedidos");
        Assert.Contains(Strings(brief["limitations"]), item => item.Contains("1 caminho(s) citado(s)", StringComparison.Ordinal));
        var context = brief["plan"]!["steps"]!.AsArray().Single(step => step!["id"]!.GetValue<string>() == "context")!;
        Assert.Equal("src/Pedidos/Frete.cs", context["args"]!["focus"]!.GetValue<string>());
    }

    // INT-13: o lembrete de propor conhecimento vem do tipo da tarefa e da fila que existe de verdade, nunca é obrigatório e nunca decide por quem aprova.
    private static TaskBriefStep KnowledgeStep(TaskBrief brief) => Assert.Single(brief.Plan.Steps, step => step.Id == "knowledge");

    [Fact]
    public void Correcao_e_mudanca_lembram_de_propor_conhecimento_sem_tornar_o_passo_obrigatorio()
    {
        foreach (var request in new[] { Bug, Security, Feature, Refactor })
        {
            var brief = Plain(request);
            var step = KnowledgeStep(brief);
            Assert.Equal(KnowledgeProposeTool.Name, step.Tool);
            Assert.Equal(TaskBriefWhen.BeforeDone, step.When);
            Assert.Contains("knowledge", brief.Plan.Optional);
            Assert.DoesNotContain("knowledge", brief.Plan.Required);
            Assert.Contains("a pessoa aprova ou recusa", step.Why, StringComparison.Ordinal);
        }

        Assert.Contains("causa raiz", KnowledgeStep(Plain(Bug)).Why, StringComparison.Ordinal);
        Assert.Contains("causa raiz", KnowledgeStep(Plain(Security)).Why, StringComparison.Ordinal);
        Assert.Contains("decisão", KnowledgeStep(Plain(Feature)).Why, StringComparison.Ordinal);
        Assert.DoesNotContain("knowledge", StepIds(Plain(Investigation)));
    }

    [Fact]
    public void O_lembrete_diz_a_fila_real_e_com_a_fila_cheia_manda_avisar_a_pessoa_em_vez_de_insistir()
    {
        TaskBrief WithQueue(int? waiting) => TaskBriefComposer.Compose(Bug, new TaskBriefSources([], [], [], [], waiting));

        Assert.DoesNotContain("Já esperam", KnowledgeStep(WithQueue(null)).Why, StringComparison.Ordinal);
        Assert.Contains("Já esperam a pessoa 3 de 20", KnowledgeStep(WithQueue(3)).Why, StringComparison.Ordinal);
        var full = KnowledgeStep(WithQueue(KnowledgeProposeTool.MaxPendingFromIde)).Why;
        Assert.Contains("cheia", full, StringComparison.Ordinal);
        Assert.DoesNotContain("proponha-a", full, StringComparison.Ordinal);
        Assert.Contains("diga isso na resposta final", full, StringComparison.Ordinal);
    }

    [Fact]
    public async Task O_leitor_conta_so_os_candidatos_dos_agentes_que_esperam_a_pessoa()
    {
        var workspace = Workspace();
        var projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var store = new FileKnowledgeStore(_project.DataDir);
        KnowledgeEntry Entry(string id, string source, string state) => new(id, projectId, KnowledgeKinds.KnownProblem, "Titulo", "Texto", state, ContextClassifications.Inferred,
            [], null, null, [], new KnowledgeOrigin(source, null, "claude-code"), Now, Now, null, null, false);
        for (var i = 0; i < KnowledgeProposeTool.MaxPendingFromIde; i++) store.Save(Entry($"kn-{i:x12}", KnowledgeProposeTool.IdeSource, KnowledgeStates.Candidate));
        store.Save(Entry("kn-aaaaaaaaaaaa", KnowledgeRegistryService.PersonSource, KnowledgeStates.Candidate));
        store.Save(Entry("kn-bbbbbbbbbbbb", KnowledgeProposeTool.IdeSource, KnowledgeStates.Valid));
        var files = new TestFilesFactory();
        var reader = new TaskBriefReader(null, new FileTechnologyProfileStore(_project.DataDir), new HarnessStatusService(workspace, files, _clock), _budget, store);

        var brief = await reader.ComposeAsync(workspace, projectId, Bug, CancellationToken.None);

        Assert.Contains("cheia", KnowledgeStep(brief).Why, StringComparison.Ordinal);
        var withoutStore = await new TaskBriefReader(null, null, null).ComposeAsync(workspace, projectId, Bug, CancellationToken.None);
        Assert.DoesNotContain("cheia", KnowledgeStep(withoutStore).Why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_decisao_de_design_system_do_projeto_chega_ao_agente_nas_restricoes_do_brief()
    {
        var workspace = Workspace();
        var projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var reader = new TaskBriefReader(null, null, null);

        var without = await reader.ComposeAsync(workspace, projectId, Feature, CancellationToken.None);
        Assert.DoesNotContain(without.Constraints, line => line.StartsWith("Interface:", StringComparison.Ordinal));

        _project.Write(".spock/arquitetura/interface.json",
            """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão da organização.", "requirements": ["NFR-02"]}, "accessibilityRequired": true}""");
        var kit = await reader.ComposeAsync(workspace, projectId, Feature, CancellationToken.None);
        Assert.Contains(kit.Constraints, line => line.StartsWith("Interface: a decisão do projeto é o @mariliz/ui-kit", StringComparison.Ordinal) && line.Contains("FormProvider", StringComparison.Ordinal));
        Assert.Contains(kit.Constraints, line => line.Contains("teste de acessibilidade", StringComparison.Ordinal) && line.Contains("QR-UI-001 a QR-UI-004", StringComparison.Ordinal));

        _project.Write(".spock/arquitetura/interface.json", """{"designSystem": {"choice": "other", "identity": "Guia de marca do cliente", "reason": "x"}}""");
        var other = await reader.ComposeAsync(workspace, projectId, Feature, CancellationToken.None);
        Assert.Contains(other.Constraints, line => line.Contains("outra identidade (Guia de marca do cliente)", StringComparison.Ordinal));
        Assert.DoesNotContain(other.Constraints, line => line.Contains("Provider", StringComparison.Ordinal));
    }

    [Fact]
    public async Task O_formato_da_interface_chega_ao_agente_so_nos_pedidos_de_interface_com_o_padrao_do_recurso_citado()
    {
        var workspace = Workspace();
        var projectId = workspace.Authorize(_project.Root).Project!.ProjectId;
        var reader = new TaskBriefReader(null, null, null, files: new TestFilesFactory());
        var resources = new[]
        {
            new Design.ResourceSignal("Clientes", Create: true, Update: true, Delete: true, Fields: 10, Filters: 2, Paginated: true),
            new Design.ResourceSignal("Produtos", Create: true, Update: true, Delete: true, Fields: 3, Filters: 1, Paginated: true)
        };
        var layout = Design.InterfaceLayoutAnalyzer.Analyze(new Design.InterfaceSignals(resources, [], 1, true, false, false, true, true, false, 6));
        _project.Write(".spock/arquitetura/interface.json",
            "{\"designSystem\": {\"choice\": \"kit\", \"package\": \"@mariliz/ui-kit\", \"reason\": \"Padrão.\", \"requirements\": []}, \"layout\": " + layout.ToJson().ToJsonString() + "}");

        var screen = await reader.ComposeAsync(workspace, projectId, "criar a tela de cadastro de clientes com o formulário", CancellationToken.None);
        var backend = await reader.ComposeAsync(workspace, projectId, "corrigir o cálculo do imposto na API", CancellationToken.None);

        Assert.Contains(screen.Constraints, line => line.StartsWith("Formato da interface (", StringComparison.Ordinal));
        Assert.Contains(screen.Constraints, line => line.StartsWith("Tela do pedido: Clientes", StringComparison.Ordinal) && line.Contains("criar em página", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(backend.Constraints, line => line.StartsWith("Formato da interface (", StringComparison.Ordinal));
        var withoutFactory = await new TaskBriefReader(null, null, null).ComposeAsync(workspace, projectId, "criar a tela de cadastro de clientes", CancellationToken.None);
        Assert.DoesNotContain(withoutFactory.Constraints, line => line.StartsWith("Formato da interface (", StringComparison.Ordinal));
    }

    private sealed class Search(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;
        public Exception? Failure { get; init; }
        public bool Hang { get; init; }

        public async Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            if (Hang) await Task.Delay(Timeout.Infinite, ct);
            if (Failure is not null) throw Failure;
            return new JsonObject
            {
                ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
            };
        }
    }
}
