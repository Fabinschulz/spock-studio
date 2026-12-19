using System.Text;
using Mariliz.Application.Execution;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O .gitignore certo para cada stack, sem tirar nada da pessoa: arquivo novo, complemento marcado, segunda rodada sem mudança.
public sealed class GitIgnoreTests
{
    private static MemoryProjectFiles Project(params (string Path, string Text)[] files)
    {
        var project = new MemoryProjectFiles();
        foreach (var (path, text) in files) project.Write(path, text);
        return project;
    }

    private static MemoryProjectFiles Frontend(string where = "") => Project(($"{where}package.json", """{ "dependencies": { "react": "19.0.0" } }"""));

    private static MemoryProjectFiles Backend(string where = "") => Project(($"{where}Api.csproj", "<Project />"));

    private static IReadOnlyList<string> Rules(GitIgnoreProposal proposal) => proposal.Added;

    [Fact]
    public void Projeto_so_de_frontend_nasce_com_node_dist_coverage_e_env_mas_sem_bin_nem_obj()
    {
        var proposal = GitIgnorePlanner.Propose(Frontend());

        Assert.Equal(GitIgnoreStates.Create, proposal.State);
        Assert.Equal(["node"], proposal.Stacks.Select(stack => stack.Id));
        Assert.Contains("node_modules/", proposal.Added);
        Assert.Contains("dist/", proposal.Added);
        Assert.Contains("coverage/", proposal.Added);
        Assert.Contains(".vite/", proposal.Added);
        Assert.Contains(".env", proposal.Added);
        Assert.DoesNotContain("bin/", proposal.Added);
        Assert.DoesNotContain("obj/", proposal.Added);
        Assert.Contains("# spock:begin gitignore", proposal.Text);
        Assert.EndsWith("# spock:end gitignore\n", proposal.Text);
    }

    [Fact]
    public void Projeto_so_de_backend_dotnet_nasce_com_bin_obj_vs_user_e_testresults_mas_sem_node_modules()
    {
        var proposal = GitIgnorePlanner.Propose(Backend());

        Assert.Equal([GitIgnoreCatalog.DotNet], proposal.Stacks.Select(stack => stack.Id));
        foreach (var rule in new[] { "bin/", "obj/", ".vs/", "*.user", "*.suo", "TestResults/", "publish/", ".env" })
            Assert.Contains(rule, proposal.Added);
        Assert.DoesNotContain("node_modules/", proposal.Added);
    }

    [Fact]
    public void Backend_e_frontend_na_mesma_raiz_ganham_um_bloco_so_sem_regra_repetida()
    {
        var files = Project(("App.sln", ""), ("package.json", "{}"));

        var proposal = GitIgnorePlanner.Propose(files);

        Assert.Equal([GitIgnoreCatalog.DotNet, GitIgnoreCatalog.Node], proposal.Stacks.Select(stack => stack.Id));
        Assert.Contains("bin/", proposal.Added);
        Assert.Contains("node_modules/", proposal.Added);
        // coverage/ é do .NET e do Node: aparece uma vez.
        Assert.Single(proposal.Added, "coverage/");
        Assert.Equal(proposal.Added.Count, proposal.Added.Distinct().Count());
        Assert.Equal(1, Count(proposal.Text!, "# spock:begin gitignore"));
    }

    [Fact]
    public void Backend_e_frontend_em_subpastas_sao_vistos_nas_pastas_e_valem_com_regras_na_raiz()
    {
        var files = Project(("backend/src/Api/Api.csproj", "<Project />"), ("frontend/package.json", """{ "dependencies": { "next": "15.0.0" } }"""));

        var proposal = GitIgnorePlanner.Propose(files);

        var dotnet = Assert.Single(proposal.Stacks, stack => stack.Id == GitIgnoreCatalog.DotNet);
        Assert.Equal(["backend/src/Api"], dotnet.Directories);
        Assert.Equal(["frontend"], Assert.Single(proposal.Stacks, stack => stack.Id == GitIgnoreCatalog.Node).Directories);
        // Sem barra no meio, o padrão casa em qualquer profundidade: um .gitignore na raiz serve às duas subpastas.
        Assert.Contains("bin/", proposal.Added);
        Assert.Contains("node_modules/", proposal.Added);
        Assert.Contains(".next/", proposal.Added);
        Assert.DoesNotContain(proposal.Added, rule => rule.Contains("backend/") || rule.Contains("frontend/"));
    }

    [Fact]
    public void Outras_stacks_ganham_as_regras_delas()
    {
        var files = Project(("svc/pyproject.toml", ""), ("api/pom.xml", ""), ("tool/go.mod", ""), ("core/Cargo.toml", ""), ("app/pubspec.yaml", ""));

        var added = GitIgnorePlanner.Propose(files).Added;

        foreach (var rule in new[] { "__pycache__/", ".venv/", "target/", ".gradle/", "*.class", "*.exe", ".dart_tool/" })
            Assert.Contains(rule, added);
    }

    [Fact]
    public void Env_example_continua_versionavel_e_env_e_chaves_ficam_de_fora_do_git()
    {
        var text = GitIgnorePlanner.Propose(Frontend()).Text!;

        Assert.Contains(".env.*\n!.env.example\n", text);
        Assert.Contains("*.pem", text);
        // O git é quem decide: com o arquivo gravado, o .env é ignorado e o .env.example não.
        using var project = new TempProject();
        using var lab = new GitLab();
        lab.Run(project.Root, "init", "-q");
        project.Write(".gitignore", text);
        foreach (var path in new[] { ".env", ".env.local", ".env.example", "frontend/node_modules/x.js", "src/app.ts" }) project.Write(path, "x");

        var visible = lab.Run(project.Root, "ls-files", "-o", "--exclude-standard").Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal([".env.example", ".gitignore", "src/app.ts"], visible.Order(StringComparer.Ordinal));
    }

    // --- arquivo da pessoa ----------------------------------------------------------------------------------------------

    private const string Mine = "# meu arquivo\r\nbin/\r\n*.secret\r\n\r\n# fim\r\n";

    [Fact]
    public void Arquivo_existente_so_ganha_o_que_falta_no_fim_e_o_resto_fica_byte_a_byte()
    {
        var files = Project(("App.csproj", ""), ("web/package.json", "{}"), (".gitignore", Mine));

        var proposal = GitIgnorePlanner.Propose(files);

        Assert.Equal(GitIgnoreStates.Complement, proposal.State);
        Assert.StartsWith(Mine, proposal.Text);
        Assert.DoesNotContain("bin/", proposal.Added);
        Assert.Contains("obj/", proposal.Added);
        Assert.Contains("node_modules/", proposal.Added);
        // O fim de linha do arquivo vale para o bloco inteiro.
        Assert.DoesNotContain("\n", proposal.Text!.Replace("\r\n", ""));
        Assert.Single(Occurrences(proposal.Text!, "bin/"));
        Assert.Contains("complementado com", proposal.Message);
    }

    [Fact]
    public void Segunda_execucao_sobre_o_resultado_nao_muda_nada()
    {
        var first = Project(("App.csproj", ""), (".gitignore", Mine));
        var proposal = GitIgnorePlanner.Propose(first);
        first.Write(".gitignore", proposal.Text!);

        var again = GitIgnorePlanner.Propose(first);

        Assert.Equal(GitIgnoreStates.Ok, again.State);
        Assert.Null(again.Text);
        Assert.Empty(again.Added);
        Assert.Equal(1, Count(first.ReadText(".gitignore")!, "# spock:begin gitignore"));
    }

    [Fact]
    public void Arquivo_novo_gerado_pelo_spock_tambem_e_estavel_na_segunda_rodada()
    {
        var files = Frontend();
        files.Write(".gitignore", GitIgnorePlanner.Propose(files).Text!);

        Assert.Equal(GitIgnoreStates.Ok, GitIgnorePlanner.Propose(files).State);
    }

    [Fact]
    public void Stack_nova_reescreve_so_o_bloco_do_spock_e_preserva_o_texto_de_antes_e_de_depois()
    {
        var files = Frontend();
        files.Write(".gitignore", "antes\n" + GitIgnorePlanner.Propose(files).Text!.TrimStart('\uFEFF') + "depois\n");
        files.Write("Api.csproj", "<Project />");

        var proposal = GitIgnorePlanner.Propose(files);

        Assert.Equal(GitIgnoreStates.Complement, proposal.State);
        Assert.Contains("bin/", proposal.Added);
        Assert.StartsWith("antes\n# spock:begin gitignore", proposal.Text);
        Assert.EndsWith("# spock:end gitignore\ndepois\n", proposal.Text);
        Assert.Equal(1, Count(proposal.Text!, "# spock:begin gitignore"));
        Assert.Single(Occurrences(proposal.Text!, "node_modules/"));
    }

    [Fact]
    public void Regra_presa_a_raiz_nao_cobre_o_backend_e_regra_reincluida_de_proposito_nao_volta()
    {
        var files = Project(("backend/Api.csproj", ""), (".gitignore", "/bin/\n!obj/\n"));

        var added = GitIgnorePlanner.Propose(files).Added;

        Assert.Contains("bin/", added);
        Assert.DoesNotContain("obj/", added);
    }

    [Fact]
    public void Regra_equivalente_da_pessoa_conta_como_coberta()
    {
        var files = Project(("Api.csproj", ""), (".gitignore", "bin\nobj\n**/.vs\n*.user\n.env*\n"));

        var added = GitIgnorePlanner.Propose(files).Added;

        foreach (var rule in new[] { "bin/", "obj/", ".vs/", "*.user", ".env", ".env.*" }) Assert.DoesNotContain(rule, added);
        Assert.Contains("TestResults/", added);
    }

    [Fact]
    public void Arquivo_com_marcas_quebradas_ou_em_utf16_nao_e_tocado_e_diz_por_que()
    {
        var broken = Project(("Api.csproj", ""), (".gitignore", "# spock:begin gitignore\nbin/\n"));
        var proposal = GitIgnorePlanner.Propose(broken);
        Assert.Equal(GitIgnoreStates.Blocked, proposal.State);
        Assert.Null(proposal.Text);
        Assert.Contains("marcas", proposal.Message);

        var utf16 = GitIgnoreFile.Merge(Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes("bin/\n")).ToArray(), GitIgnoreCatalog.For([GitIgnoreCatalog.DotNet]));
        Assert.Equal(GitIgnoreStates.Blocked, utf16.State);
        Assert.Contains("UTF-16", utf16.Problem);
    }

    [Fact]
    public void BOM_e_a_falta_de_quebra_no_fim_sao_mantidos()
    {
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("bin/\nobj/")).ToArray();

        var merge = GitIgnoreFile.Merge(bytes, GitIgnoreCatalog.For([GitIgnoreCatalog.DotNet]));

        Assert.True(merge.Bom);
        Assert.StartsWith("bin/\nobj/\n\n# spock:begin gitignore", merge.Text);
        var proposal = GitIgnorePlanner.Propose(Project(("Api.csproj", "")));
        Assert.False(proposal.Text!.StartsWith('\uFEFF'));
    }

    [Fact]
    public void Aprovacao_grava_o_bom_de_volta_e_o_hash_confere()
    {
        using var project = new TempProject();
        var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes("*.secret\n")).ToArray();
        File.WriteAllBytes(Path.Combine(project.Root, ".gitignore"), bytes);
        project.Write("Api.csproj", "<Project />");
        var files = new LocalProjectFilesFactory().Open(project.Root);

        var proposal = GitIgnorePlanner.Propose(files);
        var (change, write) = GitIgnorePlanner.Prepare(files, proposal)!.Value;

        Assert.StartsWith("\uFEFF*.secret", write.Content, StringComparison.Ordinal);
        Assert.DoesNotContain("\uFEFF", change.Diff, StringComparison.Ordinal);
        Assert.Equal(write.AfterHash, change.AfterHash);
    }

    [Fact]
    public void Projeto_sem_stack_reconhecida_ganha_so_as_regras_comuns()
    {
        var proposal = GitIgnorePlanner.Propose(Project(("README.md", "x")));

        Assert.Equal(GitIgnoreStates.Create, proposal.State);
        Assert.Empty(proposal.Stacks);
        Assert.Contains(".env", proposal.Added);
        Assert.DoesNotContain("bin/", proposal.Added);
        Assert.Contains(".claude/settings.local.json", proposal.Added);
    }

    // --- o que já está versionado ---------------------------------------------------------------------------------------

    [Fact]
    public void Versionado_indevido_e_achado_pela_stack_ao_lado_e_pasta_vira_uma_linha()
    {
        string[] paths =
        [
            "backend/Api.csproj", "backend/bin/Debug/Api.dll", "backend/bin/Debug/Api.pdb", "backend/obj/project.assets.json", "backend/src/Program.cs",
            "frontend/package.json", "frontend/node_modules/react/index.js", "frontend/dist/app.js", "frontend/src/main.ts", ".env", ".env.example"
        ];

        var found = GeneratedFiles.Find(paths, () => paths);

        Assert.Equal(["backend/bin/", "backend/obj/", "frontend/dist/", "frontend/node_modules/"], found.Where(item => item.Kind == GitIgnoreKinds.Generated).Select(item => item.Path));
        Assert.Equal(2, found.Single(item => item.Path == "backend/bin/").Files);
        Assert.Equal(".env", found.Single(item => item.Kind == GitIgnoreKinds.Secret).Path);
        Assert.DoesNotContain(found, item => item.Path == ".env.example");
    }

    [Fact]
    public void Pasta_com_nome_de_build_sem_a_stack_ao_lado_nao_e_achado()
    {
        string[] paths = ["bin/setup", "scripts/dist/notes.md", "docs/build/guide.md", "tools/package.json", "tools/src/dist/x.js"];

        Assert.Empty(GeneratedFiles.Find(paths, () => paths));
    }

    [Fact]
    public void O_comando_tira_do_indice_sem_apagar_do_disco()
    {
        Assert.Equal("git rm -r --cached -- backend/bin/ \"minha pasta/obj/\"", GeneratedFiles.RemoveFromIndexCommand(["backend/bin/", "minha pasta/obj/"]));
    }

    // --- entrega ---------------------------------------------------------------------------------------------------------

    private static ChangeSet Changes(params ChangedFile[] files) =>
        new(ReviewModes.WorkingTree, "feature", "abc", null, null, files, [], 0, false, [], "git version 2");

    private static ChangedFile Changed(string path, string status = FileStatuses.Added) => new(path, null, status, 1, 0, [], null);

    [Fact]
    public void A_revisao_bloqueia_saida_de_build_na_alteracao_e_nao_acusa_arquivo_apagado_nem_pasta_sem_stack()
    {
        var drafts = ChangeDetectors.Run(Changes(
            Changed("backend/Api.csproj"), Changed("backend/bin/Debug/Api.dll"), Changed("backend/bin/Debug/Api.pdb"),
            Changed("frontend/package.json"), Changed("frontend/node_modules/x/index.js", FileStatuses.Deleted), Changed("frontend/src/App.tsx"),
            Changed("bin/setup")), null, null)
            .Where(draft => draft.RuleId == ReviewRules.GeneratedArtifact).ToList();

        var draft = Assert.Single(drafts);
        Assert.Equal("backend/bin/", draft.Path);
        Assert.Contains("2 arquivos", draft.Excerpt);
        Assert.Contains("git rm -r --cached -- backend/bin/", draft.Suggestion);
        var rule = RuleCatalog.Find(ReviewRules.GeneratedArtifact)!;
        Assert.Equal(RuleModes.Blocking, rule.Mode);
        Assert.True(ReviewJudges.IsBlocking(rule.Severity, rule.Confidence));
    }

    [Fact]
    public void A_revisao_prova_a_stack_pelo_arquivo_da_pasta_de_trabalho_quando_ele_nao_mudou()
    {
        var files = Project(("web/package.json", "{}"));

        var drafts = ChangeDetectors.Run(Changes(Changed("web/dist/app.js")), null, files);

        Assert.Equal("web/dist/", Assert.Single(drafts, draft => draft.RuleId == ReviewRules.GeneratedArtifact).Path);
    }

    // --- serviço: plano, aprovação e arquivo versionado de verdade ----------------------------------------------------------

    private sealed class ServiceRig : IDisposable
    {
        public TempProject Project { get; } = new();
        public GitLab Lab { get; } = new();
        public WorkspaceAuthorizer Workspace { get; }
        public FileRunStore Store { get; }
        public RunTracker Tracker { get; } = new();
        public string ProjectId { get; }

        public ServiceRig()
        {
            Workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
            Store = new FileRunStore(Project.DataDir);
            Lab.Run(Project.Root, "init", "-q");
            ProjectId = Workspace.Authorize(Project.Root).Project!.ProjectId;
        }

        public GitIgnoreService Service() => new(Workspace, new TestFilesFactory(), Store, new FakeClock { UtcNow = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero) }, Tracker, new SystemProcessRunner());

        public void Dispose()
        {
            Lab.Dispose();
            Project.Dispose();
        }
    }

    [Fact]
    public async Task O_plano_lista_o_que_ja_esta_no_git_com_o_comando_e_a_aprovacao_grava_so_o_gitignore()
    {
        using var rig = new ServiceRig();
        rig.Project.Write("backend/Api.csproj", "<Project />");
        rig.Project.Write("backend/bin/Debug/Api.dll", "binario");
        rig.Project.Write("backend/Program.cs", "class P {}");
        rig.Project.Write(".gitignore", "# meu\n*.secret\n");
        rig.Lab.Run(rig.Project.Root, "add", "-A", "-f");

        var service = rig.Service();
        var plan = await service.PlanAsync(rig.ProjectId, CancellationToken.None);

        Assert.Equal(GitIgnoreStates.Complement, plan.State);
        Assert.True(plan.TrackedRead);
        Assert.Equal("backend/bin/", Assert.Single(plan.Tracked).Path);
        Assert.Equal("git rm -r --cached -- backend/bin/", plan.RemoveCommand);
        Assert.Contains("+bin/", plan.Change!.Diff);
        Assert.StartsWith("gi-", plan.PlanId);

        var run = service.StartApply(rig.ProjectId, plan.PlanId);
        await run.Completion!;

        var text = rig.Project.Read(".gitignore")!;
        Assert.StartsWith("# meu\n*.secret\n", text);
        Assert.Contains("bin/", text);
        // O que já estava no git continua lá: remover do versionamento é decisão da pessoa.
        Assert.Contains("backend/bin/Debug/Api.dll", rig.Lab.Run(rig.Project.Root, "ls-files"));
        var after = await service.PlanAsync(rig.ProjectId, CancellationToken.None);
        Assert.Equal(GitIgnoreStates.Ok, after.State);
        Assert.Equal("", after.PlanId);
        Assert.Single(after.Tracked);
    }

    [Fact]
    public async Task Plano_velho_e_recusado_depois_que_o_arquivo_muda()
    {
        using var rig = new ServiceRig();
        rig.Project.Write("Api.csproj", "<Project />");
        var service = rig.Service();
        var plan = await service.PlanAsync(rig.ProjectId, CancellationToken.None);

        rig.Project.Write(".gitignore", "outra coisa\n");

        var error = Assert.Throws<EngineException>(() => service.StartApply(rig.ProjectId, plan.PlanId));
        Assert.Equal("STALE_PLAN", error.Code);
    }

    [Fact]
    public async Task Sem_nada_a_gravar_a_aplicacao_e_recusada()
    {
        using var rig = new ServiceRig();
        rig.Project.Write("Api.csproj", "<Project />");
        rig.Project.Write(".gitignore", GitIgnorePlanner.Propose(new LocalProjectFilesFactory().Open(rig.Project.Root)).Text!);

        var service = rig.Service();
        Assert.Equal(GitIgnoreStates.Ok, (await service.PlanAsync(rig.ProjectId, CancellationToken.None)).State);
        Assert.Equal("NOTHING_TO_APPLY", Assert.Throws<EngineException>(() => service.StartApply(rig.ProjectId, "gi-x")).Code);
    }

    [Fact]
    public async Task Fora_de_um_repositorio_a_lista_do_git_diz_que_nao_foi_lida()
    {
        var project = new TempProject();
        try
        {
            var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem());
            var id = workspace.Authorize(project.Root).Project!.ProjectId;
            project.Write("package.json", "{}");
            var service = new GitIgnoreService(workspace, new TestFilesFactory(), new FileRunStore(project.DataDir), new FakeClock(), new RunTracker(), new SystemProcessRunner());

            var plan = await service.PlanAsync(id, CancellationToken.None);

            Assert.False(plan.TrackedRead);
            Assert.Empty(plan.Tracked);
            Assert.Null(plan.RemoveCommand);
            Assert.Equal(GitIgnoreStates.Create, plan.State);
        }
        finally
        {
            project.Dispose();
        }
    }

    // --- ambiente isolado da tarefa ----------------------------------------------------------------------------------------

    [Fact]
    public async Task O_ambiente_da_tarefa_ganha_o_complemento_num_commit_so_dele_e_a_pasta_original_nao_muda()
    {
        using var rig = new RepositoryRig();
        rig.Lab.InitWithOrigin(rig.Project.Root, "develop");
        rig.Project.Write("src/Api.csproj", "<Project />");
        rig.Project.Write("src/Program.cs", "class P {}");
        rig.Project.Write(".gitignore", "*.secret\n");
        rig.Lab.Run(rig.Project.Root, "add", "-A");
        rig.Lab.Run(rig.Project.Root, "commit", "-q", "-m", "base");
        rig.Lab.Run(rig.Project.Root, "push", "-q", "origin", "develop");
        rig.Authorize();
        var before = rig.Project.Fingerprint();

        var outcome = await rig.PrepareAsync(persistIntelligence: false);

        Assert.Equal(PreparationStates.Ready, outcome.State);
        var step = Assert.Single(outcome.Steps, item => item.Id == "gitignore");
        Assert.Equal(StepStatuses.Done, step.Status);
        Assert.Contains("regra(s)", step.Detail);
        Assert.Contains(".env", step.Detail);
        var worktree = outcome.Workspace!.WorkingDirectory;
        var log = rig.Lab.Run(worktree, "log", "--format=%s", "develop..HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal("chore(spock): complementa o .gitignore com o que o projeto gera", Assert.Single(log));
        Assert.Equal([".gitignore"], rig.Lab.Run(worktree, "show", "--name-only", "--format=", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries));
        Assert.StartsWith("*.secret\n", System.IO.File.ReadAllText(Path.Combine(worktree, ".gitignore")));
        Assert.Empty(rig.Lab.Run(worktree, "status", "--porcelain"));
        Assert.Equal(before, rig.Project.Fingerprint());
    }

    [Fact]
    public async Task Quando_a_base_ja_protege_o_ambiente_nao_ganha_commit_nenhum()
    {
        using var rig = new RepositoryRig();
        rig.Lab.InitWithOrigin(rig.Project.Root, "develop");
        rig.Project.Write("src/Api.csproj", "<Project />");
        rig.Project.Write(".gitignore", GitIgnorePlanner.Propose(new LocalProjectFilesFactory().Open(rig.Project.Root)).Text!);
        rig.Lab.Run(rig.Project.Root, "add", "-A");
        rig.Lab.Run(rig.Project.Root, "commit", "-q", "-m", "base");
        rig.Lab.Run(rig.Project.Root, "push", "-q", "origin", "develop");
        rig.Authorize();

        var outcome = await rig.PrepareAsync(persistIntelligence: false);

        Assert.Equal(StepStatuses.Done, Assert.Single(outcome.Steps, item => item.Id == "gitignore").Status);
        Assert.Empty(rig.Lab.Run(outcome.Workspace!.WorkingDirectory, "log", "--format=%s", "develop..HEAD").Trim());
    }

    private static int Count(string text, string part) => Occurrences(text, part).Count;

    private static List<int> Occurrences(string text, string part)
    {
        var found = new List<int>();
        for (var index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal)) found.Add(index);
        return found;
    }
}
