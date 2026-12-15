using System.Text.Json.Nodes;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O que o motor responde de verdade em repo.* (git real, GitHub simulado). A interface confere o Zod contra estas fixtures.
public sealed class RepositoryContractTests : IDisposable
{
    private readonly RepositoryRig _rig = new("ghp_TokenDeTeste0123456789");
    private readonly RepositoryRequestHandler _handler;

    public RepositoryContractTests() => _handler = new RepositoryRequestHandler(_rig.Services);

    public void Dispose() => _rig.Dispose();

    private async Task<JsonNode> CallAsync(string method, JsonObject args) =>
        (await _handler.HandleAsync(method, new RequestParams(args), CancellationToken.None));

    private JsonNode Normalized(JsonNode node)
    {
        var json = GoldenFixtures.Normalize(node, _rig.ProjectId, _rig.Project.Root).ToJsonString();
        json = json.Replace(_rig.Project.DataDir.Replace("\\", "\\\\"), "<dados>").Replace("\\\\", "/");
        json = json.Replace(Path.GetFileName(_rig.Project.Root), "projeto");
        json = System.Text.RegularExpressions.Regex.Replace(json, "[0-9a-f]{40}", "0000000000000000000000000000000000000000");
        json = System.Text.RegularExpressions.Regex.Replace(json, "app-1-tarefa-[0-9a-f]{6}", "app-1-tarefa-0a1b2c");
        json = System.Text.RegularExpressions.Regex.Replace(json, "\\d{4}-\\d\\d-\\d\\dT[0-9:.]+\\+00:00", "2026-01-01T00:00:00+00:00");
        return JsonNode.Parse(json)!;
    }

    [Fact]
    public async Task Fixtures_de_contrato_do_preparo_do_repositorio()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var resolve = await CallAsync(ProtocolMethods.RepositoryResolve, new JsonObject { ["projectId"] = _rig.ProjectId });
        var prepare = await CallAsync(ProtocolMethods.RepositoryPrepare,
            new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-1-tarefa", ["brief"] = "TAREFA: APP-1\n" });
        var workspaces = await CallAsync(ProtocolMethods.RepositoryWorkspaces, new JsonObject { ["projectId"] = _rig.ProjectId });
        var discard = await CallAsync(ProtocolMethods.RepositoryDiscard, new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-1-tarefa" });
        _rig.Transport.Handler = _ => FakeConnectorTransport.Json(new JsonArray(new JsonObject
        {
            ["full_name"] = "acme/loja", ["private"] = true, ["default_branch"] = "develop", ["description"] = "Loja",
            ["pushed_at"] = "2026-12-01T10:00:00Z", ["html_url"] = "https://github.com/acme/loja", ["disabled"] = false
        }));
        var catalog = await CallAsync(ProtocolMethods.RepositoryCatalog, new JsonObject { ["query"] = "loja" });

        Assert.Equal("ready", prepare["outcome"]!["state"]!.GetValue<string>());
        GoldenFixtures.Check("repo-resolve", Normalized(resolve));
        GoldenFixtures.Check("repo-prepare-ready", Normalized(prepare));
        GoldenFixtures.Check("repo-workspaces", Normalized(workspaces));
        GoldenFixtures.Check("repo-discard", Normalized(discard));
        GoldenFixtures.Check("repo-catalog", Normalized(catalog));
    }

    [Fact]
    public async Task Fixtures_de_contrato_da_limpeza_de_ambientes_abandonados()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        await CallAsync(ProtocolMethods.RepositoryPrepare, new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-1-segura", ["brief"] = "TAREFA: APP-1\n" });
        var busy = await CallAsync(ProtocolMethods.RepositoryPrepare, new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-2-em-andamento", ["brief"] = "TAREFA: APP-2\n" });
        File.WriteAllText(Path.Combine(busy["outcome"]!["workspace"]!["workingDirectory"]!.GetValue<string>(), "meio.txt"), "pela metade\n");
        _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddDays(20);

        var plan = await CallAsync(ProtocolMethods.RepositoryCleanup, new JsonObject());
        var safe = plan["plan"]!["workspaces"]![0]!["workspaceId"]!.GetValue<string>();
        var outcome = await CallAsync(ProtocolMethods.RepositoryCleanup,
            new JsonObject { ["apply"] = true, ["workspaces"] = new JsonArray(JsonValue.Create(safe)) });

        Assert.Single(plan["plan"]!["workspaces"]!.AsArray());
        Assert.Single(plan["plan"]!["workspacesKept"]!.AsArray());
        Assert.True(outcome["outcome"]!["results"]![0]!["removed"]!.GetValue<bool>());
        GoldenFixtures.Check("repo-cleanup-plan", Normalized(plan));
        GoldenFixtures.Check("repo-cleanup-outcome", Normalized(outcome));
    }

    [Fact]
    public async Task Fixture_de_contrato_da_limpeza_automatica()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        await CallAsync(ProtocolMethods.RepositoryPrepare, new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-1-segura", ["brief"] = "TAREFA: APP-1\n" });
        _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddDays(40);

        var initial = await CallAsync(ProtocolMethods.RepositoryAutoCleanup, new JsonObject());
        var off = await CallAsync(ProtocolMethods.RepositoryAutoCleanup, new JsonObject { ["enabled"] = false, ["run"] = true });
        var ran = await CallAsync(ProtocolMethods.RepositoryAutoCleanup, new JsonObject { ["enabled"] = true, ["minIdleDays"] = 30, ["run"] = true });

        Assert.True(initial["autoCleanup"]!["settings"]!["enabled"]!.GetValue<bool>());
        Assert.Null(initial["autoCleanup"]!["lastRun"]);
        Assert.False(off["autoCleanup"]!["settings"]!["enabled"]!.GetValue<bool>());
        Assert.False(off["autoCleanup"]!["ran"]!.GetValue<bool>());
        Assert.True(ran["autoCleanup"]!["ran"]!.GetValue<bool>());
        Assert.Single(ran["autoCleanup"]!["lastRun"]!["removed"]!.AsArray());
        Assert.Empty(ran["autoCleanup"]!["lastRun"]!["clones"]!.AsArray());
        GoldenFixtures.Check("repo-autocleanup-default", Normalized(initial));
        GoldenFixtures.Check("repo-autocleanup-off", Normalized(off));
        GoldenFixtures.Check("repo-autocleanup-ran", Normalized(ran));
        await Assert.ThrowsAsync<ParamException>(() => CallAsync(ProtocolMethods.RepositoryAutoCleanup, new JsonObject { ["minIdleDays"] = 5 }));
    }

    [Fact]
    public async Task Limpeza_com_parametro_invalido_e_recusada_sem_apagar_nada()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        await Assert.ThrowsAsync<ParamException>(() => CallAsync(ProtocolMethods.RepositoryCleanup, new JsonObject { ["minIdleDays"] = 0 }));
        await Assert.ThrowsAsync<ParamException>(() => CallAsync(ProtocolMethods.RepositoryCleanup, new JsonObject { ["apply"] = true }));
        await Assert.ThrowsAsync<ParamException>(() => CallAsync(ProtocolMethods.RepositoryCleanup, new JsonObject { ["apply"] = true, ["workspaces"] = "nao-e-lista" }));
    }

    [Fact]
    public async Task Fixture_de_contrato_da_decisao_quando_nao_ha_base_conhecida()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "trunk");
        _rig.Authorize();

        var prepare = await CallAsync(ProtocolMethods.RepositoryPrepare,
            new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-1-tarefa", ["brief"] = "TAREFA: APP-1\n" });

        Assert.Equal("needs_decision", prepare["outcome"]!["state"]!.GetValue<string>());
        Assert.NotNull(prepare["outcome"]!["decision"]);
        GoldenFixtures.Check("repo-prepare-decision", Normalized(prepare));
    }

    [Theory]
    [InlineData("baseSource", "banana")]
    public async Task Parametro_invalido_e_recusado_sem_preparar_nada(string name, string value)
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        await Assert.ThrowsAsync<ParamException>(() => CallAsync(ProtocolMethods.RepositoryPrepare,
            new JsonObject { ["projectId"] = _rig.ProjectId, ["branch"] = "spock/app-1-tarefa", ["brief"] = "x", [name] = value }));
        Assert.Empty(await _rig.Services.Lifecycle.ListAsync(_rig.ProjectId, CancellationToken.None));
    }
}
