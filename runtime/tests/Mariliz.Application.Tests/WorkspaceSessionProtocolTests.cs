using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.WorkspaceSession;

namespace Mariliz.Application.Tests;

public sealed class WorkspaceSessionProtocolTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly EngineSession _session;
    private readonly string _projectId;
    private readonly FakeClock _clock = new() { UtcNow = Now };
    private readonly FileWorkspaceSessionStore _store;

    public WorkspaceSessionProtocolTests()
    {
        var engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        _projectId = engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FileWorkspaceSessionStore(_project.DataDir);
        var sessions = new WorkspaceSessionService(engine.Workspace, _store, _clock);
        _session = new EngineSession("test", workspace: engine.Workspace, workspaceSessions: sessions);
    }

    public void Dispose() => _project.Dispose();

    private JsonObject Call(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private JsonObject Result(string method, JsonObject parameters) =>
        Call(method, parameters)["result"]?.AsObject() ?? throw new InvalidOperationException(Call(method, parameters).ToJsonString());

    [Fact]
    public void Os_metodos_da_sessao_sao_anunciados_no_hello()
    {
        var hello = _session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "h", ["method"] = "engine.hello",
            ["params"] = new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "t" }
        }.ToJsonString()).Response["result"]!["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.All(ProtocolMethods.WorkspaceSession, method => Assert.Contains(method, hello));
    }

    [Fact]
    public void Read_sem_arquivo_devolve_sessao_vazia_e_append_persiste_apos_reinicio()
    {
        var empty = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        Assert.Equal(WorkspaceSessionContract.Version, empty["contract"]!.GetValue<string>());
        Assert.Equal(0, empty["version"]!.GetValue<int>());
        Assert.Empty(empty["messages"]!.AsArray());

        var bootId = BootIds.New();
        var written = Result(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "user", ["text"] = "Quais riscos o projeto tem?" },
                new JsonObject { ["role"] = "assistant", ["text"] = "Revisar os riscos", ["bootId"] = bootId }
            }
        })["session"]!;

        Assert.Equal(1, written["version"]!.GetValue<int>());
        Assert.Equal(2, written["messages"]!.AsArray().Count);

        // Persistência no disco, independente da sessão HTTP do motor.
        var fromDisk = _store.Load(_projectId)!;
        Assert.Equal(2, fromDisk.Messages.Count);
        Assert.Equal("user", fromDisk.Messages[0].Role);
        Assert.Equal(bootId, fromDisk.Messages[1].BootId);
        Assert.Equal("Revisar os riscos", fromDisk.Messages[1].Text);

        var again = Result(ProtocolMethods.WorkspaceSessionRead, new JsonObject { ["projectId"] = _projectId })["session"]!;
        Assert.Equal(2, again["messages"]!.AsArray().Count);
    }

    [Fact]
    public void Append_recusa_papel_invalido_e_usuario_com_bootId()
    {
        var role = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray { new JsonObject { ["role"] = "system", ["text"] = "x" } }
        });
        var userBoot = Call(ProtocolMethods.WorkspaceSessionAppend, new JsonObject
        {
            ["projectId"] = _projectId,
            ["messages"] = new JsonArray
            {
                new JsonObject { ["role"] = "user", ["text"] = "oi", ["bootId"] = BootIds.New() }
            }
        });

        Assert.Equal("SESSION_INVALID", role["error"]!["code"]!.GetValue<string>());
        Assert.Equal("SESSION_INVALID", userBoot["error"]!["code"]!.GetValue<string>());
    }
}
