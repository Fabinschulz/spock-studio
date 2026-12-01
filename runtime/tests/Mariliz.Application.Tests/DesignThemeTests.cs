using Mariliz.Application.Design;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A identidade visual vem só dos arquivos de estilo do projeto de referência: o que ele não declara não aparece.
public sealed class DesignThemeTests : IDisposable
{
    private const string Styles = """
        /* tokens do painel */
        html {
          color-scheme: dark;
          --gray-850: #121212;
          --bg: #000000;
          --brand: var(--tenant-primary, #d04d27);
          --radius-md: 14px;
          --font-sans: ui-sans-serif, system-ui, 'Segoe UI';
        }

        html[data-theme='light'] {
          color-scheme: light;
          --bg: #f5f5f7;
        }

        .card { --not-a-token: 1px; color: red; }
        """;

    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _referenceId;
    private readonly string _newId;
    private readonly string _newRoot;

    public DesignThemeTests()
    {
        var reference = Path.Combine(_project.Root, "painel");
        _newRoot = Path.Combine(_project.Root, "novo");
        Directory.CreateDirectory(reference);
        Directory.CreateDirectory(_newRoot);
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _referenceId = _workspace.Authorize(reference).Project!.ProjectId;
        _newId = _workspace.Authorize(_newRoot).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private void Reference(string path, string content) => _project.Write($"painel/{path}", content);

    [Fact]
    public void Le_marca_raio_fonte_esquema_e_a_variante_clara()
    {
        var theme = DesignThemeReader.Parse("src/app/globals.scss", Styles);

        Assert.Equal("dark", theme.ColorScheme);
        Assert.Equal("#d04d27", theme.Brand);
        Assert.Equal("14px", theme.Radius);
        Assert.Equal("#000000", theme.Base["--bg"]);
        Assert.DoesNotContain("--not-a-token", theme.Base.Keys);
        Assert.Equal("#f5f5f7", theme.Variants["light"]["--bg"]);
        Assert.Contains("ui-sans-serif", Assert.Single(theme.Fonts));
    }

    [Fact]
    public void O_css_gerado_tem_o_padrao_e_cada_variante()
    {
        var css = DesignThemeReader.Css(DesignThemeReader.Parse("x.css", Styles));

        Assert.StartsWith(":root {\n  color-scheme: dark;\n", css);
        Assert.Contains("  --brand: var(--tenant-primary, #d04d27);", css);
        Assert.Contains(":root[data-theme='light'] {\n  color-scheme: light;\n  --bg: #f5f5f7;\n}", css);
    }

    [Fact]
    public void Escolhe_o_arquivo_que_declara_a_cor_de_marca_e_ignora_node_modules()
    {
        Reference("node_modules/lib/theme.css", ":root { --primary: #ff0000; }");
        Reference("src/other.css", ":root { --space: 4px; --gap: 8px; --pad: 2px; }");
        Reference("src/app/globals.scss", Styles);

        var theme = DesignThemeReader.Read(new TestFilesFactory().Open(Path.Combine(_project.Root, "painel")));

        Assert.Equal("src/app/globals.scss", theme!.Source);
        Assert.Equal("#d04d27", theme.Brand);
    }

    [Fact]
    public void Projeto_sem_variaveis_de_tema_nao_devolve_nada()
    {
        Reference("src/app.css", ".a { color: red; }");

        Assert.Null(DesignThemeReader.Read(new TestFilesFactory().Open(Path.Combine(_project.Root, "painel"))));
    }

    private McpTool Tool() => new DesignThemeTools(() => _workspace, new TestFilesFactory(), _newRoot, McpScope.Of(_referenceId, _newId))
        .Tools().Single(tool => tool.Info.Name == DesignThemeTools.ReadTool);

    [Fact]
    public async Task A_ferramenta_entrega_o_tema_do_projeto_de_referencia_sem_aceitar_pasta_fora_do_spock()
    {
        Reference("src/app/globals.scss", Styles);

        var text = (await McpContracts.ReplyAsync(Tool(), new McpCall(new() { ["reference"] = "painel" }, "teste", CancellationToken.None))).Text;
        var outside = await Assert.ThrowsAsync<McpToolException>(() => Tool().Call(new McpCall(new() { ["reference"] = "C:/Windows" }, "teste", CancellationToken.None)));

        Assert.Contains("Cor de marca: #d04d27", text);
        Assert.Contains("```css\n:root {", text);
        Assert.Contains("Não copie componentes", text);
        Assert.False(Tool().Info.OpenWorld);
        Assert.NotNull(outside);
    }
}
