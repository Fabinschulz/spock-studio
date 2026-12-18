using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O agente segue o roteiro do pedido: revisa antes do commit, commita, abre o PR e confere a entrega. O gate não pode ficar bloqueado por isso,
// e a revisão, chamada depois do commit, tem de ler o que foi commitado. Repositórios git de verdade, numa worktree do projeto.
public sealed class ReviewAfterCommitTests : IDisposable
{
    private const string Branch = "tarefa/app-2-prazo";
    private readonly IntegrationHarness _h = new();
    private readonly GitLab _lab = new();
    private readonly FileReviewStore _store;
    private readonly string _worktree;

    public ReviewAfterCommitTests()
    {
        _store = new FileReviewStore(_h.DataDir);
        var root = _h.Project.Root;
        _lab.Run(root, "init", "-b", "main");
        _lab.Run(root, "add", "-A");
        _lab.Run(root, "commit", "-q", "-m", "inicio");
        _worktree = Path.Combine(_lab.Folder, "ambiente");
        _lab.Run(root, "worktree", "add", "-b", Branch, _worktree);
    }

    public void Dispose()
    {
        _h.Dispose();
        _lab.Dispose();
    }

    private IReadOnlySet<string> Scope => McpScope.Of(_h.ProjectId);

    private JsonNode Call(McpServer server, string tool, JsonObject? arguments = null)
    {
        var result = McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments ?? new JsonObject() }))[^1]["result"]!.AsObject();
        Assert.True(result["isError"] is null || !result["isError"]!.GetValue<bool>(), result.ToJsonString());
        var structured = result["structuredContent"]!;
        McpContracts.AssertValid(tool, structured);
        return structured;
    }

    private JsonNode Review(string directory, JsonObject? arguments = null, Func<string, IReadOnlyList<string>>? taskBases = null) =>
        Call(new McpServer("1.2.3", new ReviewChangesTool(() => _h.Workspace,
            authorizer => new CodeReviewService(authorizer, new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory()), _store, new SystemClock(), new TestFilesFactory(), _h.Audit),
            directory, Scope, new WorkingCopyResolver(new SystemProcessRunner()), taskBases).Tools(), _h.Audit), ReviewChangesTool.Name, arguments);

    private JsonNode Delivery(string directory)
    {
        var git = new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory());
        return Call(new McpServer("1.2.3", new DeliveryCheckTool(() => _h.Workspace, _ => _h.Hub, _store,
            workspace => new ReviewDecisionService(workspace, _store, _h.Clock, _h.Audit), directory, Scope, _h.Audit, git.ReadWorkingTreeAsync, new TestFilesFactory(),
            new WorkingCopyResolver(new SystemProcessRunner()), git).Tools(), _h.Audit), DeliveryCheckTool.Name);
    }

    private static string Freshness(JsonNode delivery) => delivery["freshness"]!["state"]!.GetValue<string>();

    private static string Gate(JsonNode delivery, string id) =>
        delivery["evaluation"]!["gates"]!["results"]!.AsArray().Single(node => node!["id"]!.GetValue<string>() == id)!["status"]!.GetValue<string>();

    private static List<string> Limitations(JsonNode structured) => structured["limitations"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

    private void Write(string path, string content)
    {
        var full = Path.Combine(_worktree, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private void CommitAll(string message)
    {
        _lab.Run(_worktree, "add", "-A");
        _lab.Run(_worktree, "commit", "-q", "-m", message);
    }

    [Fact]
    public void Revisao_antes_do_commit_e_commit_identico_liberam_o_gate_de_frescor()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        Write("src/frete.ts", "export const frete = 10;\n");
        var review = Review(_worktree);
        Assert.Equal("approved", review["verdict"]!.GetValue<string>());
        Assert.Equal("fresh", Freshness(Delivery(_worktree)));

        // O roteiro do pedido: commit, e só então a entrega é conferida. O conteúdo é o mesmo, então a revisão vale.
        CommitAll("feat: prazo e frete");
        var delivery = Delivery(_worktree);

        Assert.Equal("fresh", Freshness(delivery));
        Assert.Contains("mesmo", delivery["freshness"]!["message"]!.GetValue<string>());
        Assert.Equal("passed", Gate(delivery, "DG-002"));
        Assert.Equal(["src/frete.ts", "src/prazo.ts"], Assert.Single(_store.List(_h.ProjectId)).Files.Select(file => file.Path).Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void Arquivo_novo_revisado_sem_rastreio_e_depois_commitado_continua_fresco()
    {
        Write("src/prazo.ts", "export const prazo = 3;\r\nexport const dias = 5;\r\n");
        Review(_worktree);
        _lab.Run(_worktree, "add", "-A");
        _lab.Run(_worktree, "commit", "-q", "-m", "feat: prazo");

        Assert.Equal("passed", Gate(Delivery(_worktree), "DG-002"));
    }

    [Fact]
    public void Mudanca_depois_da_revisao_bloqueia_mesmo_com_commit_e_diz_o_porque()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        Review(_worktree);

        // Mudança real depois da revisão, na própria linha que ela leu, e só então o commit.
        Write("src/prazo.ts", "export const prazo = 4;\n");
        CommitAll("feat: prazo");
        var committed = Delivery(_worktree);

        Assert.Equal("stale", Freshness(committed));
        Assert.Equal("blocked", Gate(committed, "DG-002"));
        Assert.Contains("mudou depois desta revisão", committed["freshness"]!["message"]!.GetValue<string>());

        // Revisar de novo (agora a pasta está limpa e a revisão lê a branch) renova o gate.
        Review(_worktree);
        Assert.Equal("passed", Gate(Delivery(_worktree), "DG-002"));
    }

    [Fact]
    public void Arquivo_a_mais_commitado_depois_da_revisao_tambem_bloqueia()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        Review(_worktree);
        Write("src/extra.ts", "export const extra = 1;\n");
        CommitAll("feat: prazo e algo a mais");

        Assert.Equal("blocked", Gate(Delivery(_worktree), "DG-002"));
    }

    [Fact]
    public void Arvore_limpa_com_commits_na_branch_revisa_o_diff_contra_a_base()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        CommitAll("feat: prazo");
        Write("src/segredo.ts", "export const token = \"" + "ghp_" + new string('w', 36) + "\";\n");
        CommitAll("feat: segredo");

        var structured = Review(_worktree);

        // Nada fora de commit: antes isto saía inconclusivo. Agora a revisão lê os dois commits e acha o segredo, no mesmo formato de sempre.
        Assert.Equal("rejected", structured["verdict"]!.GetValue<string>());
        Assert.Contains(structured["findings"]!.AsArray(), finding => finding!["ruleId"]!.GetValue<string>() == "QR-SEC-001" && finding["path"]!.GetValue<string>() == "src/segredo.ts");
        Assert.DoesNotContain("ghp_", structured.ToJsonString());
        Assert.Contains(Limitations(structured), text => text.Contains("revisados os commits da branch", StringComparison.Ordinal) && text.Contains("main", StringComparison.Ordinal));
        Assert.DoesNotContain(Limitations(structured), text => text.StartsWith("Revisão das alterações ainda não commitadas", StringComparison.Ordinal));

        var stored = Assert.Single(_store.List(_h.ProjectId));
        Assert.Equal(ReviewModes.Branch, stored.Mode);
        Assert.Equal("main", stored.Base);
        Assert.Equal(Branch, stored.Branch);
        Assert.Equal(["src/prazo.ts", "src/segredo.ts"], stored.Files.Select(file => file.Path).Order(StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void Revisao_da_branch_vale_na_entrega_ate_o_conteudo_ou_a_pasta_mudar()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        CommitAll("feat: prazo");
        Review(_worktree);

        var fresh = Delivery(_worktree);
        Assert.Equal("fresh", Freshness(fresh));
        Assert.Equal("passed", Gate(fresh, "DG-002"));

        // Alteração fora de commit depois da revisão da branch: ninguém a revisou.
        Write("src/novo.ts", "export const novo = 1;\n");
        var dirty = Delivery(_worktree);
        Assert.Equal("stale", Freshness(dirty));
        Assert.Contains("fora de commit", dirty["freshness"]!["message"]!.GetValue<string>());

        // Commitada, a branch ganhou conteúdo que a revisão não leu.
        CommitAll("feat: novo");
        var committed = Delivery(_worktree);
        Assert.Equal("stale", Freshness(committed));
        Assert.Equal("blocked", Gate(committed, "DG-002"));
        Assert.Contains("A branch mudou", committed["freshness"]!["message"]!.GetValue<string>());
    }

    [Fact]
    public void Commit_so_com_outra_mensagem_nao_torna_a_revisao_da_branch_velha()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        CommitAll("feat: prazo");
        Review(_worktree);

        _lab.Run(_worktree, "commit", "-q", "--amend", "-m", "feat: o prazo, com a mensagem melhor");

        Assert.Equal("fresh", Freshness(Delivery(_worktree)));
    }

    [Fact]
    public void Argumento_base_escolhe_contra_o_que_comparar_e_base_inexistente_nao_roda()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        CommitAll("feat: prazo");
        Write("src/frete.ts", "export const frete = 10;\n");
        CommitAll("feat: frete");
        var middle = _lab.Run(_worktree, "rev-parse", "HEAD~1");

        var review = Review(_worktree, new JsonObject { ["base"] = middle });
        Assert.Equal(["src/frete.ts"], Assert.Single(_store.List(_h.ProjectId)).Files.Select(file => file.Path).ToList());
        Assert.Contains(Limitations(review), text => text.Contains("(a informada)", StringComparison.Ordinal));

        var missing = Review(_worktree, new JsonObject { ["base"] = "nao-existe" });
        Assert.Equal("not_run", missing["verdict"]!.GetValue<string>());
        Assert.Equal("REVIEW_REF_NOT_FOUND", missing["error"]!.GetValue<string>());
    }

    [Fact]
    public void Base_registrada_no_ambiente_da_tarefa_vale_antes_das_padrao()
    {
        _lab.Run(_h.Project.Root, "branch", "release", "main");
        Write("src/prazo.ts", "export const prazo = 3;\n");
        CommitAll("feat: prazo");
        var calls = new List<string>();

        var review = Review(_worktree, taskBases: folder => { calls.Add(folder); return ["origin/inexistente", "release"]; });

        // A primeira que existe vale: origin/inexistente não existe neste repositório, release sim.
        Assert.Equal("release", Assert.Single(_store.List(_h.ProjectId)).Base);
        Assert.Single(calls);
        Assert.Contains(Limitations(review), text => text.Contains("release", StringComparison.Ordinal));
    }

    [Fact]
    public void Arvore_suja_continua_revisando_so_as_alteracoes_locais_e_ignora_a_base()
    {
        Write("src/prazo.ts", "export const prazo = 3;\n");
        CommitAll("feat: prazo");
        Write("src/frete.ts", "export const frete = 10;\n");

        var structured = Review(_worktree, new JsonObject { ["base"] = "main" });

        var stored = Assert.Single(_store.List(_h.ProjectId));
        Assert.Equal(ReviewModes.WorkingTree, stored.Mode);
        Assert.Equal(["src/frete.ts"], stored.Files.Select(file => file.Path).ToList());
        Assert.Contains(Limitations(structured), text => text.StartsWith("Revisão das alterações ainda não commitadas", StringComparison.Ordinal));
        Assert.Contains(Limitations(structured), text => text.Contains("não foi usada", StringComparison.Ordinal));
    }

    [Fact]
    public void Pasta_limpa_sem_nada_alem_da_base_continua_sem_revisao()
    {
        var structured = Review(_worktree);

        Assert.Equal("not_run", structured["verdict"]!.GetValue<string>());
        Assert.Equal(ReviewModes.WorkingTree, Assert.Single(_store.List(_h.ProjectId)).Mode);
        Assert.Contains(Limitations(structured), text => text.Contains("não há o que revisar", StringComparison.Ordinal));
    }

    [Fact]
    public void A_base_registrada_sai_do_environment_json_ao_lado_da_worktree_e_so_dai()
    {
        var data = Path.Combine(_lab.Folder, "dados");
        var environment = Path.Combine(data, "tasks", "prazo-abc123");
        var worktree = Path.Combine(environment, "worktree");
        Directory.CreateDirectory(Path.Combine(worktree, "servico"));
        File.WriteAllText(Path.Combine(environment, "environment.json"),
            JsonSerializer.Serialize(new TaskEnvironmentRecord("spock/feat/x", "origin/develop", DateTimeOffset.UnixEpoch, "p-1", "develop", "abc", "local", null),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.Equal(["origin/develop", "develop"], TaskEnvironmentService.BaseCandidatesOf(data, worktree));
        // Uma subpasta do projeto dentro da worktree acha o mesmo registro.
        Assert.Equal(["origin/develop", "develop"], TaskEnvironmentService.BaseCandidatesOf(data, Path.Combine(worktree, "servico")));
        // Outra pasta de dados, ou uma pasta que não é a worktree do ambiente, não leem registro nenhum.
        Assert.Empty(TaskEnvironmentService.BaseCandidatesOf(Path.Combine(_lab.Folder, "outra"), worktree));
        Assert.Empty(TaskEnvironmentService.BaseCandidatesOf(data, environment));
        Assert.Empty(TaskEnvironmentService.BaseCandidatesOf(data, _worktree));
    }

    [Fact]
    public void Base_registrada_de_uma_branch_que_ja_existia_nao_serve_de_base()
    {
        var data = Path.Combine(_lab.Folder, "dados");
        var environment = Path.Combine(data, "tasks", "retomada-def456");
        var worktree = Path.Combine(environment, "worktree");
        Directory.CreateDirectory(worktree);
        File.WriteAllText(Path.Combine(environment, "environment.json"),
            JsonSerializer.Serialize(new TaskEnvironmentRecord("spock/x", "refs/heads/spock/x", DateTimeOffset.UnixEpoch, "p-1", "main", "abc", "local", null),
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));

        Assert.Equal(["origin/main", "main"], TaskEnvironmentService.BaseCandidatesOf(data, worktree));
    }
}
