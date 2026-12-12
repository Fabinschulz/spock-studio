using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// INT-01: o que o servidor MCP grava na auditoria tem de poder ser ligado à sessão de IDE que o gerou, sem depender de o modelo repassar nada.
public sealed class McpConnectionTests : IDisposable
{
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _inner = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private McpServer Server(McpConnection connection)
    {
        var audit = new ConnectionAuditLog(_inner, connection);
        return new McpServer("1.2.3", new ProjectContextTools(
            Workspace, new TestFilesFactory(), new FakeClock { UtcNow = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero) },
            new FileTechnologyProfileStore(_project.DataDir), new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root),
            audit: audit).Tools(), audit, connection: connection);
    }

    private static void Call(McpServer server, string tool, string client = "claude-code") =>
        McpWire.Exchange(server, McpWire.Initialize(client: client), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = new JsonObject() }));

    private JsonObject Line(int index) => JsonNode.Parse(_inner.Entries[index].Detail)!.AsObject();

    [Fact]
    public void O_id_de_conexao_e_unico_por_processo_e_nao_carrega_nada_do_projeto()
    {
        var first = new McpConnection();
        var second = new McpConnection();

        Assert.Matches("^cx-[0-9a-f]{12}$", first.Id);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Toda_linha_da_sessao_leva_o_mesmo_id_a_origem_e_o_cliente()
    {
        Workspace().Authorize(_project.Root);
        var connection = new McpConnection();
        var server = Server(connection);

        Call(server, "list_projects");
        Call(server, "list_projects");

        Assert.Equal(2, _inner.Entries.Count);
        Assert.All(Enumerable.Range(0, 2), index =>
        {
            Assert.Equal(connection.Id, Line(index)["connectionId"]!.GetValue<string>());
            Assert.Equal("mcp", Line(index)["origin"]!.GetValue<string>());
            Assert.Equal("claude-code", Line(index)["client"]!.GetValue<string>());
        });
    }

    [Fact]
    public void Duas_sessoes_nao_se_misturam()
    {
        Workspace().Authorize(_project.Root);
        var one = new McpConnection();
        var other = new McpConnection();

        Call(Server(one), "list_projects");
        Call(Server(other), "list_projects", client: "cursor");

        Assert.Equal([one.Id, other.Id], Enumerable.Range(0, 2).Select(index => Line(index)["connectionId"]!.GetValue<string>()));
        Assert.Equal("cursor", Line(1)["client"]!.GetValue<string>());
    }

    [Fact]
    public void O_carimbo_nao_vaza_o_projeto_nem_muda_o_que_a_linha_ja_dizia()
    {
        Workspace().Authorize(_project.Root);

        Call(Server(new McpConnection()), "list_projects");

        Assert.DoesNotContain(_project.Root, _inner.Entries[0].Detail);
        Assert.DoesNotContain(_project.DataDir, _inner.Entries[0].Detail);
    }

    [Fact]
    public void O_decorador_nao_sobrescreve_chaves_que_a_linha_ja_tem_nem_altera_o_objeto_de_quem_chamou()
    {
        var connection = new McpConnection();
        connection.Remember("claude-code");
        var detail = new JsonObject { ["origin"] = "ui", ["client"] = "outro", ["projectId"] = "p-1" };

        new ConnectionAuditLog(_inner, connection).Record("quality.reviewed", detail);

        var written = Line(0);
        Assert.Equal("ui", written["origin"]!.GetValue<string>());
        Assert.Equal("outro", written["client"]!.GetValue<string>());
        Assert.Equal(connection.Id, written["connectionId"]!.GetValue<string>());
        Assert.False(detail.ContainsKey("connectionId"));
    }

    [Fact]
    public void Sem_cliente_conhecido_a_linha_so_leva_id_e_origem()
    {
        new ConnectionAuditLog(_inner, new McpConnection()).Record("ide.context_read", new JsonObject());

        Assert.False(Line(0).ContainsKey("client"));
        Assert.True(Line(0).ContainsKey("connectionId"));
    }
}
