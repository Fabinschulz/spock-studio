using System.Text.Json.Nodes;
using Mariliz.Application.Databases;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Databases;

namespace Mariliz.Application.Tests;

// A tela do Banco mostra o que o plano do Harness gravou para a IDE alcançar os bancos declarados. A leitura só compara com o que o
// Spock geraria da declaração; não grava nada e nunca devolve o conteúdo dos arquivos.
public sealed class DatabaseIdeStatusTests : IDisposable
{
    private const string Stable = "spk-01M7GTEK00ABCDEFGHJKMNPQRS";
    private const string Databases = "databases:\n- id: local\n  engine: sqlite\n  path: db/dev.sqlite\n";
    private static readonly DatabaseDeclaration[] Declared = [new() { Id = "local", Engine = "sqlite", Path = "db/dev.sqlite" }];
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly string _projectId;

    public DatabaseIdeStatusTests()
    {
        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n{Databases}");
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private DatabaseConnectionService Service() =>
        new(Workspace(), new TestFilesFactory(), new FileDatabaseConnectionStore(_project.DataDir), new MemoryVault(), new FakeClock());

    private Journey NewJourney()
    {
        var installer = Journey.FakeInstaller(_project);
        return new Journey(_project, async (spec, ct) => spec.Executable == "spock"
            ? new ProcessResult(0, "0.1.0\n", "", false, false)
            : await installer(spec, ct));
    }

    private async Task<DatabaseIdeStatus> StatusAsync() =>
        (await Service().ReadAsync(_projectId, CancellationToken.None)).Ide!;

    private async Task ApplyPlanAsync()
    {
        var journey = NewJourney();
        await journey.ApplyAsync(await journey.PlanAsync(databases: Declared));
    }

    [Fact]
    public async Task Antes_do_plano_o_arquivo_e_a_chave_da_ide_faltam()
    {
        var ide = await StatusAsync();

        Assert.Equal(IdeLinkState.Absent, ide.Config);
        Assert.Equal(".spock/dbhub.toml", ide.ConfigPath);
        var entry = Assert.Single(ide.Entries);
        Assert.Equal(("claude-code", ".mcp.json", IdeLinkState.Absent), (entry.Environment, entry.Path, entry.State));
    }

    [Fact]
    public async Task Depois_do_plano_aplicado_tudo_confere_com_a_declaracao()
    {
        await ApplyPlanAsync();

        var ide = await StatusAsync();

        Assert.Equal(IdeLinkState.InSync, ide.Config);
        Assert.Equal(IdeLinkState.InSync, Assert.Single(ide.Entries).State);
    }

    [Fact]
    public async Task Arquivo_do_dbhub_editado_a_mao_diverge()
    {
        await ApplyPlanAsync();
        var path = HarnessNaming.Spock.DatabaseConfig;
        _project.Write(path, _project.Read(path)! + "\n[[tools]]\nname = \"execute_sql\"\nsource = \"local\"\nreadonly = false\n");

        Assert.Equal(IdeLinkState.Differs, (await StatusAsync()).Config);
    }

    [Fact]
    public async Task Chave_da_ide_alterada_diverge_e_json_ilegivel_nao_derruba_a_leitura()
    {
        await ApplyPlanAsync();
        var root = JsonNode.Parse(_project.Read(Catalog.PathMcpJson)!)!.AsObject();
        root["mcpServers"]!["spock-db"]!["command"] = "outro";
        _project.Write(Catalog.PathMcpJson, root.ToJsonString());
        Assert.Equal(IdeLinkState.Differs, Assert.Single((await StatusAsync()).Entries).State);

        _project.Write(Catalog.PathMcpJson, "{ isto nao e json");
        Assert.Equal(IdeLinkState.Unreadable, Assert.Single((await StatusAsync()).Entries).State);
    }

    [Fact]
    public async Task Ide_com_a_chave_gravada_aparece_mesmo_fora_da_lista_de_ambientes()
    {
        _project.Write(Catalog.PathCursorMcp, "{ \"mcpServers\": { \"spock-db\": " + DatabaseMcp.CursorServer() + " } }");

        var entries = (await StatusAsync()).Entries;

        Assert.Equal(["claude-code", "cursor"], entries.Select(entry => entry.Environment).Order());
        Assert.Equal(IdeLinkState.InSync, entries.Single(entry => entry.Environment == "cursor").State);
    }

    [Fact]
    public async Task Sem_bancos_declarados_nao_ha_estado_da_ide()
    {
        _project.Write(HarnessNaming.Spock.Declaration,
            $"schema: 1\nproject:\n  id: {Stable}\n  name: loja\nimplementationModel: mariliz\naiEnvironment: claude-code\n");

        var overview = await Service().ReadAsync(_projectId, CancellationToken.None);

        Assert.Null(overview.Ide);
    }

    [Fact]
    public async Task O_protocolo_devolve_o_estado_sem_o_conteudo_dos_arquivos()
    {
        await ApplyPlanAsync();
        var session = new EngineSession("test", workspace: Workspace(), databases: Service());

        var listed = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = "database.list", ["params"] = new JsonObject { ["projectId"] = _projectId }
        }.ToJsonString()).Response.ToJsonString();

        Assert.Contains("\"ide\":{\"configPath\":\".spock/dbhub.toml\",\"config\":\"inSync\",\"entries\":[{\"environment\":\"claude-code\",\"path\":\".mcp.json\",\"state\":\"inSync\"}]}", listed);
        Assert.DoesNotContain("execute_sql", listed);
    }
}
