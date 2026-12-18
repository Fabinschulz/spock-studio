using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// O primeiro passo de um projeto novo (Da ideia ao projeto, modo Sessão) acontece numa pasta vazia, antes de o Harness gravar o spock.yaml:
// o servidor MCP sobe assim mesmo, só com design e scaffold, e o resto do catálogo recusa com o motivo.
public sealed class NewProjectModeTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _novo = new();
    private readonly TempProject _outro = new();

    public void Dispose()
    {
        _novo.Dispose();
        _outro.Dispose();
    }

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_novo.DataDir));

    private static string? NoDeclaration(string directory) => null;

    private McpServer Server(string folder)
    {
        var scope = McpOptions.Parse(["--project-dir", folder]).WithDirectoryResolved(NoDeclaration, allowWithoutDeclaration: true);
        Assert.True(scope.WithoutDeclaration);
        var files = new TestFilesFactory();
        var design = new ProjectDesignTools(Workspace, files, folder, scope.Scope, folderOnly: true);
        var scaffold = new ProjectScaffoldTools(Workspace, files, folder, scope.Scope, new FakeClock { UtcNow = Now }, folderOnly: true);
        return new McpServer("1.2.3", [.. design.Tools(), .. scaffold.Tools()], newProjectOnly: true);
    }

    [Fact]
    public void Pasta_sem_declaracao_so_vale_para_o_servidor_e_sem_id_nenhum()
    {
        var options = McpOptions.Parse(["--project-dir", _novo.Root]);

        var resolved = options.WithDirectoryResolved(NoDeclaration, allowWithoutDeclaration: true);

        Assert.True(resolved.WithoutDeclaration);
        Assert.Empty(resolved.Scope);
        Assert.Equal(Path.GetFullPath(_novo.Root), resolved.ProjectDirectory);
        // Quem não pede a exceção (spock db, hook) continua recusando a pasta sem declaração.
        Assert.Contains("Nenhum spock.yaml", Assert.Throws<McpOptionsException>(() => options.WithDirectoryResolved(NoDeclaration)).Message);
        // Um id explícito junto com a pasta nunca vira o modo de projeto novo.
        var withId = McpOptions.Parse(["--project", "p-aaaaaaaaaaaa", "--project-dir", _novo.Root]);
        Assert.Throws<McpOptionsException>(() => withId.WithDirectoryResolved(NoDeclaration, allowWithoutDeclaration: true));
    }

    [Fact]
    public void Declaracao_sem_id_continua_recusando_mesmo_no_modo_do_servidor()
    {
        _novo.Write("spock.yaml", "project:\n  name: loja\n");
        string? Read(string directory) => File.Exists(Path.Combine(directory, "spock.yaml")) ? File.ReadAllText(Path.Combine(directory, "spock.yaml")) : null;

        var error = Assert.Throws<McpOptionsException>(() =>
            McpOptions.Parse(["--project-dir", _novo.Root]).WithDirectoryResolved(Read, allowWithoutDeclaration: true));

        Assert.Contains("não tem project.id", error.Message);
    }

    [Fact]
    public void Resolvedor_da_pasta_enxerga_so_a_copia_que_a_contem_nunca_outro_projeto_autorizado()
    {
        var novo = Workspace().Authorize(_novo.Root).Project!.ProjectId;
        var outro = Workspace().Authorize(_outro.Root).Project!.ProjectId;
        var resolver = new McpProjectResolver(Workspace(), Path.Combine(_novo.Root, "src"), new HashSet<string>(), folderOnly: true);

        Assert.Equal(novo, resolver.Resolve(null).ProjectId);
        Assert.Equal([novo], resolver.Projects().Select(project => project.ProjectId));
        Assert.Throws<McpToolException>(() => resolver.Resolve(outro));
        // Fora de qualquer pasta autorizada não há projeto para adivinhar.
        Assert.Throws<McpToolException>(() =>
            new McpProjectResolver(Workspace(), Path.GetTempPath(), new HashSet<string>(), folderOnly: true).Resolve(null));
    }

    [Fact]
    public void Numa_pasta_vazia_autorizada_design_e_scaffold_respondem()
    {
        Workspace().Authorize(_novo.Root);
        var server = Server(_novo.Root);

        var design = McpWire.Call(server, ProjectDesignTools.PrepareTool);
        var designCheck = McpWire.Call(server, ProjectDesignTools.CheckTool);
        var scaffold = McpWire.Call(server, ProjectScaffoldTools.PrepareTool);
        var scaffoldCheck = McpWire.Call(server, ProjectScaffoldTools.CheckTool);

        Assert.False(design.Failed);
        Assert.Contains(Path.Combine(_novo.Root, ".spock", "project-design.json"), design.Text);
        Assert.False(designCheck.Failed);
        Assert.Contains("Nenhum arquivo gravado em", designCheck.Text);
        Assert.False(scaffold.Failed);
        Assert.False(scaffoldCheck.Failed);
    }

    [Fact]
    public void Lista_so_as_quatro_ferramentas_e_as_instrucoes_dizem_o_motivo()
    {
        Workspace().Authorize(_novo.Root);

        var names = McpWire.Tools(Server(_novo.Root)).Select(tool => tool!["name"]!.GetValue<string>()).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(
            [ProjectDesignTools.CheckTool, ProjectDesignTools.PrepareTool, ProjectScaffoldTools.CheckTool, ProjectScaffoldTools.PrepareTool],
            names);
        Assert.Contains("sem spock.yaml", NewProjectMode.Instructions());
    }

    [Theory]
    [InlineData("spock_context_bootstrap")]
    [InlineData("spock_search_project")]
    [InlineData("spock_boot")]
    [InlineData("spock_iac_validate")]
    [InlineData("spock_task_register")]
    public void As_demais_ferramentas_do_catalogo_recusam_com_motivo_claro(string tool)
    {
        Workspace().Authorize(_novo.Root);

        var (text, failed) = McpWire.Call(Server(_novo.Root), tool);

        Assert.True(failed);
        Assert.StartsWith($"[{McpErrorCodes.PolicyDenied}]", text);
        Assert.Contains("ainda não tem spock.yaml", text);
        Assert.Contains("aplique o Harness", text);
    }

    [Fact]
    public void Pasta_nao_autorizada_no_spock_recusa_ate_nas_ferramentas_de_projeto_novo()
    {
        Workspace().Authorize(_outro.Root);

        var (text, failed) = McpWire.Call(Server(_novo.Root), ProjectDesignTools.PrepareTool);

        Assert.True(failed);
        Assert.StartsWith($"[{McpErrorCodes.ProjectNotFound}]", text);
        Assert.DoesNotContain(_outro.Root, text);
    }

    [Fact]
    public void Toda_ferramenta_do_catalogo_fora_das_quatro_tem_recusa_e_as_quatro_nao()
    {
        var recusadas = McpToolGuide.Entries.Select(entry => entry.Name).Where(name => NewProjectMode.Refuse(name) is not null).ToList();

        Assert.Equal(McpToolGuide.Entries.Count - NewProjectMode.AllowedTools.Count, recusadas.Count);
        Assert.All(NewProjectMode.AllowedTools, name => Assert.Null(NewProjectMode.Refuse(name)));
        Assert.Null(NewProjectMode.Refuse("spock_inexistente"));
    }
}
