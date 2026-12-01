using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Fechamento do F3: a recusa traz um código estável, toda ferramenta deixa rastro e a anotação diz a verdade.
public sealed class McpErrorsAndAuditTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server() => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero) },
        new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root),
        audit: _audit).Tools(), _audit);

    private static JsonObject Call(McpServer server, string tool, JsonObject? arguments = null) =>
        McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();

    [Fact]
    public void Projeto_que_nao_existe_volta_com_o_codigo_no_texto_e_no_meta()
    {
        Workspace().Authorize(_project.Root);

        var result = Call(Server(), "project_briefing", new JsonObject { ["project"] = "outro-projeto" });

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.StartsWith("[PROJECT_NOT_FOUND] ", result["content"]![0]!["text"]!.GetValue<string>());
        Assert.Equal("PROJECT_NOT_FOUND", result["_meta"]![McpServer.ErrorCodeMeta]!.GetValue<string>());
        Assert.Null(result["structuredContent"]);
    }

    [Fact]
    public void Argumento_invalido_e_erro_do_motor_conservam_o_proprio_codigo()
    {
        Workspace().Authorize(_project.Root);

        var invalid = Call(Server(), "decisions", new JsonObject { ["limit"] = 999 });
        var unavailable = Call(Server(), "search_project", new JsonObject { ["query"] = "carrinho" });

        Assert.Equal("INVALID_ARGUMENT", invalid["_meta"]![McpServer.ErrorCodeMeta]!.GetValue<string>());
        // Sem índice montado, a busca recusa dizendo que não está disponível, não que o pedido está errado.
        Assert.Equal("UNAVAILABLE", unavailable["_meta"]![McpServer.ErrorCodeMeta]!.GetValue<string>());
    }

    [Fact]
    public void Resposta_que_deu_certo_nao_leva_codigo()
    {
        Workspace().Authorize(_project.Root);

        var result = Call(Server(), "list_projects");

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Null(result["_meta"]);
    }

    [Fact]
    public void list_projects_deixa_rastro_sem_o_conteudo_entregue()
    {
        Workspace().Authorize(_project.Root);

        Call(Server(), "list_projects");

        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal("ide.context_read", action);
        var json = JsonNode.Parse(detail)!;
        Assert.Equal(("list_projects", "ok", "claude-code"),
            (json["tool"]!.GetValue<string>(), json["outcome"]!.GetValue<string>(), json["client"]!.GetValue<string>()));
        Assert.DoesNotContain(_project.Root, detail);
    }

    [Fact]
    public void Chamada_recusada_tambem_deixa_rastro_com_o_codigo()
    {
        var tool = new McpTool(new McpToolInfo("t_recusa", "T", "d", new JsonObject { ["type"] = "object" }, ServerAudits: true),
            (McpCall _) => throw new McpToolException("não", McpErrorCodes.PolicyDenied));

        Call(new McpServer("1", [tool], _audit), "t_recusa");

        var json = JsonNode.Parse(Assert.Single(_audit.Entries).Detail)!;
        Assert.Equal(("refused", "POLICY_DENIED"), (json["outcome"]!.GetValue<string>(), json["errorCode"]!.GetValue<string>()));
    }

    [Fact]
    public void decisions_sem_resultado_tambem_e_registrada()
    {
        Workspace().Authorize(_project.Root);

        var result = Call(Server(), "decisions", new JsonObject { ["query"] = "nada disso" });

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Contains("decisions", Assert.Single(_audit.Entries).Detail);
    }

    [Fact]
    public void Ferramenta_que_ja_se_audita_nao_e_registrada_duas_vezes()
    {
        Workspace().Authorize(_project.Root);

        Call(Server(), "project_briefing");

        Assert.Single(_audit.Entries);
    }

    [Fact]
    public void So_a_ferramenta_que_grava_no_historico_deixa_de_ser_somente_leitura()
    {
        var tools = McpWire.Tools(new McpServer("1", [new McpTool(IacMcpTools.Validate, _ => "x"),
            new McpTool(IacMcpTools.Status, _ => "x")]));

        var validate = tools.Single(tool => tool!["name"]!.GetValue<string>() == IacMcpTools.ValidateTool)!["annotations"]!;
        var status = tools.Single(tool => tool!["name"]!.GetValue<string>() == IacMcpTools.StatusTool)!["annotations"]!;

        Assert.False(validate["readOnlyHint"]!.GetValue<bool>());
        Assert.False(validate["destructiveHint"]!.GetValue<bool>());
        Assert.True(status["readOnlyHint"]!.GetValue<bool>());
        Assert.False(IacMcpTools.Validate.ReadOnly, "A informação padrão do iac_validate já deve dizer que ele grava no histórico.");
    }

    [Fact]
    public void Catalogo_fixo_tem_nomes_unicos_e_cobre_o_que_a_tela_de_agentes_anuncia()
    {
        var names = McpCatalog.Fixed.Select(tool => tool.Name).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(new[] { "spock_context_bootstrap", "spock_boot", "iac_validate", "cloud_connections", "spock_project_scaffold_check" },
            name => Assert.Contains(name, names));
        var described = new IdeConnection("C:/spock/mariliz-runtime.exe").Describe()["tools"]!.AsArray();
        Assert.Equal(names, described.Select(tool => tool!["name"]!.GetValue<string>()));
    }
}
