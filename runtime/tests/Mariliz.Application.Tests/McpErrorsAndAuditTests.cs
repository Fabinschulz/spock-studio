using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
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

    private McpServer Server(Func<string?>? currentProject = null) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero) },
        new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root),
        audit: _audit).Tools(), _audit, currentProject);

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
        Assert.Equal("PROJECT_NOT_FOUND", result["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>());
        Assert.Null(result["structuredContent"]);
    }

    [Fact]
    public void Argumento_invalido_e_erro_do_motor_conservam_o_proprio_codigo()
    {
        Workspace().Authorize(_project.Root);

        var invalid = Call(Server(), "decisions", new JsonObject { ["limit"] = 999 });
        var unavailable = Call(Server(), "search_project", new JsonObject { ["query"] = "carrinho" });

        Assert.Equal("INVALID_ARGUMENT", invalid["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>());
        // Sem índice montado, a busca recusa dizendo que não está disponível, não que o pedido está errado.
        Assert.Equal("UNAVAILABLE", unavailable["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>());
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
    public void Chamada_recusada_por_erro_de_uso_tambem_deixa_rastro_com_o_codigo()
    {
        var tool = new McpTool(new McpToolInfo("t_recusa", "T", "d", new JsonObject { ["type"] = "object" }, ServerAudits: true),
            (McpCall _) => throw new McpToolException("não", McpErrorCodes.Unavailable));

        Call(new McpServer("1", [tool], _audit), "t_recusa");

        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal("ide.context_read", action);
        var json = JsonNode.Parse(detail)!;
        Assert.Equal(("refused", "UNAVAILABLE"), (json["outcome"]!.GetValue<string>(), json["errorCode"]!.GetValue<string>()));
    }

    // C4: a recusa do Spock é um evento só (ide.denied), para o diagnóstico da IDE não contá-la duas vezes.
    [Theory]
    [InlineData(McpErrorCodes.PolicyDenied)]
    [InlineData(McpErrorCodes.ProjectNotFound)]
    [InlineData(McpErrorCodes.ProjectAmbiguous)]
    [InlineData(McpErrorCodes.ProjectNotAuthorized)]
    public void Recusa_do_Spock_vira_ide_denied_e_nao_tambem_context_read(string code)
    {
        var tool = new McpTool(new McpToolInfo("t_recusa", "T", "d", new JsonObject { ["type"] = "object" }, ServerAudits: true),
            (McpCall call) => { call.ProjectId = "p-resolvido"; throw new McpToolException("não", code); });

        Call(new McpServer("1", [tool], _audit, () => "p-da-pasta"), "t_recusa");

        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal("ide.denied", action);
        var json = JsonNode.Parse(detail)!.AsObject();
        Assert.Equal(["code", "tool", "durationMs", "projectId", "client"], json.Select(pair => pair.Key));
        Assert.Equal((code, "t_recusa", "p-resolvido", "claude-code"),
            (json["code"]!.GetValue<string>(), json["tool"]!.GetValue<string>(), json["projectId"]!.GetValue<string>(), json["client"]!.GetValue<string>()));
    }

    [Fact]
    public void Ferramenta_que_nao_se_audita_tambem_deixa_ide_denied_quando_o_Spock_recusa()
    {
        Workspace().Authorize(_project.Root);

        Call(Server(), "project_briefing", new JsonObject { ["project"] = "projeto-secreto-do-cliente" });

        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal("ide.denied", action);
        var json = JsonNode.Parse(detail)!.AsObject();
        // Sem projeto resolvido e sem a pasta da IDE: o evento não tem projectId e não repete o que foi pedido.
        Assert.Equal(["code", "tool", "durationMs", "client"], json.Select(pair => pair.Key));
        Assert.Equal("PROJECT_NOT_FOUND", json["code"]!.GetValue<string>());
        Assert.DoesNotContain("secreto", detail, StringComparison.Ordinal);
        Assert.DoesNotContain(_project.Root, detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Recusa_sem_projeto_resolvido_leva_o_projeto_da_pasta_da_IDE_quando_o_servidor_o_conhece()
    {
        var projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;

        Call(Server(() => projectId), "project_briefing", new JsonObject { ["project"] = "outro-projeto" });

        var json = JsonNode.Parse(Assert.Single(_audit.Entries).Detail)!;
        Assert.Equal(projectId, json["projectId"]!.GetValue<string>());
    }

    [Fact]
    public void Erro_de_argumento_nao_e_recusa_do_Spock_e_nao_vira_ide_denied()
    {
        Workspace().Authorize(_project.Root);

        Call(Server(), "decisions", new JsonObject { ["limit"] = 999 });

        Assert.DoesNotContain(_audit.Entries, entry => entry.Action == "ide.denied");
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
        Assert.False(IacMcpTools.Validate.ReadOnly, "A informação padrão do spock_iac_validate já deve dizer que ele grava no histórico.");
    }

    [Fact]
    public void Catalogo_fixo_tem_nomes_unicos_e_cobre_o_que_a_tela_de_agentes_anuncia()
    {
        var names = McpCatalog.Fixed.Select(tool => tool.Name).ToList();

        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(new[] { "spock_context_bootstrap", "spock_boot", "spock_iac_validate", "spock_cloud_connections", "spock_project_scaffold_check" },
            name => Assert.Contains(name, names));
        var described = new IdeConnection("C:/spock/mariliz-runtime.exe").Describe()["tools"]!.AsArray();
        Assert.Equal(names, described.Select(tool => tool!["name"]!.GetValue<string>()));
    }
}
