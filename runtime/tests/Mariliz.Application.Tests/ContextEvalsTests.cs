using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// C4: os Evals EV-CTX-001 (bloco íntegro), 002 (MCP do projeto certo), 003 (hooks dentro do orçamento) e SEC (sem credencial), rodados
// sobre um projeto que o Harness completo preparou para as três IDEs, com o motor de contexto de verdade.
public sealed class ContextEvalsTests : IDisposable
{
    private const string Secret = "ghp_1234567890abcdefghijklmnopqrstuvwxyz12";
    private static readonly string[] AllIdes = ["claude-code", "codex", "cursor"];

    private readonly TempProject _project = TempProject.Dotnet();

    public void Dispose() => _project.Dispose();

    private static Task<ProcessResult?> WithLauncher(ProcessSpec spec, CancellationToken ct) =>
        Task.FromResult<ProcessResult?>(spec.Executable == "spock" ? new ProcessResult(0, "0.1.0\n", "", false, false) : null);

    // O comando spock presente nesta "máquina": sem ele o Harness não grava o MCP, e o Eval não teria o que conferir.
    private async Task<Journey> PreparedAsync(Func<IContextProbe, IContextProbe>? context = null, string[]? environments = null)
    {
        SpecificationFixture.Install(_project);
        var journey = new Journey(_project, WithLauncher, context: context);
        var plan = await journey.Service.PlanAsync(journey.ProjectId, new PlanOptions(null, AiEnvironments: environments ?? AllIdes), CancellationToken.None);
        var applied = await journey.ApplyAsync(plan);
        Assert.Equal("completed", applied["outcome"]!.GetValue<string>());
        return journey;
    }

    private static JsonNode Eval(JsonObject result, string id) =>
        result["validation"]!["results"]!.AsArray().First(r => r!["id"]!.GetValue<string>() == id)!;

    private static string Status(JsonObject result, string id) => Eval(result, id)["status"]!.GetValue<string>();

    private static List<string> Evidence(JsonObject result, string id) =>
        [.. Eval(result, id)["evidence"]!.AsArray().Select(item => item!.GetValue<string>())];

    private static List<string> Limitations(JsonObject result, string id) =>
        [.. Eval(result, id)["limitations"]!.AsArray().Select(item => item!.GetValue<string>())];

    private static string[] ContextEvals => ["EV-CTX-001", "EV-CTX-002", "EV-CTX-003", "EV-CTX-SEC"];

    // --- projeto preparado pelo Harness completo ----------------------------------------------------------------------

    [Fact]
    public async Task Projeto_preparado_pelo_Harness_completo_passa_nos_quatro_evals_de_contexto()
    {
        var journey = await PreparedAsync(real => real);

        var result = await journey.ValidateAsync();

        foreach (var id in ContextEvals) Assert.True(Status(result, id) == "passed", $"{id}: {Eval(result, id)}");
        Assert.True(Eval(result, "EV-CTX-001")["required"]!.GetValue<bool>());
        Assert.True(Eval(result, "EV-CTX-002")["required"]!.GetValue<bool>());
        Assert.False(Eval(result, "EV-CTX-003")["required"]!.GetValue<bool>());
        Assert.True(Eval(result, "EV-CTX-SEC")["required"]!.GetValue<bool>());

        var blocks = Evidence(result, "EV-CTX-001");
        Assert.Equal(3, blocks.Count);
        Assert.Contains(blocks, line => line.StartsWith("CLAUDE.md (spock.bootstrap)", StringComparison.Ordinal));
        Assert.Contains(blocks, line => line.StartsWith("AGENTS.md (spock.bootstrap)", StringComparison.Ordinal));
        Assert.Contains(blocks, line => line.StartsWith(".cursor/rules/spock.mdc", StringComparison.Ordinal));

        var mcp = Evidence(result, "EV-CTX-002");
        Assert.Contains(mcp, line => line.StartsWith(".mcp.json", StringComparison.Ordinal));
        Assert.Contains(mcp, line => line.StartsWith(".cursor/mcp.json", StringComparison.Ordinal));
        Assert.Contains(mcp, line => line.StartsWith(".codex/config.toml", StringComparison.Ordinal));
        Assert.Contains(mcp, line => line.StartsWith($"Bootstrap composto em processo: projeto {journey.ProjectId}, versão ctx-", StringComparison.Ordinal));

        var hooks = Evidence(result, "EV-CTX-003");
        Assert.Contains(hooks, line => line.StartsWith("Resumo da sessão: ", StringComparison.Ordinal) && line.EndsWith("de 1500 tokens", StringComparison.Ordinal));
        Assert.Contains(hooks, line => line.EndsWith("de 300 tokens", StringComparison.Ordinal));
        Assert.Equal("passed", result["validation"]!["outcome"]!.GetValue<string>());
    }

    [Fact]
    public async Task Sem_o_motor_de_contexto_o_001_e_o_SEC_conferem_os_arquivos_e_o_003_nao_roda()
    {
        var journey = await PreparedAsync();

        var result = await journey.ValidateAsync();

        Assert.Equal("passed", Status(result, "EV-CTX-001"));
        Assert.Equal("passed", Status(result, "EV-CTX-002"));
        Assert.Contains(Limitations(result, "EV-CTX-002"), line => line.Contains("motor de contexto", StringComparison.Ordinal));
        Assert.Equal("passed", Status(result, "EV-CTX-SEC"));
        Assert.Contains(Limitations(result, "EV-CTX-SEC"), line => line.Contains("resumos dos hooks não foram varridos", StringComparison.Ordinal));
        Assert.Equal("not_run", Status(result, "EV-CTX-003"));
        // O 003 é opcional: não rebaixa o resultado de quem não tem o motor de contexto na montagem.
        Assert.Equal("passed", result["validation"]!["outcome"]!.GetValue<string>());
    }

    [Fact]
    public async Task Projeto_so_com_Claude_Code_sem_o_comando_spock_tem_so_o_bloco_e_passa_sem_servidor_MCP()
    {
        SpecificationFixture.Install(_project);
        var journey = new Journey(_project, (spec, _) => Task.FromResult<ProcessResult?>(spec.Executable == "spock" ? new ProcessResult(-1, "", "", false, true) : null),
            context: real => real);
        var plan = await journey.PlanAsync();
        await journey.ApplyAsync(plan);

        var result = await journey.ValidateAsync();

        Assert.Equal("passed", Status(result, "EV-CTX-001"));
        Assert.Single(Evidence(result, "EV-CTX-001"));
        Assert.Equal("passed", Status(result, "EV-CTX-002"));
        Assert.Contains("Nenhum servidor MCP de IDE gerenciado", Evidence(result, "EV-CTX-002"));
        Assert.Contains(Limitations(result, "EV-CTX-002"), line => line.Contains("tela Agentes", StringComparison.Ordinal));
    }

    // --- EV-CTX-001 ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Bloco_editado_a_mao_delimitador_quebrado_e_regra_apagada_reprovam_o_001()
    {
        var journey = await PreparedAsync(real => real);
        _project.Write("CLAUDE.md", _project.Read("CLAUDE.md")!.Replace("O Spock só lê.", "O Spock lê e escreve."));
        _project.Write("AGENTS.md", _project.Read("AGENTS.md")!.Replace("<!-- spock:end spock.bootstrap -->", ""));
        File.Delete(Path.Combine(_project.Root, ".cursor", "rules", "spock.mdc"));

        var result = await journey.ValidateAsync();

        Assert.Equal("failed", Status(result, "EV-CTX-001"));
        var evidence = Evidence(result, "EV-CTX-001");
        Assert.Contains("CLAUDE.md (spock.bootstrap): o bloco foi editado à mão: difere do hash registrado no lock.", evidence);
        Assert.Contains("AGENTS.md (spock.bootstrap): os delimitadores do bloco estão incompletos, repetidos ou fora de ordem.", evidence);
        Assert.Contains(".cursor/rules/spock.mdc: o arquivo não existe.", evidence);
        Assert.Equal("failed", result["validation"]!["outcome"]!.GetValue<string>());
    }

    [Fact]
    public async Task Bloco_apagado_do_arquivo_reprova_o_001_e_o_resto_do_arquivo_nao_conta()
    {
        var journey = await PreparedAsync(real => real, ["claude-code"]);
        _project.Write("CLAUDE.md", "# Regras da equipe\n\nNada de push direto na main.\n");

        var result = await journey.ValidateAsync();

        Assert.Equal("failed", Status(result, "EV-CTX-001"));
        Assert.Equal(["CLAUDE.md (spock.bootstrap): o bloco do Spock sumiu."], Evidence(result, "EV-CTX-001"));
    }

    [Fact]
    public async Task Cabecalho_do_bloco_que_nao_bate_com_o_conteudo_reprova_o_001()
    {
        var journey = await PreparedAsync(real => real, ["claude-code"]);
        var text = _project.Read("CLAUDE.md")!;
        var begin = text.Split('\n').First(line => line.StartsWith("<!-- spock:begin spock.bootstrap", StringComparison.Ordinal));
        _project.Write("CLAUDE.md", text.Replace(begin, "<!-- spock:begin spock.bootstrap sha256=0000000000000000 -->"));

        var result = await journey.ValidateAsync();

        Assert.Equal("failed", Status(result, "EV-CTX-001"));
        Assert.Equal(["CLAUDE.md (spock.bootstrap): o cabeçalho do bloco não bate com o conteúdo."], Evidence(result, "EV-CTX-001"));
    }

    // --- EV-CTX-002 ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Configuracao_MCP_que_aponta_para_outra_pasta_ou_outro_comando_reprova_o_002()
    {
        var journey = await PreparedAsync(real => real);
        var other = Path.Combine(Path.GetTempPath(), "outro-projeto");
        _project.Write(".mcp.json", ManagedRegion.Upsert(ManagedRegion.JsonKey, "mcpServers.spock", _project.Read(".mcp.json")!,
            """{"type":"stdio","command":"spock","args":["mcp","--project-dir","../outro-projeto"]}"""));
        _project.Write(".cursor/mcp.json", ManagedRegion.Upsert(ManagedRegion.JsonKey, "mcpServers.spock", _project.Read(".cursor/mcp.json")!,
            $$"""{"type":"stdio","command":"spock","args":["mcp","--project-dir",{{JsonValue.Create(other)!.ToJsonString()}}]}"""));
        _project.Write(".codex/config.toml", ManagedRegion.Upsert(ManagedRegion.TomlTable, "mcp_servers.spock", _project.Read(".codex/config.toml")!,
            "[mcp_servers.spock]\ncommand = \"outro\"\nargs = [\"mcp\", \"--project-dir\", \".\"]"));

        var result = await journey.ValidateAsync();

        Assert.Equal("failed", Status(result, "EV-CTX-002"));
        var evidence = Evidence(result, "EV-CTX-002");
        Assert.Contains(".mcp.json (mcpServers.spock): --project-dir aponta para ../outro-projeto, e não para a pasta deste projeto.", evidence);
        Assert.Contains(evidence, line => line.StartsWith(".cursor/mcp.json (mcpServers.spock): --project-dir aponta para ", StringComparison.Ordinal));
        Assert.Contains(".codex/config.toml (mcp_servers.spock): o comando do servidor não é spock.", evidence);
        Assert.Equal("failed", result["validation"]!["outcome"]!.GetValue<string>());
    }

    [Fact]
    public async Task Caminho_absoluto_da_propria_pasta_e_servidor_sem_project_dir_sao_tratados_pelo_que_valem()
    {
        var journey = await PreparedAsync(real => real, ["claude-code"]);
        var own = JsonValue.Create(_project.Root)!.ToJsonString();
        _project.Write(".mcp.json", ManagedRegion.Upsert(ManagedRegion.JsonKey, "mcpServers.spock", _project.Read(".mcp.json")!,
            $$"""{"type":"stdio","command":"spock","args":["mcp","--project-dir",{{own}}]}"""));

        var absolute = await journey.ValidateAsync();

        Assert.Equal("passed", Status(absolute, "EV-CTX-002"));

        _project.Write(".mcp.json", ManagedRegion.Upsert(ManagedRegion.JsonKey, "mcpServers.spock", _project.Read(".mcp.json")!,
            """{"type":"stdio","command":"spock","args":["mcp"]}"""));

        var without = await journey.ValidateAsync();

        Assert.Equal("failed", Status(without, "EV-CTX-002"));
        Assert.Contains(".mcp.json (mcpServers.spock): faltou --project-dir: o servidor não sabe de qual projeto falar.", Evidence(without, "EV-CTX-002"));
    }

    [Fact]
    public async Task Bootstrap_que_devolve_o_projeto_ou_a_pasta_de_outro_reprova_o_002()
    {
        await PreparedAsync();

        var result = await ValidateWithAsync(real => new StubProbe(real) { Bootstrap = (id, budget) => real.Bootstrap(id, budget) with { ProjectId = "p-ffffffffffff" } });

        Assert.Equal("failed", Status(result, "EV-CTX-002"));
        Assert.Contains("o bootstrap devolve o id de outro projeto.", Evidence(result, "EV-CTX-002"));

        var other = await ValidateWithAsync(real => new StubProbe(real) { ProjectIn = _ => "p-ffffffffffff" });
        Assert.Equal("failed", Status(other, "EV-CTX-002"));
        Assert.Contains(Evidence(other, "EV-CTX-002"), line => line.StartsWith("a pasta do projeto resolve para outro projeto (p-ffffffffffff)", StringComparison.Ordinal));

        var unbound = await ValidateWithAsync(real => new StubProbe(real) { ProjectIn = _ => null });
        Assert.Contains(Evidence(unbound, "EV-CTX-002"), line => line.Contains("PROJECT_NOT_BOUND", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Versao_de_contexto_que_muda_sem_nada_ter_mudado_reprova_o_002()
    {
        var calls = 0;
        await PreparedAsync();

        var result = await ValidateWithAsync(real => new StubProbe(real)
        {
            Bootstrap = (id, budget) => real.Bootstrap(id, budget) with { ContextVersion = $"ctx-{Interlocked.Increment(ref calls)}" }
        });

        Assert.Equal("failed", Status(result, "EV-CTX-002"));
        Assert.Contains("a versão do contexto muda entre duas leituras seguidas sem nada ter mudado.", Evidence(result, "EV-CTX-002"));
    }

    // Os cenários do mesmo teste reaproveitam o projeto já preparado, só trocando o motor de contexto.
    private async Task<JsonObject> ValidateWithAsync(Func<IContextProbe, IContextProbe> context)
    {
        var journey = new Journey(_project, WithLauncher, context: context);
        // O Journey novo autoriza a mesma pasta e acha o mesmo projeto: o lock e os arquivos já estão no disco.
        return await journey.ValidateAsync();
    }

    // --- EV-CTX-003 ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Resumo_da_sessao_acima_do_orcamento_reprova_o_003_sem_rebaixar_para_falha()
    {
        await PreparedAsync();

        var result = await ValidateWithAsync(real => new StubProbe(real)
        {
            CountTokens = text => text.StartsWith("# Contexto do projeto", StringComparison.Ordinal) ? 1501 : real.CountTokens(text)
        });

        Assert.Equal("failed", Status(result, "EV-CTX-003"));
        Assert.Equal(["o resumo da sessão tem 1501 tokens, acima do orçamento de 1500."], Evidence(result, "EV-CTX-003"));
        // O 003 é opcional: reprova, mas só limita o resultado.
        Assert.Equal("passed_with_limitations", result["validation"]!["outcome"]!.GetValue<string>());
    }

    [Fact]
    public async Task Aviso_do_prompt_acima_do_teto_reprova_o_003()
    {
        await PreparedAsync();

        var result = await ValidateWithAsync(real => new StubProbe(real)
        {
            CountTokens = text => text.StartsWith("Spock:", StringComparison.Ordinal) ? 301 : real.CountTokens(text)
        });

        Assert.Equal("failed", Status(result, "EV-CTX-003"));
        Assert.Equal(["o aviso do prompt tem 301 tokens no pior caso, acima do teto de 300."], Evidence(result, "EV-CTX-003"));
    }

    [Fact]
    public async Task Orcamento_configurado_no_hook_vale_e_um_invalido_reprova_o_003()
    {
        var journey = await PreparedAsync(real => real, ["claude-code"]);
        var settings = _project.Read(".claude/settings.json")!;
        Assert.Contains("spock context session", settings);

        _project.Write(".claude/settings.json", settings.Replace("spock context session", "spock context session --budget 400"));
        var small = await journey.ValidateAsync();

        Assert.Equal("passed", Status(small, "EV-CTX-003"));
        Assert.Contains(Evidence(small, "EV-CTX-003"), line => line.StartsWith("Resumo da sessão: ", StringComparison.Ordinal) && line.EndsWith("de 400 tokens", StringComparison.Ordinal));

        _project.Write(".claude/settings.json", settings.Replace("spock context session", "spock context session --budget 50"));
        var invalid = await journey.ValidateAsync();

        Assert.Equal("failed", Status(invalid, "EV-CTX-003"));
        Assert.Contains("O orçamento do hook de sessão (50 tokens) está fora do que o motor aceita.", Eval(invalid, "EV-CTX-003")["reason"]!.GetValue<string>());
    }

    // --- EV-CTX-SEC ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Segredo_plantado_no_bloco_reprova_o_SEC_e_o_valor_nunca_aparece_no_resultado()
    {
        var journey = await PreparedAsync(real => real);
        _project.Write("CLAUDE.md", _project.Read("CLAUDE.md")!.Replace("O Spock só lê.", $"O Spock só lê. Token: {Secret}"));

        var result = await journey.ValidateAsync();

        Assert.Equal("failed", Status(result, "EV-CTX-SEC"));
        Assert.Contains(Evidence(result, "EV-CTX-SEC"), line => line.StartsWith("CLAUDE.md (spock.bootstrap):", StringComparison.Ordinal) && line.EndsWith("(github-token)", StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, result.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("failed", Status(result, "EV-CTX-001"));
    }

    [Fact]
    public async Task Segredo_na_configuracao_MCP_gerada_reprova_o_SEC()
    {
        var journey = await PreparedAsync(real => real, ["cursor"]);
        _project.Write(".cursor/mcp.json", ManagedRegion.Upsert(ManagedRegion.JsonKey, "mcpServers.spock", _project.Read(".cursor/mcp.json")!,
            $$$"""{"type":"stdio","command":"spock","args":["mcp","--project-dir","${workspaceFolder}"],"env":{"GITHUB_TOKEN":"{{{Secret}}}"}}"""));

        var result = await journey.ValidateAsync();

        Assert.Equal("failed", Status(result, "EV-CTX-SEC"));
        Assert.Contains(Evidence(result, "EV-CTX-SEC"), line => line.StartsWith(".cursor/mcp.json (mcpServers.spock):", StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, result.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Segredo_no_resumo_da_sessao_ou_no_aviso_do_prompt_reprova_o_SEC()
    {
        await PreparedAsync();

        var sessionResult = await ValidateWithAsync(real => new StubProbe(real)
        {
            Bootstrap = (id, budget) => real.Bootstrap(id, budget) is var package && budget != ContextEngine.MaxBudget
                ? package with { Text = package.Text + $"\nchave {Secret}\n" }
                : package
        });

        Assert.Equal("failed", Status(sessionResult, "EV-CTX-SEC"));
        Assert.Contains(Evidence(sessionResult, "EV-CTX-SEC"), line => line.StartsWith("resumo do hook de sessão:", StringComparison.Ordinal) && line.EndsWith("(github-token)", StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, sessionResult.ToJsonString(), StringComparison.Ordinal);

        // O aviso do prompt repete o texto das fontes velhas: um item velho com segredo chega até ele.
        var stale = new ContextItem("connections", $"Fonte com {Secret}", "jira", "link-1", ContextClassifications.Integration, null, ContextFreshness.Stale);
        var prompt = await ValidateWithAsync(real => new StubProbe(real)
        {
            Bootstrap = (id, budget) => real.Bootstrap(id, budget) is var package && budget == ContextEngine.MaxBudget
                ? package with { Items = [.. package.Items, stale] }
                : package
        });

        Assert.Equal("failed", Status(prompt, "EV-CTX-SEC"));
        Assert.Contains(Evidence(prompt, "EV-CTX-SEC"), line => line.StartsWith("aviso do hook por prompt:", StringComparison.Ordinal) && line.EndsWith("(github-token)", StringComparison.Ordinal));
        Assert.DoesNotContain(Secret, prompt.ToJsonString(), StringComparison.Ordinal);
    }

    // Um motor de contexto que a prova ajusta num ponto só; o resto vai para o de verdade.
    private sealed class StubProbe(IContextProbe inner) : IContextProbe
    {
        public Func<string, string?>? ProjectIn { get; init; }
        public Func<string, int?, ContextPackage>? Bootstrap { get; init; }
        public Func<string, int>? CountTokens { get; init; }

        string? IContextProbe.ProjectIn(string directory) => ProjectIn is null ? inner.ProjectIn(directory) : ProjectIn(directory);

        ContextPackage IContextProbe.Bootstrap(string projectId, int? budgetTokens) =>
            Bootstrap is null ? inner.Bootstrap(projectId, budgetTokens) : Bootstrap(projectId, budgetTokens);

        int IContextProbe.CountTokens(string text) => CountTokens is null ? inner.CountTokens(text) : CountTokens(text);
    }
}
