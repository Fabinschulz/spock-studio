using Mariliz.Application.Engineering;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// PB-4: o histórico do git que entra no índice. O git é o de verdade; o índice é o dublê em memória, com a regra de escopos do Python.
public class ProjectHistoryTests
{
    private const string Secret = "ghp_abcdefghijklmnopqrstuvwxyz0123456789";
    private static readonly GitHistoryReader Reader = new(new SystemProcessRunner());

    private static TempProject Repository()
    {
        var project = new TempProject();
        project.Write("README.md", "# Loja\n");
        project.Write("src/Frete.cs", "public class Frete { }\n");
        project.Git("init", "-q", "-b", "main");
        project.Git("config", "core.autocrlf", "false");
        Commit(project, "Cria a loja");
        return project;
    }

    private static void Commit(TempProject project, params string[] messages)
    {
        project.Git("add", "-A");
        project.Git(["-c", "user.name=Fulano de Tal", "-c", "user.email=fulano@example.com", "-c", "commit.gpgsign=false", "commit", "-q",
            .. messages.SelectMany(message => new[] { "-m", message })]);
    }

    private static GitHistory? Read(TempProject project, string? after = null) =>
        Reader.ReadAsync(project.Root, project.GitOutput("rev-parse", "HEAD"), after, CancellationToken.None).GetAwaiter().GetResult();

    [ToolFact("git")]
    public void Le_assunto_corpo_data_e_arquivos_do_mais_novo_ao_mais_antigo_sem_merges()
    {
        using var project = Repository();
        project.Write("src/Frete.cs", "public class Frete { int A; }\n");
        project.Write("docs/frete.md", "Frete.\n");
        Commit(project, "Cobra o frete por região", "O checkout cobrava o valor errado.");
        project.Git("checkout", "-q", "-b", "lateral");
        project.Write("src/Prazo.cs", "public class Prazo { }\n");
        Commit(project, "Cria o prazo");
        project.Git("checkout", "-q", "main");
        project.Git("-c", "user.name=Fulano", "-c", "user.email=f@example.com", "merge", "--no-ff", "-q", "-m", "Merge lateral", "lateral");

        var history = Read(project)!;

        Assert.True(history.Complete);
        // Commits do mesmo segundo não têm ordem entre si; o que importa é que o merge não entra e o mais antigo vem por último.
        Assert.Equal(["Cobra o frete por região", "Cria a loja", "Cria o prazo"], history.Commits.Select(commit => commit.Subject).Order(StringComparer.Ordinal));
        Assert.Equal("Cria a loja", history.Commits[^1].Subject);
        var frete = history.Commits.Single(commit => commit.Subject == "Cobra o frete por região");
        Assert.Equal("O checkout cobrava o valor errado.", frete.Body.Trim());
        Assert.Equal(["docs/frete.md", "src/Frete.cs"], frete.Files.Order(StringComparer.Ordinal));
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$", frete.Date);
        Assert.DoesNotContain(history.Commits, commit => commit.Subject.StartsWith("Merge", StringComparison.Ordinal));
    }

    [ToolFact("git")]
    public void Com_o_ultimo_commit_lido_traz_so_o_que_veio_depois()
    {
        using var project = Repository();
        var read = project.GitOutput("rev-parse", "HEAD");
        project.Write("src/Frete.cs", "public class Frete { int A; }\n");
        Commit(project, "Muda o frete");

        var history = Read(project, read)!;

        Assert.Equal(["Muda o frete"], history.Commits.Select(commit => commit.Subject));
        Assert.Empty(Read(project, project.GitOutput("rev-parse", "HEAD"))!.Commits);
    }

    [ToolFact("git")]
    public void Ancestral_e_reconhecido_e_commit_reescrito_nao()
    {
        using var project = Repository();
        var first = project.GitOutput("rev-parse", "HEAD");
        project.Write("src/Frete.cs", "public class Frete { int A; }\n");
        Commit(project, "Muda o frete");
        var second = project.GitOutput("rev-parse", "HEAD");

        Assert.True(Reader.IsAncestorAsync(project.Root, first, second, CancellationToken.None).GetAwaiter().GetResult());
        Assert.False(Reader.IsAncestorAsync(project.Root, second, first, CancellationToken.None).GetAwaiter().GetResult());
        Assert.Null(Reader.IsAncestorAsync(project.Root, new string('a', 40), second, CancellationToken.None).GetAwaiter().GetResult());
        Assert.Null(Reader.IsAncestorAsync(project.Root, "--all", second, CancellationToken.None).GetAwaiter().GetResult());
    }

    [Fact]
    public void Documento_nao_leva_autor_nem_trailer_nem_e_mail_e_o_titulo_do_corpo_nao_vira_secao()
    {
        var commit = new GitCommit(new string('a', 40), "2026-12-04T10:00:00Z", "Cobra o frete (APP-1) fulano@example.com",
            "# Motivo\nO checkout errava.\nSigned-off-by: Fulano de Tal <fulano@example.com>\nCo-authored-by: Beltrano <beltrano@example.com>\nContato: ciclano@example.com",
            ["src/Frete.cs"], 1);

        var document = ActivityDocuments.Render(commit);

        Assert.Equal("@activity/" + new string('a', 40) + ".md", document.Path);
        Assert.StartsWith("# Commit aaaaaaaaaa: Cobra o frete (APP-1)\nData: 2026-12-04T10:00:00Z\n> # Motivo\n> O checkout errava.\n> Contato:\n", document.Text);
        foreach (var personal in new[] { "Fulano", "Beltrano", "Ciclano", "example.com", "Signed-off", "Co-authored" })
            Assert.DoesNotContain(personal, document.Text, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(["src/Frete.cs"], document.Touches);
    }

    [Fact]
    public void Mensagem_com_segredo_perde_o_texto_e_mantem_o_dia_e_os_arquivos()
    {
        var commit = new GitCommit(new string('b', 40), "2026-12-04T10:00:00Z", $"Usa a chave {Secret}", "Detalhe.", ["src/Frete.cs"], 1);

        var document = ActivityDocuments.Render(commit);

        Assert.DoesNotContain(Secret, document.Text);
        Assert.Contains(ActivityDocuments.Withheld, document.Text);
        Assert.Contains("Data: 2026-12-04T10:00:00Z", document.Text);
        Assert.Equal(["src/Frete.cs"], document.Touches);
    }

    [Fact]
    public void Arquivo_de_chave_e_limite_de_arquivos_listados()
    {
        var files = new List<string> { ".env", "certs/server.pem", "id_rsa", "bin/app.dll" };
        files.AddRange(Enumerable.Range(0, 150).Select(n => $"src/f{n:000}.cs"));

        var document = ActivityDocuments.Render(new GitCommit(new string('c', 40), "2026-12-04T10:00:00Z", "Muita coisa", "", files, files.Count));

        Assert.Equal(ActivityDocuments.MaxFiles, document.Touches.Count);
        Assert.All(document.Touches, file => Assert.StartsWith("src/f", file));
        Assert.Contains($"Arquivos tocados ({files.Count}, {ActivityDocuments.MaxFiles} listados)", document.Text);
    }

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = Repository();
        public FakeKnowledgeIndex Index { get; }
        public string ProjectId { get; }
        public KnowledgeRefreshService Service { get; }

        public Setup()
        {
            Index = new FakeKnowledgeIndex(Project.DataDir);
            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            Service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), Index, Index, store, Project.DataDir,
                new FakeClock { UtcNow = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero) }, store, new GitTrackedReader(new SystemProcessRunner()), Reader);
        }

        public KnowledgeRefresh Refresh()
        {
            Index.Requests.Clear();
            return Service.RefreshAsync(ProjectId, CancellationToken.None).GetAwaiter().GetResult();
        }

        public List<string> ActivitySent => Index.Requests.Where(request => request["scope"]?.GetValue<string>() == "activity")
            .SelectMany(request => request["sources"]!.AsArray()).Select(source => source!["path"]!.GetValue<string>()).ToList();

        public List<string> ActivityDocuments => Index.Documents.Keys.Where(path => path.StartsWith("@activity/", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();

        public void Dispose() => Project.Dispose();
    }

    [ToolFact("git")]
    public void A_primeira_atualizacao_manda_os_commits_por_escopo_proprio_e_a_segunda_so_o_novo()
    {
        using var s = new Setup();

        s.Refresh();
        Assert.Single(s.ActivitySent);
        Assert.Single(s.ActivityDocuments);

        // Nada mudou: o git não é nem perguntado por commit, e o índice não recebe commit.
        s.Refresh();
        Assert.Empty(s.ActivitySent);

        s.Project.Write("src/Frete.cs", "public class Frete { int A; }\n");
        Commit(s.Project, "Muda o frete");
        s.Refresh();
        Assert.Equal(["@activity/" + s.Project.GitOutput("rev-parse", "HEAD") + ".md"], s.ActivitySent);
        Assert.Equal(2, s.ActivityDocuments.Count);
        Assert.Contains("src/Frete.cs", s.Index.Requests.SelectMany(request => request["sources"]!.AsArray())
            .Where(source => source!["path"]!.GetValue<string>().StartsWith("@activity/", StringComparison.Ordinal))
            .SelectMany(source => source!["touches"]!.AsArray()).Select(node => node!.GetValue<string>()));
    }

    [ToolFact("git")]
    public void Commit_so_em_arquivo_fora_da_lista_tambem_entra_porque_o_resumo_das_fontes_nao_muda()
    {
        using var s = new Setup();
        s.Refresh();

        s.Project.Write(".gitignore", "*.log\n");
        s.Project.Write("notas.log", "x\n");
        Commit(s.Project, "So uma configuracao de ignorar");
        s.Refresh();

        Assert.Equal(2, s.ActivityDocuments.Count);
    }

    [ToolFact("git")]
    public void Historia_reescrita_le_tudo_de_novo_e_apaga_o_commit_que_deixou_de_existir()
    {
        using var s = new Setup();
        s.Project.Write("src/Frete.cs", "public class Frete { int A; }\n");
        Commit(s.Project, "Muda o frete");
        s.Refresh();
        var before = s.ActivityDocuments;
        Assert.Equal(2, before.Count);

        s.Project.Git("-c", "user.name=Fulano", "-c", "user.email=f@example.com", "-c", "commit.gpgsign=false", "commit", "-q", "--amend", "-m", "Muda o frete de outro jeito");
        s.Refresh();

        var after = s.ActivityDocuments;
        Assert.Equal(2, after.Count);
        Assert.Single(after.Except(before));
        Assert.Single(before.Except(after));
        Assert.Contains(s.Index.Requests, request => request["remove"]!.AsArray().Count == 1);
    }

    [ToolFact("git")]
    public void A_lista_de_arquivos_da_execucao_nao_apaga_o_historico()
    {
        using var s = new Setup();
        s.Refresh();
        Assert.Single(s.ActivityDocuments);

        // Um pedido de arquivos (o caminho do fluxo) não conhece commits: o índice mantém os dele.
        s.Index.SyncKnowledgeAsync(new System.Text.Json.Nodes.JsonObject
        {
            ["schema"] = "ai.knowledge.sync.v1", ["projectId"] = s.ProjectId, ["knowledgeRoot"] = s.Project.DataDir, ["sources"] = new System.Text.Json.Nodes.JsonArray()
        }, CancellationToken.None).GetAwaiter().GetResult();

        Assert.Single(s.ActivityDocuments);
    }
}
