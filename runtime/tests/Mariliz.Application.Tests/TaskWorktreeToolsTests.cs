using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O ambiente de uma tarefa é uma worktree do repositório do projeto, fora da pasta autorizada. Quando a IDE roda nela (--project-dir), as
// ferramentas de git, revisão e entrega leem a worktree, e só quando o git prova que ela é do mesmo repositório. Repositórios git de verdade.
public sealed class TaskWorktreeToolsTests : IDisposable
{
    private const string Branch = "tarefa/app-1-frete";
    private static readonly string Token = "ghp_" + new string('w', 36);
    private readonly IntegrationHarness _h = new();
    private readonly GitLab _lab = new();
    private readonly FileReviewStore _store;
    private readonly string _worktree;

    public TaskWorktreeToolsTests()
    {
        _store = new FileReviewStore(_h.DataDir);
        var root = _h.Project.Root;
        _lab.Run(root, "init", "-b", "main");
        _lab.Run(root, "add", "-A");
        _lab.Run(root, "commit", "-q", "-m", "inicio");

        // O que o Spock faz no ambiente: uma worktree em outra pasta, numa branch da tarefa, com o trabalho do agente.
        _worktree = Path.Combine(_lab.Folder, "ambiente");
        _lab.Run(root, "worktree", "add", "-b", Branch, _worktree);
        _lab.Commit(_worktree, "src/frete.ts", "export const frete = 10;\n", "feat: calcula o frete");
        _lab.Commit(_worktree, "src/prazo.ts", "export const prazo = 3;\n", "feat: calcula o prazo");
        File.WriteAllText(Path.Combine(_worktree, "src", "segredo.ts"), "export const token = \"" + Token + "\";\n");
        // Só a pasta original tem este arquivo: nenhuma ferramenta pode vê-lo quando a IDE está na worktree.
        File.WriteAllText(Path.Combine(root, "so-na-original.txt"), "nao e da tarefa\n");
    }

    public void Dispose()
    {
        _h.Dispose();
        _lab.Dispose();
    }

    private IReadOnlySet<string> Scope => McpScope.Of(_h.ProjectId);

    private static JsonObject Call(McpServer server, string tool)
    {
        var result = McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = new JsonObject() }))[^1]["result"]!.AsObject();
        Assert.True(result["isError"] is null || !result["isError"]!.GetValue<bool>(), result.ToJsonString());
        return result;
    }

    private JsonNode GitChanges(string directory)
    {
        var server = new McpServer("1.2.3", new GitChangesTool(() => _h.Workspace, new SystemProcessRunner(), directory, Scope, _h.Audit).Tools(), _h.Audit);
        var structured = Call(server, GitChangesTool.Name)["structuredContent"]!;
        McpContracts.AssertValid(GitChangesTool.Name, structured);
        return structured;
    }

    private McpServer ReviewServer(string directory) => new("1.2.3", new ReviewChangesTool(() => _h.Workspace,
        authorizer => new CodeReviewService(authorizer, new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory()), _store, new SystemClock(), new TestFilesFactory(), _h.Audit),
        directory, Scope, new WorkingCopyResolver(new SystemProcessRunner())).Tools(), _h.Audit);

    private JsonNode Review(string directory)
    {
        var structured = Call(ReviewServer(directory), ReviewChangesTool.Name)["structuredContent"]!;
        McpContracts.AssertValid(ReviewChangesTool.Name, structured);
        return structured;
    }

    private JsonNode Delivery(string directory)
    {
        var git = new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory());
        var server = new McpServer("1.2.3", new DeliveryCheckTool(() => _h.Workspace, _ => _h.Hub, _store,
            workspace => new ReviewDecisionService(workspace, _store, _h.Clock, _h.Audit), directory, Scope, _h.Audit, git.ReadWorkingTreeAsync, new TestFilesFactory(),
            new WorkingCopyResolver(new SystemProcessRunner())).Tools(), _h.Audit);
        var structured = Call(server, DeliveryCheckTool.Name)["structuredContent"]!;
        McpContracts.AssertValid(DeliveryCheckTool.Name, structured);
        return structured;
    }

    private static List<string> Paths(JsonNode list) => list.AsArray().Select(node => node!["path"]!.GetValue<string>()).ToList();

    private static List<string> Limitations(JsonNode structured) => structured["limitations"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

    [Fact]
    public void Git_changes_na_worktree_mostra_a_branch_e_os_commits_da_tarefa()
    {
        var structured = GitChanges(_worktree);

        Assert.Equal(Branch, structured["repository"]!["branch"]!.GetValue<string>());
        Assert.Equal(2, structured["totals"]!["commits"]!.GetValue<int>());
        Assert.Equal(["feat: calcula o prazo", "feat: calcula o frete"], structured["commits"]!.AsArray().Select(c => c!["subject"]!.GetValue<string>()).ToList());
        Assert.Equal(["src/frete.ts", "src/prazo.ts"], Paths(structured["branchFiles"]!).Order(StringComparer.Ordinal).ToList());
        // A pasta de trabalho é a da worktree: o arquivo novo do agente aparece, o da pasta original não.
        Assert.Contains("src/segredo.ts", Paths(structured["workingFiles"]!));
        Assert.DoesNotContain("so-na-original.txt", Paths(structured["workingFiles"]!));
        Assert.Contains(WorkingCopyResolver.TaskWorktreeNotice, Limitations(structured));
    }

    [Fact]
    public void Git_changes_na_pasta_original_continua_lendo_a_original()
    {
        var structured = GitChanges(_h.Project.Root);

        Assert.Equal("main", structured["repository"]!["branch"]!.GetValue<string>());
        Assert.Equal(0, structured["totals"]!["commits"]!.GetValue<int>());
        Assert.Contains("so-na-original.txt", Paths(structured["workingFiles"]!));
        Assert.DoesNotContain(WorkingCopyResolver.TaskWorktreeNotice, Limitations(structured));
        Assert.DoesNotContain(Limitations(structured), text => text.Contains("não faz parte dela", StringComparison.Ordinal));
    }

    [Fact]
    public void Review_changes_na_worktree_revisa_o_trabalho_do_agente_e_nao_a_pasta_original()
    {
        var structured = Review(_worktree);

        Assert.Equal("rejected", structured["verdict"]!.GetValue<string>());
        var findings = structured["findings"]!.AsArray();
        Assert.Contains(findings, finding => finding!["ruleId"]!.GetValue<string>() == "QR-SEC-001" && finding["path"]!.GetValue<string>() == "src/segredo.ts");
        Assert.DoesNotContain(findings, finding => finding!["path"]!.GetValue<string>() == "so-na-original.txt");
        Assert.DoesNotContain(Token, structured.ToJsonString());
        Assert.Contains(WorkingCopyResolver.TaskWorktreeNotice, Limitations(structured));

        // O relatório é do projeto (é por ele que a entrega acha a revisão) e fala da branch e dos arquivos da worktree.
        var stored = Assert.Single(_store.List(_h.ProjectId));
        Assert.Equal(Branch, stored.Branch);
        Assert.Equal(["src/segredo.ts"], stored.Files.Select(file => file.Path).ToList());
    }

    [Fact]
    public void Review_changes_na_pasta_original_nao_ve_a_worktree()
    {
        var structured = Review(_h.Project.Root);

        Assert.Equal("main", Assert.Single(_store.List(_h.ProjectId)).Branch);
        Assert.DoesNotContain(structured["findings"]!.AsArray(), finding => finding!["path"]!.GetValue<string>() == "src/segredo.ts");
        Assert.DoesNotContain(WorkingCopyResolver.TaskWorktreeNotice, Limitations(structured));
    }

    [Fact]
    public void Delivery_check_na_worktree_le_a_revisao_dela_e_confere_o_frescor_na_worktree()
    {
        Review(_worktree);

        var fresh = Delivery(_worktree);
        Assert.Equal(Branch, fresh["review"]!["branch"]!.GetValue<string>());
        Assert.Equal("fresh", fresh["freshness"]!["state"]!.GetValue<string>());
        Assert.Contains(WorkingCopyResolver.TaskWorktreeNotice, Limitations(fresh));

        // Mudar a pasta original não torna a revisão da worktree velha; mudar a worktree torna.
        File.WriteAllText(Path.Combine(_h.Project.Root, "outra-coisa.txt"), "x\n");
        Assert.Equal("fresh", Delivery(_worktree)["freshness"]!["state"]!.GetValue<string>());
        File.WriteAllText(Path.Combine(_worktree, "src", "novo.ts"), "export const novo = 1;\n");
        Assert.Equal("stale", Delivery(_worktree)["freshness"]!["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Subpasta_do_repositorio_aponta_a_mesma_subpasta_da_worktree()
    {
        var sub = Path.Combine(_h.Project.Root, "servico");
        Directory.CreateDirectory(sub);
        File.WriteAllText(Path.Combine(sub, "a.txt"), "a\n");
        _lab.Commit(_h.Project.Root, "servico/a.txt", "a\n", "servico");
        _lab.Run(_h.Project.Root, "worktree", "add", "-b", "outra", Path.Combine(_lab.Folder, "ambiente2"));

        var copy = await new WorkingCopyResolver(new SystemProcessRunner()).ResolveAsync(sub, Path.Combine(_lab.Folder, "ambiente2"), CancellationToken.None);

        Assert.True(copy.IsTaskWorktree);
        Assert.Equal(Path.GetFullPath(Path.Combine(_lab.Folder, "ambiente2", "servico")), Path.GetFullPath(copy.Root), ignoreCase: OperatingSystem.IsWindows());
    }

    [Fact]
    public async Task Um_clone_do_mesmo_repositorio_nao_e_uma_worktree_dele()
    {
        var clone = Path.Combine(_lab.Folder, "clone");
        _lab.Run(_lab.Folder, "clone", "-q", _h.Project.Root, clone);

        await AssertFallsBack(clone);
    }

    [Fact]
    public async Task Um_repositorio_sem_relacao_nao_e_lido()
    {
        var other = Path.Combine(_lab.Folder, "outro");
        Directory.CreateDirectory(other);
        _lab.Run(other, "init", "-b", "main");
        _lab.Commit(other, "x.txt", "x\n", "x");

        await AssertFallsBack(other);
    }

    [Fact]
    public async Task Uma_copia_da_worktree_que_o_git_nao_registrou_nao_e_lida()
    {
        // A pasta carrega o arquivo .git da worktree (mesmo repositório), mas está noutro caminho: o git do projeto não a lista.
        var copy = Path.Combine(_lab.Folder, "copia-forjada");
        CopyDirectory(_worktree, copy);

        await AssertFallsBack(copy);
    }

    [Fact]
    public async Task Pasta_que_nao_existe_ou_sem_git_cai_na_pasta_autorizada()
    {
        await AssertFallsBack(Path.Combine(_lab.Folder, "nao-existe"));
        var plain = Path.Combine(_lab.Folder, "simples");
        Directory.CreateDirectory(plain);
        await AssertFallsBack(plain);
    }

    private async Task AssertFallsBack(string directory)
    {
        var copy = await new WorkingCopyResolver(new SystemProcessRunner()).ResolveAsync(_h.Project.Root, directory, CancellationToken.None);

        Assert.False(copy.IsTaskWorktree);
        Assert.Equal(_h.Project.Root, copy.Root);
        // E as ferramentas respondem do projeto autorizado, sem aviso de worktree.
        if (!Directory.Exists(directory)) return;
        var structured = GitChanges(directory);
        Assert.Equal("main", structured["repository"]!["branch"]!.GetValue<string>());
        Assert.DoesNotContain(WorkingCopyResolver.TaskWorktreeNotice, Limitations(structured));
        // Uma pasta que existe e não é do projeto: a resposta diz qual pasta foi lida, em vez de calar.
        Assert.Contains(_h.Project.Root, copy.OutsideNotice);
        Assert.Contains(Path.GetFullPath(directory), copy.OutsideNotice);
        Assert.Contains(copy.OutsideNotice, Limitations(structured));
    }

    private static void CopyDirectory(string from, string to)
    {
        foreach (var directory in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, directory)));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
    }
}
