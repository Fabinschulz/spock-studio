using Mariliz.Application.Quality.Conformance;

namespace Mariliz.Application.Tests;

public class PathGlobTests
{
    [Theory]
    [InlineData("**/*.cs", "Program.cs", true)]
    [InlineData("**/*.cs", "src/Domain/Order.cs", true)]
    [InlineData("**/*.cs", "src/Domain/Order.csx", false)]
    [InlineData("**/*.cs", "src/cs", false)]
    [InlineData("api/**/*.csproj", "api/Api.csproj", true)]
    [InlineData("api/**/*.csproj", "api/src/Api.csproj", true)]
    [InlineData("api/**/*.csproj", "web/Api.csproj", false)]
    [InlineData("api/**/*.csproj", "xapi/Api.csproj", false)]
    [InlineData("*.md", "README.md", true)]
    [InlineData("*.md", "docs/README.md", false)]
    [InlineData("src/*/index.ts", "src/app/index.ts", true)]
    [InlineData("src/*/index.ts", "src/app/core/index.ts", false)]
    [InlineData("src/**", "src/app/core/index.ts", true)]
    [InlineData("src/**", "other/src/index.ts", false)]
    [InlineData("**/*.{ts,tsx}", "web/src/App.tsx", true)]
    [InlineData("**/*.{ts,tsx}", "web/src/App.js", false)]
    [InlineData("file?.cs", "file1.cs", true)]
    [InlineData("file?.cs", "file12.cs", false)]
    public void O_glob_casa_como_nas_regras_geradas_pelo_harness(string glob, string path, bool expected) =>
        Assert.Equal(expected, PathGlob.IsMatch(glob, path));

    [Fact]
    public void Separador_do_windows_e_prefixo_de_pasta_atual_nao_mudam_o_resultado()
    {
        Assert.True(PathGlob.IsMatch("**/*.cs", @"src\Domain\Order.cs"));
        Assert.True(PathGlob.IsMatch("./src/**/*.cs", "src/Order.cs"));
    }

    [Fact]
    public void Caractere_especial_de_regex_no_glob_vale_como_texto()
    {
        Assert.True(PathGlob.IsMatch("src/a+b(1).cs", "src/a+b(1).cs"));
        Assert.False(PathGlob.IsMatch("src/a.b.cs", "src/aXb.cs"));
    }

    [Fact]
    public void Chave_que_nao_fecha_e_texto_e_nao_derruba_a_comparacao()
    {
        Assert.True(PathGlob.IsMatch("src/{a.cs", "src/{a.cs"));
        Assert.False(PathGlob.IsMatch("src/{a.cs", "src/a.cs"));
    }
}
