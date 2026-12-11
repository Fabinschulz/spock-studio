using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Com o git de verdade: o que este leitor diz é o que decide se um arquivo é relido ou não na atualização do índice.
public class GitTrackedReaderTests
{
    private static readonly GitTrackedReader Reader = new(new SystemProcessRunner());

    private static TempProject Repository()
    {
        var project = new TempProject();
        project.Write("README.md", "# Loja\n");
        project.Write("src/Frete.cs", "public class Frete { }\n");
        project.Write("src/Prazo.cs", "public class Prazo { }\n");
        project.Git("init", "-q", "-b", "main");
        project.Git("config", "core.autocrlf", "false");
        Commit(project, "base");
        return project;
    }

    private static void Commit(TempProject project, string message)
    {
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-q", "-m", message);
    }

    private static GitTrackedState? Read(TempProject project, string folder = "") =>
        Reader.ReadAsync(folder.Length == 0 ? project.Root : Path.Combine(project.Root, folder), CancellationToken.None).GetAwaiter().GetResult();

    private static IReadOnlySet<string>? Changed(TempProject project, string from, string to, string folder = "") =>
        Reader.ChangedBetweenAsync(folder.Length == 0 ? project.Root : Path.Combine(project.Root, folder), from, to, CancellationToken.None).GetAwaiter().GetResult();

    [ToolFact("git")]
    public void Pasta_limpa_traz_o_commit_os_rastreados_e_nada_alterado()
    {
        using var project = Repository();

        var state = Read(project)!;

        Assert.Equal(project.GitOutput("rev-parse", "HEAD"), state.Head);
        Assert.Equal(["README.md", "src/Frete.cs", "src/Prazo.cs"], state.Tracked.Order(StringComparer.Ordinal));
        Assert.Empty(state.Dirty);
    }

    [ToolFact("git")]
    public void Editado_preparado_renomeado_e_apagado_contam_como_alterados_e_o_nao_rastreado_fica_de_fora()
    {
        using var project = Repository();
        project.Write("docs/guia.md", "Guia.\n");
        project.Write("docs/velho.md", "Velho.\n");
        Commit(project, "docs");
        project.Write("README.md", "# Loja\n\nMudou.\n");
        project.Write("src/Novo.cs", "public class Novo { }\n");
        project.Git("add", "src/Novo.cs");
        project.Git("mv", "src/Prazo.cs", "src/Entrega.cs");
        File.Delete(Path.Combine(project.Root, "docs", "velho.md"));
        project.Write("notas.txt", "Anotação que o git não rastreia.\n");

        var state = Read(project)!;

        // O renomeado entra pelos dois nomes: o antigo deixou de existir e o novo tem conteúdo que o HEAD não conhece por esse caminho.
        Assert.Equal(["README.md", "docs/velho.md", "src/Entrega.cs", "src/Novo.cs", "src/Prazo.cs"], state.Dirty.Order(StringComparer.Ordinal));
        Assert.Contains("docs/guia.md", state.Tracked);
        Assert.Contains("src/Novo.cs", state.Tracked);
        Assert.DoesNotContain("notas.txt", state.Tracked);
        Assert.DoesNotContain("notas.txt", state.Dirty);
    }

    // O git deixa de conferir o conteúdo destes arquivos: ele não pode responder por eles.
    [ToolFact("git")]
    public void Arquivo_que_o_git_foi_mandado_nao_conferir_nao_conta_como_rastreado()
    {
        using var project = Repository();
        project.Git("update-index", "--assume-unchanged", "src/Frete.cs");
        project.Git("update-index", "--skip-worktree", "src/Prazo.cs");
        project.Write("src/Frete.cs", "public class Frete { /* mudou */ }\n");

        var state = Read(project)!;

        Assert.Equal(["README.md"], state.Tracked);
        Assert.Empty(state.Dirty);
    }

    [ToolFact("git")]
    public void Projeto_numa_subpasta_do_repositorio_traz_caminhos_relativos_a_ela_e_so_o_que_esta_dentro()
    {
        using var project = Repository();
        project.Write("web/src/app.ts", "export const app = 1;\n");
        project.Write("web/docs/guia de instalação.md", "Guia.\n");
        Commit(project, "web");
        var before = project.GitOutput("rev-parse", "HEAD");
        project.Write("web/src/app.ts", "export const app = 2;\n");
        project.Write("README.md", "# Loja\n\nFora da pasta do projeto.\n");

        var state = Read(project, "web")!;

        Assert.Equal(["docs/guia de instalação.md", "src/app.ts"], state.Tracked.Order(StringComparer.Ordinal));
        Assert.Equal(["src/app.ts"], state.Dirty);

        Commit(project, "muda os dois");
        Assert.Equal(["src/app.ts"], Changed(project, before, project.GitOutput("rev-parse", "HEAD"), "web")!);
    }

    [ToolFact("git")]
    public void Diferenca_entre_commits_lista_o_que_mudou_entrou_e_saiu()
    {
        using var project = Repository();
        var before = project.GitOutput("rev-parse", "HEAD");
        project.Write("src/Frete.cs", "public class Frete { public int Valor => 10; }\n");
        project.Write("docs/novo.md", "Novo.\n");
        File.Delete(Path.Combine(project.Root, "src", "Prazo.cs"));
        Commit(project, "muda");
        var after = project.GitOutput("rev-parse", "HEAD");

        Assert.Equal(["docs/novo.md", "src/Frete.cs", "src/Prazo.cs"], Changed(project, before, after)!.Order(StringComparer.Ordinal));
        Assert.Empty(Changed(project, after, after)!);
    }

    [ToolFact("git")]
    public void Commit_que_nao_existe_ou_texto_que_nao_e_commit_voltam_nulo_sem_rodar_como_opcao()
    {
        using var project = Repository();
        var head = project.GitOutput("rev-parse", "HEAD");

        Assert.Null(Changed(project, new string('0', 39) + "1", head));
        Assert.Null(Changed(project, "--output=invadido.txt", head));
        Assert.Null(Changed(project, head, "main"));
        Assert.False(project.Exists("invadido.txt"));
    }

    [ToolFact("git")]
    public void Pasta_fora_de_repositorio_e_repositorio_sem_commit_voltam_nulo()
    {
        using var plain = new TempProject();
        plain.Write("README.md", "# Sem git\n");
        using var unborn = new TempProject();
        unborn.Write("README.md", "# Sem commit\n");
        unborn.Git("init", "-q", "-b", "main");

        Assert.Null(Read(plain));
        Assert.Null(Read(unborn));
    }

    [Fact]
    public void Sem_o_git_na_maquina_volta_nulo()
    {
        using var project = new TempProject();
        var reader = new GitTrackedReader(new InterceptingRunner((_, _) => Task.FromResult<ProcessResult?>(new(-1, "", "", false, true))));

        Assert.Null(reader.ReadAsync(project.Root, CancellationToken.None).GetAwaiter().GetResult());
    }

    // Os leitores passam pelo executor único: o prefixo e o ambiente seguros de sempre, o tempo limite próprio e nenhum hooksPath.
    [Fact]
    public async Task O_leitor_usa_o_executor_unico_com_a_linha_de_comando_de_leitura()
    {
        using var project = new TempProject();
        var seen = new List<ProcessSpec>();
        var reader = new GitTrackedReader(new InterceptingRunner((spec, _) =>
        {
            seen.Add(spec);
            return Task.FromResult<ProcessResult?>(new(0, "", "", false, false));
        }));

        await reader.ReadAsync(project.Root, CancellationToken.None);

        Assert.NotEmpty(seen);
        Assert.All(seen, spec =>
        {
            Assert.Equal("git", spec.Executable);
            Assert.Equal(["--no-pager", "-c", "core.fsmonitor=false", "-c", "core.quotepath=false"], spec.Arguments.Take(5));
            Assert.DoesNotContain(spec.Arguments, argument => argument.StartsWith("core.hooksPath=", StringComparison.Ordinal));
            Assert.Equal(TimeSpan.FromSeconds(15), spec.Timeout);
            Assert.Equal("0", spec.Environment!["GIT_TERMINAL_PROMPT"]);
            Assert.Equal("0", spec.Environment["GIT_OPTIONAL_LOCKS"]);
            Assert.Equal("cat", spec.Environment["GIT_PAGER"]);
        });
    }

    // O executor limita o tamanho da saída: uma lista que não termina em NUL veio pela metade.
    [Fact]
    public void Lista_cortada_no_meio_nao_serve_para_decidir()
    {
        using var project = new TempProject();
        var reader = new GitTrackedReader(new InterceptingRunner((spec, _) => Task.FromResult<ProcessResult?>(
            spec.Arguments.Contains("rev-parse") ? new(0, $"\n{new string('a', 40)}\n", "", false, false)
            : spec.Arguments.Contains("ls-files") ? new(0, "H README.md\0H src/Fre\n", "", false, false)
            : new(0, "", "", false, false))));

        Assert.Null(reader.ReadAsync(project.Root, CancellationToken.None).GetAwaiter().GetResult());
    }
}
