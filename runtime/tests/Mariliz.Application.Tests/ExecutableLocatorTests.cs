using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public sealed class ExecutableLocatorTests : IDisposable
{
    private readonly string _first = Directory.CreateTempSubdirectory("locator-a").FullName;
    private readonly string _second = Directory.CreateTempSubdirectory("locator-b").FullName;

    public void Dispose()
    {
        Directory.Delete(_first, true);
        Directory.Delete(_second, true);
    }

    private static string Touch(string directory, string file)
    {
        var path = Path.Combine(directory, file);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Acha_o_executavel_numa_das_pastas()
    {
        var expected = Touch(_second, "claude.cmd");

        var found = new ExecutableLocator([_first, _second], [".exe", ".cmd"]).Find("claude");

        Assert.Equal(expected, found);
    }

    [Fact]
    public void A_pasta_que_vem_primeiro_vence()
    {
        var expected = Touch(_first, "codex.cmd");
        Touch(_second, "codex.cmd");

        Assert.Equal(expected, new ExecutableLocator([_first, _second], [".cmd"]).Find("codex"));
    }

    [Fact]
    public void Na_mesma_pasta_a_ordem_das_extensoes_decide()
    {
        var expected = Touch(_first, "gemini.exe");
        Touch(_first, "gemini.cmd");

        Assert.Equal(expected, new ExecutableLocator([_first], [".exe", ".cmd"]).Find("gemini"));
    }

    [Fact]
    public void O_script_sem_extensao_ao_lado_do_cmd_nao_conta_no_Windows()
    {
        Touch(_first, "claude");

        Assert.Null(new ExecutableLocator([_first], [".exe", ".cmd"]).Find("claude"));
    }

    [Fact]
    public void Sem_o_executavel_devolve_nulo()
    {
        Assert.Null(new ExecutableLocator([_first, _second], [".exe"]).Find("cursor-agent"));
    }

    [Fact]
    public void O_Claude_Code_do_app_do_Claude_entra_na_busca_com_a_versao_mais_nova_primeiro()
    {
        var older = Directory.CreateDirectory(Path.Combine(_first, "Claude-Data", "claude_pkg", "claude-code", "2.1.9", "aaa")).FullName;
        var newer = Directory.CreateDirectory(Path.Combine(_first, "Claude-Data", "claude_pkg", "claude-code", "2.1.341", "bbb")).FullName;
        Touch(older, "claude.exe");
        var expected = Touch(newer, "claude.exe");

        var directories = ExecutableLocator.BundledClaudeCodeDirectories(_first);

        Assert.Equal([newer, older], directories);
        Assert.Equal(expected, new ExecutableLocator(directories, [".exe"]).Find("claude"));
    }

    [Fact]
    public void Sem_o_app_do_Claude_nao_ha_pasta_embutida()
    {
        Assert.Empty(ExecutableLocator.BundledClaudeCodeDirectories(_second));
    }

    [Fact]
    public void Fora_do_Windows_o_nome_puro_basta()
    {
        var expected = Touch(_first, "codex");

        Assert.Equal(expected, new ExecutableLocator([_first], [""]).Find("codex"));
    }
}
