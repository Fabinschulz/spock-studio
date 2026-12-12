using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// D1: a IDE lê o que mudou no git do projeto. Só comandos de leitura, só na pasta autorizada, sem conteúdo de arquivo nem e-mail de autor.
// Os repositórios são git de verdade: o que está sendo conferido é a leitura do git, não um dublê dele.
public sealed class GitChangesTests : IDisposable
{
    private const string Secret = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";
    private readonly TempProject _project = new();
    private readonly List<TempProject> _others = [];
    private readonly MemoryAudit _audit = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;

    public GitChangesTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose()
    {
        _project.Dispose();
        foreach (var other in _others) other.Dispose();
    }

    private TempProject Other()
    {
        var other = new TempProject();
        _others.Add(other);
        return other;
    }

    private McpServer Server(string? root = null, string? projectId = null) => new("1.2.3",
        new GitChangesTool(() => _workspace, new SystemProcessRunner(), root ?? _project.Root, McpScope.Of(projectId ?? _projectId), _audit).Tools(), _audit);

    private JsonObject Call(string? @base = null, string? project = null, McpServer? server = null)
    {
        var arguments = new JsonObject();
        if (@base is not null) arguments["base"] = @base;
        if (project is not null) arguments["project"] = project;
        return McpWire.Exchange(server ?? Server(), McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = GitChangesTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
    }

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static string ErrorCode(JsonObject result) => result["_meta"]![McpDispatcher.ErrorCodeMeta]!.GetValue<string>();

    private static JsonNode Structured(JsonObject result)
    {
        var structured = result["structuredContent"]!;
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", "spock_git_changes.output.schema.json"), structured), structured.ToJsonString());
        return structured;
    }

    private JsonNode Read(string? @base = null) => Structured(Call(@base));

    private void Init()
    {
        _project.Git("init", "-b", "main");
        _project.Write("README.md", "oi\n");
        Commit("base");
    }

    private void Commit(string message, string? author = null, TempProject? project = null)
    {
        var target = project ?? _project;
        // Sem aviso de fim de linha e sem eco dos arquivos: TempProject.Git só lê a saída depois de o git terminar, e o cano do Windows
        // é pequeno, então um commit grande travaria esperando alguém ler.
        target.Git("-c", "core.autocrlf=false", "add", "-A");
        var arguments = new List<string> { "-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "commit", "-q", "--allow-empty", "-m", message };
        if (author is not null) arguments.Add("--author=" + author);
        target.Git([.. arguments]);
    }

    // Commits vazios de verdade, todos por um único git fast-import: um a um seriam dois processos por commit, e é o custo de subir
    // processo (não o git) que alongava o teste de 25 commits com a máquina carregada.
    private void EmptyCommits(string branch, int count, string subject)
    {
        var script = new StringBuilder();
        var start = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        for (var i = 1; i <= count; i++)
        {
            var message = $"{subject} {i:00}";
            script.Append($"commit refs/heads/{branch}\ncommitter teste <teste@example.com> {start + i} +0000\ndata {message.Length}\n{message}\n");
            if (i == 1) script.Append($"from refs/heads/{branch}^0\n");
            script.Append('\n');
        }

        var psi = new ProcessStartInfo("git")
        {
            WorkingDirectory = _project.Root, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false,
            StandardInputEncoding = new UTF8Encoding(false)
        };
        psi.ArgumentList.Add("fast-import");
        psi.ArgumentList.Add("--quiet");
        using var process = Process.Start(psi)!;
        var drained = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        process.StandardInput.Write(script.ToString());
        process.StandardInput.Close();
        process.WaitForExit();
        drained.GetAwaiter().GetResult();
        Assert.Equal(0, process.ExitCode);
    }

    private static List<string> Paths(JsonNode list) => list.AsArray().Select(node => node!["path"]!.GetValue<string>()).ToList();

    private static JsonNode FileNamed(JsonNode list, string path) => list.AsArray().First(node => node!["path"]!.GetValue<string>() == path)!;

    private static string Folder(TempProject project) => Fingerprint(project.Root);

    // Tudo dentro de .git, inclusive o índice: se o git o atualizar por causa da leitura, o resultado muda.
    private static string GitDirectory(TempProject project) => Fingerprint(Path.Combine(project.Root, ".git"));

    // O git dispara `maintenance run --auto` em segundo plano depois dos comandos que gravam, e ele cria `objects/maintenance.lock` por
    // alguns instantes. Uma trava existe só enquanto o trabalho dura, então não é estado e não entra na impressão; e um arquivo que
    // some entre listar e ler também não. Sem isso o teste falha de vez em quando sem que a ferramenta tenha escrito nada.
    private static string Fingerprint(string root) =>
        string.Join('\n', Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Where(file => !file.EndsWith(".lock", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(file => (Path: Path.GetRelativePath(root, file), Hash: TryHash(file)))
            .Where(entry => entry.Hash is not null)
            .Select(entry => entry.Path + "=" + entry.Hash));

    private static string? TryHash(string file)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }

    // Pasta sem git e repositório sem commit

    [Fact]
    public void Pasta_sem_git_responde_claro_e_sem_erro()
    {
        _project.Write("src/App.cs", "class App {}");

        var result = Call();
        var structured = Structured(result);

        Assert.False(result["isError"]!.GetValue<bool>());
        Assert.Equal("not-repository", structured["repository"]!["state"]!.GetValue<string>());
        Assert.Contains("não é um repositório git", structured["repository"]!["reason"]!.GetValue<string>());
        Assert.Null(structured["tree"]);
        Assert.Null(structured["base"]);
        Assert.Empty(structured["commits"]!.AsArray());
        Assert.Empty(structured["workingFiles"]!.AsArray());
        Assert.Contains("Sem repositório git", TextOf(result));
    }

    [Fact]
    public void Repositorio_recem_criado_sem_commit_mostra_o_que_esta_no_indice_e_o_que_e_novo()
    {
        _project.Git("init", "-b", "main");
        _project.Write("staged.txt", "a\n");
        _project.Git("add", "staged.txt");
        _project.Write("novo.txt", "b\n");

        var structured = Read();

        Assert.Equal("repository", structured["repository"]!["state"]!.GetValue<string>());
        Assert.Equal("main", structured["repository"]!["branch"]!.GetValue<string>());
        Assert.Null(structured["repository"]!["head"]);
        Assert.Equal("none", structured["base"]!["source"]!.GetValue<string>());
        Assert.Contains("nenhum commit", structured["base"]!["reason"]!.GetValue<string>());
        Assert.Equal((1, 0, 1, 0), (structured["tree"]!["staged"]!.GetValue<int>(), structured["tree"]!["modified"]!.GetValue<int>(),
            structured["tree"]!["untracked"]!.GetValue<int>(), structured["tree"]!["conflicted"]!.GetValue<int>()));
        var staged = FileNamed(structured["workingFiles"]!, "staged.txt");
        Assert.Equal(("added", 1, true), (staged["status"]!.GetValue<string>(), staged["added"]!.GetValue<int>(), staged["staged"]!.GetValue<bool>()));
        Assert.Equal("untracked", FileNamed(structured["workingFiles"]!, "novo.txt")["status"]!.GetValue<string>());
        Assert.Empty(structured["commits"]!.AsArray());
    }

    [Fact]
    public void HEAD_destacado_nao_tem_branch()
    {
        Init();
        _project.Git("checkout", "--detach");

        var structured = Read();

        Assert.True(structured["repository"]!["detached"]!.GetValue<bool>());
        Assert.Null(structured["repository"]!["branch"]);
        Assert.Equal(40, structured["repository"]!["head"]!["full"]!.GetValue<string>().Length);
        Assert.Equal(10, structured["repository"]!["head"]!["short"]!.GetValue<string>().Length);
    }

    // Branch, base e commits

    [Fact]
    public void Branch_com_commits_a_frente_usa_main_como_base_e_lista_commits_e_arquivos()
    {
        Init();
        _project.Git("checkout", "-b", "feat/frete");
        _project.Write("src/Frete.cs", "a\nb\nc\n");
        Commit("feat: calcula o frete");
        _project.Write("README.md", "oi\ntchau\n");
        Commit("docs: atualiza o readme");

        var structured = Read();

        Assert.Equal("feat/frete", structured["repository"]!["branch"]!.GetValue<string>());
        Assert.Null(structured["repository"]!["upstream"]);
        Assert.Equal(("default-branch", "main"), (structured["base"]!["source"]!.GetValue<string>(), structured["base"]!["ref"]!.GetValue<string>()));
        Assert.Equal((2, 0), (structured["base"]!["ahead"]!.GetValue<int>(), structured["base"]!["behind"]!.GetValue<int>()));
        Assert.Equal(["docs: atualiza o readme", "feat: calcula o frete"], structured["commits"]!.AsArray().Select(node => node!["subject"]!.GetValue<string>()));
        Assert.All(structured["commits"]!.AsArray(), node => Assert.Equal(10, node!["hash"]!.GetValue<string>().Length));
        Assert.Equal(2, structured["totals"]!["commits"]!.GetValue<int>());
        var frete = FileNamed(structured["branchFiles"]!, "src/Frete.cs");
        Assert.Equal(("added", 3, 0), (frete["status"]!.GetValue<string>(), frete["added"]!.GetValue<int>(), frete["removed"]!.GetValue<int>()));
        var readme = FileNamed(structured["branchFiles"]!, "README.md");
        Assert.Equal(("modified", 1, 0), (readme["status"]!.GetValue<string>(), readme["added"]!.GetValue<int>(), readme["removed"]!.GetValue<int>()));
        Assert.Empty(structured["workingFiles"]!.AsArray());
        Assert.True(structured["tree"]!["clean"]!.GetValue<bool>());
    }

    [Fact]
    public void Base_informada_vale_sobre_a_padrao()
    {
        Init();
        _project.Write("a.txt", "1\n");
        Commit("segundo");
        _project.Write("b.txt", "2\n");
        Commit("terceiro");

        var structured = Read("HEAD~1");

        Assert.Equal(("argument", "HEAD~1"), (structured["base"]!["source"]!.GetValue<string>(), structured["base"]!["ref"]!.GetValue<string>()));
        Assert.Equal(1, structured["totals"]!["commits"]!.GetValue<int>());
        Assert.Equal(["b.txt"], Paths(structured["branchFiles"]!));
    }

    [Fact]
    public void Upstream_vira_a_base_e_traz_adiantado_e_atrasado()
    {
        Init();
        var remote = Other();
        remote.Git("init", "--bare", "-b", "main");
        _project.Git("remote", "add", "origin", remote.Root);
        _project.Git("push", "-u", "origin", "main");
        _project.Write("local.txt", "x\n");
        Commit("local: um commit a mais");

        var colleague = Other();
        colleague.Git("clone", remote.Root, "w");
        colleague.Write("w/colega.txt", "y\n");
        colleague.Git("-C", "w", "add", "-A");
        colleague.Git("-C", "w", "-c", "commit.gpgsign=false", "commit", "-m", "colega: um commit no servidor");
        colleague.Git("-C", "w", "push");
        _project.Git("fetch", "origin");

        var structured = Read();

        Assert.Equal("origin/main", structured["repository"]!["upstream"]!["name"]!.GetValue<string>());
        Assert.Equal((1, 1), (structured["repository"]!["upstream"]!["ahead"]!.GetValue<int>(), structured["repository"]!["upstream"]!["behind"]!.GetValue<int>()));
        Assert.Equal("upstream", structured["base"]!["source"]!.GetValue<string>());
        Assert.Equal((1, 1), (structured["base"]!["ahead"]!.GetValue<int>(), structured["base"]!["behind"]!.GetValue<int>()));
        Assert.Equal(["local.txt"], Paths(structured["branchFiles"]!));
        Assert.Contains(structured["limitations"]!.AsArray(), node => node!.GetValue<string>().Contains("informe 'base'"));
    }

    // Árvore de trabalho

    [Fact]
    public void Arvore_conta_staged_modificado_e_nao_rastreado_por_arquivo()
    {
        Init();
        _project.Write("a.txt", "1\n");
        _project.Write("b.txt", "1\n");
        _project.Write("c.txt", "1\n");
        Commit("tres arquivos");
        _project.Write("a.txt", "1\n2\n");
        _project.Write("b.txt", "1\n2\n3\n");
        _project.Git("add", "b.txt");
        _project.Write("c.txt", "1\n2\n");
        _project.Git("add", "c.txt");
        _project.Write("c.txt", "1\n2\n3\n4\n");
        _project.Write("novo.txt", "z\n");

        var structured = Read();
        var tree = structured["tree"]!;

        // c.txt está nos dois lados (índice e pasta) e conta nos dois.
        Assert.Equal((2, 2, 1, 0, false), (tree["staged"]!.GetValue<int>(), tree["modified"]!.GetValue<int>(), tree["untracked"]!.GetValue<int>(),
            tree["conflicted"]!.GetValue<int>(), tree["clean"]!.GetValue<bool>()));
        var work = structured["workingFiles"]!;
        Assert.Equal((false, true), (FileNamed(work, "a.txt")["staged"]!.GetValue<bool>(), FileNamed(work, "a.txt")["unstaged"]!.GetValue<bool>()));
        Assert.Equal((true, false), (FileNamed(work, "b.txt")["staged"]!.GetValue<bool>(), FileNamed(work, "b.txt")["unstaged"]!.GetValue<bool>()));
        Assert.Equal((true, true), (FileNamed(work, "c.txt")["staged"]!.GetValue<bool>(), FileNamed(work, "c.txt")["unstaged"]!.GetValue<bool>()));
        // Contra o HEAD, somando índice e pasta: c.txt ganhou 3 linhas.
        Assert.Equal(3, FileNamed(work, "c.txt")["added"]!.GetValue<int>());
        Assert.Null(FileNamed(work, "novo.txt")["added"]);
        Assert.Equal(4, structured["totals"]!["workingFiles"]!.GetValue<int>());
    }

    [Fact]
    public void Conflito_de_merge_aparece_como_conflicted_sem_contagem_de_linhas()
    {
        Init();
        _project.Write("f.txt", "base\n");
        Commit("f");
        _project.Git("checkout", "-b", "feat");
        _project.Write("f.txt", "feat\n");
        Commit("feat muda f");
        _project.Git("checkout", "main");
        _project.Write("f.txt", "main\n");
        Commit("main muda f");
        _project.Git("merge", "feat");

        var structured = Read();

        Assert.Equal(1, structured["tree"]!["conflicted"]!.GetValue<int>());
        var file = FileNamed(structured["workingFiles"]!, "f.txt");
        Assert.Equal("conflicted", file["status"]!.GetValue<string>());
        Assert.Null(file["added"]);
        Assert.Null(file["removed"]);
    }

    [Fact]
    public void Arquivo_renomeado_traz_o_caminho_antigo_na_pasta_de_trabalho_e_na_branch()
    {
        Init();
        _project.Write("antigo.txt", "um\ndois\ntres\nquatro\n");
        Commit("antigo");
        _project.Git("checkout", "-b", "feat");
        _project.Git("mv", "antigo.txt", "novo.txt");
        Commit("renomeia");
        _project.Git("mv", "novo.txt", "outro.txt");

        var structured = Read();

        var onBranch = FileNamed(structured["branchFiles"]!, "novo.txt");
        Assert.Equal(("renamed", "antigo.txt"), (onBranch["status"]!.GetValue<string>(), onBranch["oldPath"]!.GetValue<string>()));
        var onTree = FileNamed(structured["workingFiles"]!, "outro.txt");
        Assert.Equal(("renamed", "novo.txt"), (onTree["status"]!.GetValue<string>(), onTree["oldPath"]!.GetValue<string>()));
    }

    [Fact]
    public void Binario_gerado_e_de_terceiros_sao_classificados()
    {
        Init();
        _project.Git("checkout", "-b", "feat");
        _project.Write("src/App.cs", "class App {}\n");
        _project.Write("src/Api.g.cs", "// gerado\n");
        _project.Write("package-lock.json", "{}\n");
        _project.Write("node_modules/x/index.js", "module.exports = 1;\n");
        File.WriteAllBytes(Path.Combine(_project.Root, "logo.png"), [0x89, 0x50, 0x4e, 0x47, 0, 0, 0, 1, 2, 3]);
        Commit("mistura");

        var files = Read()["branchFiles"]!;

        Assert.Null(FileNamed(files, "src/App.cs")["classification"]);
        Assert.Equal("generated", FileNamed(files, "src/Api.g.cs")["classification"]!.GetValue<string>());
        Assert.Equal("generated", FileNamed(files, "package-lock.json")["classification"]!.GetValue<string>());
        Assert.Equal("third-party", FileNamed(files, "node_modules/x/index.js")["classification"]!.GetValue<string>());
        var binary = FileNamed(files, "logo.png");
        Assert.Equal("binary", binary["classification"]!.GetValue<string>());
        Assert.Null(binary["added"]);
        Assert.Null(binary["removed"]);
    }

    // Base recusada

    [Theory]
    [InlineData("--upload-pack=touch pwned")]
    [InlineData("-x")]
    [InlineData("--output=pwned.txt")]
    [InlineData("main; touch pwned")]
    [InlineData("$(touch pwned)")]
    public void Base_com_cara_de_opcao_ou_comando_e_recusada_antes_de_rodar_o_git(string value)
    {
        Init();

        var result = Call(value);

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Equal("INVALID_ARGUMENT", ErrorCode(result));
        Assert.Null(result["structuredContent"]);
        Assert.False(_project.Exists("pwned"));
        Assert.False(_project.Exists("pwned.txt"));
    }

    [Fact]
    public void Base_inexistente_e_recusada_com_codigo_proprio()
    {
        Init();

        var result = Call("nao-existe");

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Equal("ITEM_NOT_FOUND", ErrorCode(result));
    }

    // Worktrees

    [Fact]
    public void Worktree_extra_aparece_com_caminho_relativo_dentro_do_projeto_e_so_o_nome_fora()
    {
        Init();
        var outside = Other();
        _project.Git("worktree", "add", Path.Combine(outside.Root, "fora"), "-b", "outra");
        _project.Git("worktree", "add", Path.Combine(_project.Root, "dentro"), "-b", "dentro-branch");
        _project.Git("worktree", "lock", Path.Combine(outside.Root, "fora"));

        var worktrees = Read()["worktrees"]!.AsArray();

        Assert.Equal(3, worktrees.Count);
        Assert.Equal([".", "dentro", "fora"], worktrees.Select(node => node!["path"]!.GetValue<string>()).Order(StringComparer.Ordinal));
        var fora = worktrees.First(node => node!["path"]!.GetValue<string>() == "fora")!;
        Assert.Equal(("outra", true), (fora["branch"]!.GetValue<string>(), fora["locked"]!.GetValue<bool>()));
        Assert.DoesNotContain(outside.Root, worktrees.ToJsonString());
        Assert.Equal("main", worktrees.First(node => node!["path"]!.GetValue<string>() == ".")!["branch"]!.GetValue<string>());
    }

    // Limites

    [Fact]
    public void Mais_de_200_arquivos_cortam_a_lista_mas_o_total_e_real()
    {
        Init();
        _project.Git("checkout", "-b", "feat");
        for (var i = 0; i < 210; i++) _project.Write($"lote/a{i:000}.txt", $"{i}\n");
        Commit("lote grande");
        for (var i = 0; i < 205; i++) _project.Write($"novos/n{i:000}.txt", $"{i}\n");

        var structured = Read();

        Assert.Equal(200, structured["branchFiles"]!.AsArray().Count);
        Assert.Equal(210, structured["totals"]!["branchFiles"]!.GetValue<int>());
        Assert.Equal(200, structured["workingFiles"]!.AsArray().Count);
        Assert.Equal(205, structured["totals"]!["workingFiles"]!.GetValue<int>());
        Assert.Equal(205, structured["tree"]!["untracked"]!.GetValue<int>());
        Assert.Contains(structured["limitations"]!.AsArray(), node => node!.GetValue<string>().Contains("210 arquivos"));
    }

    [Fact]
    public void Mais_de_20_commits_cortam_a_lista_mas_o_total_e_real()
    {
        Init();
        _project.Git("checkout", "-b", "feat");
        EmptyCommits("feat", 25, "commit");

        var structured = Read();

        Assert.Equal(20, structured["commits"]!.AsArray().Count);
        Assert.Equal(25, structured["totals"]!["commits"]!.GetValue<int>());
        Assert.Equal("commit 25", structured["commits"]![0]!["subject"]!.GetValue<string>());
        Assert.Equal("commit 06", structured["commits"]![19]!["subject"]!.GetValue<string>());
    }

    // O que sai nos commits

    [Fact]
    public void Segredo_no_assunto_do_commit_sai_redigido_e_assunto_longo_e_cortado()
    {
        Init();
        _project.Git("checkout", "-b", "feat");
        _project.Write("a.txt", "1\n");
        Commit($"chore: troca a chave {Secret} do ambiente");
        _project.Write("b.txt", "1\n");
        Commit(string.Join(' ', Enumerable.Repeat("palavra", 50)));

        var result = Call();
        var structured = Structured(result);

        Assert.DoesNotContain(Secret, structured.ToJsonString());
        Assert.DoesNotContain(Secret, TextOf(result));
        var subjects = structured["commits"]!.AsArray().Select(node => node!["subject"]!.GetValue<string>()).ToList();
        Assert.True(subjects[0].Length <= 200 && subjects[0].EndsWith('…'), subjects[0]);
        Assert.Equal(200, subjects[0].Length);
        Assert.Contains("possível segredo", subjects[1]);
    }

    [Fact]
    public void Autor_vai_so_com_o_nome_sem_o_email()
    {
        Init();
        _project.Git("checkout", "-b", "feat");
        _project.Write("a.txt", "1\n");
        Commit("feat: algo", author: "Maria Silva <maria.silva@empresa.example>");

        var result = Call();
        var structured = Structured(result);

        Assert.Equal("Maria Silva", structured["commits"]![0]!["author"]!.GetValue<string>());
        Assert.DoesNotContain("maria.silva", structured.ToJsonString());
        Assert.DoesNotContain("empresa.example", TextOf(result));
        Assert.DoesNotContain("example.com", structured.ToJsonString());
    }

    // Escopo, contrato, auditoria e só leitura

    [Fact]
    public void Projeto_de_outra_pasta_fora_do_escopo_nao_e_lido()
    {
        Init();
        var other = Other();
        other.Git("init", "-b", "main");
        var otherId = _workspace.Authorize(other.Root).Project!.ProjectId;

        var result = Call(project: otherId);

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Equal("PROJECT_NOT_FOUND", ErrorCode(result));
        Assert.Null(result["structuredContent"]);
        Assert.DoesNotContain(other.Root, TextOf(result));
    }

    [Fact]
    public void Projeto_numa_subpasta_do_repositorio_conta_so_o_que_esta_dentro_dela()
    {
        var repo = Other();
        repo.Git("init", "-b", "main");
        repo.Write("backend/a.cs", "1\n");
        repo.Write("frontend/b.ts", "1\n");
        Commit("base", project: repo);
        repo.Write("backend/a.cs", "1\n2\n");
        repo.Write("frontend/b.ts", "1\n2\n");
        repo.Write("frontend/novo.ts", "x\n");
        var backend = Path.Combine(repo.Root, "backend");
        var backendId = _workspace.Authorize(backend).Project!.ProjectId;

        var result = Call(server: Server(backend, backendId));
        var structured = Structured(result);

        Assert.Equal(["a.cs"], Paths(structured["workingFiles"]!));
        Assert.Equal((0, 1, 0), (structured["tree"]!["staged"]!.GetValue<int>(), structured["tree"]!["modified"]!.GetValue<int>(), structured["tree"]!["untracked"]!.GetValue<int>()));
        Assert.Contains("subpasta do repositório", TextOf(result));
    }

    [Fact]
    public void O_schema_de_saida_e_o_do_contrato()
    {
        var schema = GitChangesTool.OutputSchema();
        schema.Insert(0, "$schema", "https://json-schema.org/draft/2020-12/schema");
        schema.Insert(1, "$id", "https://mariliz.dev/schemas/mcp/spock_git_changes.output.schema.json");
        var pretty = schema.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping })
            .ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("schemas", "mcp", "spock_git_changes.output.schema.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "spock_git_changes: o schema de saída mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1.");
    }

    [Fact]
    public void A_ferramenta_esta_no_catalogo_fixo_como_somente_leitura()
    {
        Assert.Contains(GitChangesTool.Name, McpCatalog.Fixed.Select(info => info.Name));
        Assert.True(GitChangesTool.Info.ReadOnly);
        Assert.NotNull(GitChangesTool.Info.OutputSchema);
    }

    [Fact]
    public void A_leitura_deixa_rastro_sem_caminho_nem_assunto_nem_conteudo()
    {
        Init();
        _project.Git("checkout", "-b", "feat");
        _project.Write("src/segredo-de-negocio.cs", "class X {}\n");
        Commit("feat: assunto reservado do cliente");

        Call();

        var detail = _audit.Entries.Last(entry => entry.Action == "ide.context_read").Detail;
        Assert.Contains(GitChangesTool.Name, detail);
        Assert.Contains("claude-code", detail);
        Assert.DoesNotContain("segredo-de-negocio", detail);
        Assert.DoesNotContain("reservado", detail);
        Assert.Empty(JsonNode.Parse(detail)!["paths"]!.AsArray());
    }

    [Fact]
    public void A_ferramenta_nao_grava_nada_nem_no_projeto_nem_no_git()
    {
        Init();
        var remote = Other();
        remote.Git("init", "--bare", "-b", "main");
        _project.Git("remote", "add", "origin", remote.Root);
        _project.Git("push", "-u", "origin", "main");
        _project.Git("checkout", "-b", "feat");
        _project.Write("a.txt", "1\n");
        Commit("a");
        _project.Write("a.txt", "1\n2\n");
        _project.Write("novo.txt", "z\n");
        // Só o horário muda: o git comum aproveitaria a leitura para renovar o índice, e é isso que não pode acontecer.
        File.SetLastWriteTimeUtc(Path.Combine(_project.Root, "README.md"), DateTime.UtcNow.AddDays(-3));
        var folderBefore = Folder(_project);
        var gitBefore = GitDirectory(_project);

        var structured = Read();
        Read("main");

        Assert.Equal(2, structured["totals"]!["workingFiles"]!.GetValue<int>());
        Assert.Equal(folderBefore, Folder(_project));
        Assert.Equal(gitBefore, GitDirectory(_project));
    }
}
