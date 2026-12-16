using System.Diagnostics;
using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Network;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Handoff;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Pipeline;

namespace Mariliz.Application.Tests;

// EP-9: a passagem da tarefa implementada para o QA. O git, a worktree e os arquivos de modelo são de verdade (repositório temporário, git do sistema,
// leitor de rotas do runtime de IA); o navegador é o dublê da avaliação. O que se prova é a detecção, a descoberta de variáveis sem valor, a
// prontidão, o vínculo com a tarefa e a política do ambiente remoto; que o Playwright de verdade abra as telas sugeridas fica para a rodada real.
public sealed class QaHandoffTests : IDisposable
{
    private const string SecretValue = "S3gredo-que-nunca-pode-aparecer-9f3a";
    private const string PlainValue = "valor-comum-do-modelo-77";
    private const string Branch = "spock/abc-1-pedidos";

    private readonly TempProject _project = new();
    private readonly FakeClock _clock = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeProbe _probe = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;
    private readonly FilePipelineStore _pipelineStore;
    private readonly PipelineService _pipeline;
    private readonly TaskEnvironmentService _environments;
    private readonly List<string> _opened = [];
    private readonly FakeCriteria _criteria = new();

    public QaHandoffTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _pipelineStore = new FilePipelineStore(_project.DataDir);
        _pipeline = new PipelineService(_workspace, _pipelineStore, _clock);
        _environments = new TaskEnvironmentService(_workspace, new SystemProcessRunner(), new LocalProjectFilesFactory(), new LocalFileSystem(), _project.DataDir, _clock);
        _resolver.Hosts["homolog.example.com"] = [IPAddress.Parse("93.184.216.34")];
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
    }

    public void Dispose() => _project.Dispose();

    // Registra cada arquivo cujo conteúdo o motor abriu: é com isto que o teste prova que o .env verdadeiro nunca é lido.
    private sealed class RecordingFilesFactory(IProjectFilesFactory inner, List<string> opened) : IProjectFilesFactory
    {
        public IProjectFiles Open(string authorizedRoot) => new Recording(inner.Open(authorizedRoot), opened);

        private sealed class Recording(IProjectFiles inner, List<string> opened) : IProjectFiles
        {
            public string RootName => inner.RootName;
            public bool FileExists(string path) => inner.FileExists(path);
            public bool DirectoryExists(string path) => inner.DirectoryExists(path);
            public string? NearestAncestorFolderWith(string fileName) => inner.NearestAncestorFolderWith(fileName);
            public IReadOnlyList<string> EnumerateFiles(string directory, int maxDepth = 8) => inner.EnumerateFiles(directory, maxDepth);

            public byte[]? ReadBytes(string path)
            {
                lock (opened) opened.Add(path);
                return inner.ReadBytes(path);
            }

            public string? ReadText(string path)
            {
                lock (opened) opened.Add(path);
                return inner.ReadText(path);
            }

            public void WriteAtomic(string path, byte[] content, WriteScope scope = WriteScope.Managed) => inner.WriteAtomic(path, content, scope);
            public void Delete(string path, WriteScope scope = WriteScope.Managed) => inner.Delete(path, scope);
            public void PruneEmptyDirectories(string directory) => inner.PruneEmptyDirectories(directory);
        }
    }

    private sealed class FakeCriteria : IHandoffCriteriaSource
    {
        public TaskCriteria Result { get; set; } = new([], null);

        public TaskCriteria Find(string projectId, string key) => Result;
    }

    private QaHandoffService Service(bool withRoutes = true, AssessmentExecutionService? execution = null) => new(
        _workspace, _pipeline, new PipelineAttachments(_pipelineStore, _clock), _environments,
        new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory()), new RecordingFilesFactory(new LocalProjectFilesFactory(), _opened), new LocalFileSystem(),
        new WorktreeRouteMapReader(new LocalProjectFilesFactory(), withRoutes ? new LoopbackAiRuntime() : null),
        new FileHandoffStore(_project.DataDir), _clock, new EnvironmentPolicy(_resolver),
        new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), execution, _criteria);

    // ---- O projeto de exemplo: um frontend React com rotas, uma API e arquivos de modelo -------------------------------------

    private const string Routes = """
        import { RouteObject } from 'react-router';
        import { Home } from './pages/Home';
        import { Pedidos } from './pages/Pedidos';
        import { PedidoDetalhe } from './pages/PedidoDetalhe';
        import { Clientes } from './pages/Clientes';
        export const routes: RouteObject[] = [
          { path: '/', element: <Home /> },
          { path: '/pedidos', element: <Pedidos /> },
          { path: '/pedidos/:id', element: <PedidoDetalhe /> },
          { path: '/clientes', element: <Clientes /> },
        ];
        """;

    private void WriteFrontendProject()
    {
        _project.Write("web/package.json", """
            { "name": "web", "scripts": { "dev": "vite --port 5173", "build": "vite build" },
              "dependencies": { "react": "^19.0.0", "react-router": "^7.0.0" }, "devDependencies": { "vite": "^6.0.0" } }
            """);
        _project.Write("web/src/routes.tsx", Routes);
        foreach (var name in new[] { "Home", "Pedidos", "PedidoDetalhe", "Clientes" })
            _project.Write($"web/src/pages/{name}.tsx", $"export const {name} = () => <main>{name}</main>;\n");
        _project.Write("web/.env.example", $"""
            # modelo, sem valores reais
            VITE_API_URL=http://localhost:5000
            API_TOKEN={SecretValue}
            FEATURE_LABEL={PlainValue}
            DB_PASSWORD=
            """);
        _project.Write("api/appsettings.json", """
            { "ConnectionStrings": { "Default": "Server=localhost;Password=<sua-senha>" }, "Logging": { "LogLevel": { "Default": "Warning" } } }
            """);
        _project.Write("docker-compose.yml", """
            services:
              db:
                image: postgres:16
                ports:
                  - "5432:5432"
                environment:
                  POSTGRES_PASSWORD: ${POSTGRES_PASSWORD}
            """);
        CommitAll();
    }

    private void WriteBackendOnlyProject()
    {
        _project.Write("api/Api.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>\n");
        _project.Write("api/Program.cs", "var app = WebApplication.Create();\napp.MapGet(\"/api/a\", () => 1);\napp.Run();\n");
        CommitAll();
    }

    private void CommitAll()
    {
        if (!Directory.Exists(Path.Combine(_project.Root, ".git"))) _project.Git("init", "-b", "main");
        _project.Git("-c", "core.autocrlf=false", "add", "-A");
        _project.Git("-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "base");
    }

    private static void GitIn(string folder, params string[] args)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.com", "-c", "commit.gpgsign=false", "-c", "core.autocrlf=false" }.Concat(args)) psi.ArgumentList.Add(a);
        using var process = Process.Start(psi)!;
        var drained = Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        process.WaitForExit();
        drained.GetAwaiter().GetResult();
        Assert.Equal(0, process.ExitCode);
    }

    private async Task<string> PrepareWorktree(string brief = "TAREFA: ABC-1\n") =>
        (await _environments.PrepareAsync(_projectId, Branch, brief, CancellationToken.None)).WorktreePath!;

    // Muda um arquivo da worktree e o commita na branch da tarefa: é o que o agente entrega.
    private static void ChangeAndCommit(string worktree, string relative, string from, string to)
    {
        var path = Path.Combine(worktree, relative.Replace('/', Path.DirectorySeparatorChar));
        File.WriteAllText(path, File.ReadAllText(path).Replace(from, to));
        GitIn(worktree, "add", "-A");
        GitIn(worktree, "commit", "-q", "-m", "implementa");
    }

    private HandoffTarget ByBranch() => new(_projectId, null, null, Branch);

    private string CreateTaskWithBranch(string key = "ABC-1")
    {
        var created = _pipeline.Create(new PipelineCreateRequest(_projectId, key, [], TaskKinds.Feature, TaskRisks.Low, null, null, null, PipelineActors.Person));
        var request = new PipelineRegisterRequest(_projectId, created.View.Task.TaskId, StepIds.Workspace, ArtifactSources.Declared, PipelineActors.Agent,
            new string('a', 64), "ref-1", new Dictionary<string, string>(), null, null, Branch, null, null, null, null);
        _pipeline.RegisterAsync(request, CancellationToken.None).GetAwaiter().GetResult();
        return created.View.Task.TaskId;
    }

    // ---- Detecção na worktree -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Tela_de_interface_alterada_na_worktree_vira_tela_afetada_com_jornada_e_rascunho_de_plano()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var outcome = await Service().PrepareAsync(ByBranch(), null, CancellationToken.None);

        var handoff = outcome.Handoff;
        Assert.True(handoff.InvolvesFrontend);
        Assert.True(handoff.Frontend.Present);
        Assert.True(handoff.Frontend.Changed);
        Assert.Contains("react", handoff.Frontend.Frameworks);
        Assert.Equal(Branch, handoff.Change.Branch);
        Assert.Equal(1, handoff.Change.ChangedFiles);
        Assert.False(handoff.Change.UncommittedChanges);
        Assert.Equal("web/src/pages/Pedidos.tsx", Assert.Single(handoff.Change.Files).Path);
        Assert.True(handoff.RouteMap.Available);

        // O componente da tela mudou: a rota /pedidos aparece, e só ela (o detalhe tem outro componente).
        var screen = Assert.Single(handoff.Screens);
        Assert.Equal("/pedidos", screen.Path);
        Assert.False(screen.Param);
        Assert.Equal("web/src/routes.tsx", screen.File);
        Assert.True(screen.Line > 0);
        var journey = Assert.Single(handoff.Journeys);
        Assert.Equal(["/pedidos"], journey.Screens);

        // O cenário vem da rota (sem modelo) e o rascunho do plano passa pelo validador da avaliação.
        var scenario = Assert.Single(handoff.Scenarios);
        Assert.Equal((HandoffOrigins.RouteSmoke, "/pedidos", true), (scenario.Origin, scenario.Path, scenario.Executable));
        Assert.NotNull(handoff.DraftPlan);
        var check = PlanValidator.Check(handoff.DraftPlan);
        Assert.Empty(check.Problems);
        Assert.Equal(64, handoff.Hash.Length);

        // Nada foi gravado no projeto do usuário nem na worktree além do que o git já tinha.
        Assert.Empty(_project.GitOutput("status", "--porcelain"));
    }

    [Fact]
    public async Task Worktree_com_alteracao_sem_commit_e_dita_e_as_telas_viram_relacionadas()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        File.WriteAllText(Path.Combine(worktree, "web", "src", "pages", "Clientes.tsx"), "export const Clientes = () => <main>Clientes novo</main>;\n");

        var handoff = (await Service().PrepareAsync(ByBranch(), null, CancellationToken.None)).Handoff;

        Assert.True(handoff.Change.UncommittedChanges);
        Assert.Contains(handoff.Limitations, limit => limit.Contains("sem commit"));
        Assert.Contains(handoff.Screens, item => item.Path == "/pedidos");
    }

    [Fact]
    public async Task Projeto_sem_frontend_diz_que_nao_ha_tela_e_nao_inventa_nenhuma()
    {
        WriteBackendOnlyProject();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "api/Program.cs", "app.MapGet(\"/api/a\", () => 1);", "app.MapGet(\"/api/a\", () => 2);");

        var handoff = (await Service().PrepareAsync(ByBranch(), null, CancellationToken.None)).Handoff;

        Assert.False(handoff.InvolvesFrontend);
        Assert.False(handoff.Frontend.Present);
        Assert.False(handoff.RouteMap.Available);
        Assert.Contains("Sem frontend", handoff.RouteMap.Reason);
        Assert.Empty(handoff.Screens);
        Assert.Empty(handoff.Journeys);
        Assert.Empty(handoff.Scenarios);
        Assert.Null(handoff.DraftPlan?.Scenarios is { Count: > 0 } ? handoff.DraftPlan : null);
        Assert.Contains(handoff.Stacks, stack => stack.Contains("dotnet", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Frontend_alterado_sem_leitor_de_rotas_fica_sem_mapa_com_o_motivo_e_sem_tela_inventada()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var handoff = (await Service(withRoutes: false).PrepareAsync(ByBranch(), null, CancellationToken.None)).Handoff;

        Assert.True(handoff.InvolvesFrontend);
        Assert.False(handoff.RouteMap.Available);
        Assert.False(string.IsNullOrWhiteSpace(handoff.RouteMap.Reason));
        Assert.Empty(handoff.Screens);
        Assert.Empty(handoff.Scenarios);
        Assert.Contains(handoff.Limitations, limit => limit.StartsWith("Sem mapa de telas", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Sem_worktree_o_handoff_e_recusado_com_o_motivo()
    {
        WriteFrontendProject();

        var error = await Assert.ThrowsAsync<EngineException>(() => Service().PrepareAsync(ByBranch(), null, CancellationToken.None));

        Assert.Equal(HandoffErrors.NoWorktree, error.Code);
    }

    [Fact]
    public async Task Base_invalida_e_recusada_antes_de_chamar_o_git()
    {
        WriteFrontendProject();
        await PrepareWorktree();

        var error = await Assert.ThrowsAsync<EngineException>(() => Service().PrepareAsync(ByBranch(), "--upload-pack=x", CancellationToken.None));

        Assert.Equal("INVALID_PARAMS", error.Code);
    }

    // ---- Cenários sugeridos: de onde vêm ----------------------------------------------------------------------------------

    [Fact]
    public async Task Cenarios_de_criterio_vem_do_ticket_e_do_pedido_ao_agente_com_a_origem_e_nao_sao_executaveis()
    {
        WriteFrontendProject();
        _criteria.Result = new TaskCriteria(["Mostrar o frete na lista de pedidos"], null);
        var worktree = await PrepareWorktree("""
            TAREFA: ABC-1

            ## Critérios de aceite
            - O botão de exportar fica desabilitado sem pedidos
            """);
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var handoff = (await Service().PrepareAsync(ByBranch(), null, CancellationToken.None)).Handoff;

        var ticket = Assert.Single(handoff.Scenarios, item => item.Origin == HandoffOrigins.TicketCriterion);
        Assert.Equal("Mostrar o frete na lista de pedidos", ticket.Source);
        Assert.False(ticket.Executable);
        var brief = Assert.Single(handoff.Scenarios, item => item.Origin == HandoffOrigins.BriefCriterion);
        Assert.Contains("exportar", brief.Source);
        Assert.False(brief.Executable);
        Assert.Contains(handoff.Scenarios, item => item.Origin == HandoffOrigins.RouteSmoke && item.Executable);
        // Só o cenário que o motor sabe executar entra no rascunho do plano; o texto do critério fica como sugestão.
        Assert.All(handoff.DraftPlan!.Scenarios, scenario => Assert.Contains(handoff.Scenarios, item => item.Id == scenario.Id && item.Executable));
    }

    [Fact]
    public async Task Sem_criterio_de_aceite_o_handoff_diz_que_os_cenarios_vem_so_das_rotas()
    {
        WriteFrontendProject();
        _criteria.Result = new TaskCriteria([], "O item ABC-1 não está entre os itens sincronizados deste projeto.");
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var handoff = (await Service().PrepareAsync(ByBranch(), null, CancellationToken.None)).Handoff;

        Assert.All(handoff.Scenarios, item => Assert.Equal(HandoffOrigins.RouteSmoke, item.Origin));
        Assert.Contains(handoff.Limitations, limit => limit.Contains("Sem critérios de aceite para ABC-1"));
    }

    // ---- Variáveis: só nomes, nunca valores -------------------------------------------------------------------------------

    [Fact]
    public async Task Variaveis_saem_so_dos_arquivos_de_modelo_com_o_nome_e_a_marca_de_segredo_e_nenhum_valor_aparece()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        // O .env verdadeiro existe na worktree, fora do git, com um valor que não pode aparecer em lugar nenhum.
        File.WriteAllText(Path.Combine(worktree, "web", ".env"), $"API_TOKEN={SecretValue}\nSEGREDO_SO_DO_ENV=so-no-env-real-123\n");
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var service = Service();
        var outcome = await service.PrepareAsync(ByBranch(), null, CancellationToken.None);
        var handoff = outcome.Handoff;

        var names = handoff.Variables.Select(item => item.Name).ToHashSet();
        Assert.Contains("VITE_API_URL", names);
        Assert.Contains("API_TOKEN", names);
        Assert.Contains("FEATURE_LABEL", names);
        Assert.Contains("DB_PASSWORD", names);
        Assert.Contains("POSTGRES_PASSWORD", names);
        Assert.Contains("ConnectionStrings__Default", names);
        // O que só está no .env verdadeiro não é lido.
        Assert.DoesNotContain("SEGREDO_SO_DO_ENV", names);

        Assert.True(handoff.Variables.Single(item => item.Name == "API_TOKEN").Secret);
        Assert.True(handoff.Variables.Single(item => item.Name == "DB_PASSWORD").Secret);
        // A senha do banco é variável de segredo, não um apontamento de banco de dados para a massa de teste.
        Assert.DoesNotContain(handoff.Data, need => need.Description.Contains("POSTGRES_PASSWORD"));
        Assert.Contains(handoff.Data, need => need.Description.Contains("ConnectionStrings__Default"));
        Assert.False(handoff.Variables.Single(item => item.Name == "FEATURE_LABEL").Secret);
        Assert.False(handoff.Variables.Single(item => item.Name == "VITE_API_URL").Secret);
        // A variável com valor de exemplo de verdade não pede valor; a vazia ou de segredo, sim.
        Assert.True(handoff.Variables.Single(item => item.Name == "DB_PASSWORD").NeedsValue);
        Assert.Contains("web/.env.example", handoff.Variables.Single(item => item.Name == "VITE_API_URL").Sources);

        // Nenhum valor, em lugar nenhum: nem no resultado, nem no que foi gravado, nem nas leituras do motor.
        var everything = IntegrationJson.Node(outcome)!.ToJsonString() + "\n" + string.Join("\n", Directory.EnumerateFiles(_project.DataDir, "*", SearchOption.AllDirectories)
            .Where(file => !file.Contains(Path.DirectorySeparatorChar + TaskEnvironmentService.Folder + Path.DirectorySeparatorChar, StringComparison.Ordinal)).Select(File.ReadAllText));
        Assert.DoesNotContain(SecretValue, everything);
        Assert.DoesNotContain(PlainValue, everything);
        Assert.DoesNotContain("so-no-env-real-123", everything);
        Assert.DoesNotContain(_opened, path => System.IO.Path.GetFileName(path) == ".env");
        Assert.Contains(_opened, path => path.EndsWith(".env.example", StringComparison.Ordinal));
        // Só se sabe que o .env existe, para o checklist.
        Assert.Contains(handoff.Readiness.Checklist, item => item.Detail?.Contains(".env") == true);
    }

    [Fact]
    public async Task Modelo_ilegivel_nao_derruba_o_handoff_e_o_erro_nao_cita_o_conteudo()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        File.WriteAllText(Path.Combine(worktree, "api", "appsettings.Development.json"), $"{{ \"Chave\": \"{SecretValue}\", ");
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");

        var outcome = await Service().PrepareAsync(ByBranch(), null, CancellationToken.None);

        var text = IntegrationJson.Node(outcome)!.ToJsonString();
        Assert.DoesNotContain(SecretValue, text);
        Assert.Contains(outcome.Handoff.Readiness.Limitations, limit => limit.Contains("appsettings.Development.json"));
    }

    // ---- Prontidão do ambiente local ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Prontidao_aponta_dependencia_nao_instalada_sem_instalar_nada()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var service = Service();

        var before = (await service.PrepareAsync(ByBranch(), null, CancellationToken.None)).Handoff.Readiness;

        Assert.False(before.CanStart);
        var deps = before.Checklist.Single(item => item.Id.StartsWith("deps", StringComparison.Ordinal) && item.Status == ChecklistStatuses.Missing);
        Assert.False(string.IsNullOrWhiteSpace(deps.Fix));
        Assert.Contains(before.StartCommands, command => command.Command.Contains("run dev", StringComparison.Ordinal) && command.Port == 5173);
        Assert.Contains(before.Services, item => item.Kind == "postgresql" && item.Port == 5432);
        Assert.False(Directory.Exists(Path.Combine(worktree, "web", "node_modules")));

        Directory.CreateDirectory(Path.Combine(worktree, "web", "node_modules"));
        var answer = await service.EnvironmentAsync(ByBranch(), null, CancellationToken.None);

        Assert.DoesNotContain(answer.Local.Checklist, item => item.Id.StartsWith("deps", StringComparison.Ordinal) && item.Status == ChecklistStatuses.Missing);
        Assert.Null(answer.Remote);
        // Serviço externo e porta não são provados sem subir nada: viram "não verificado", nunca "ok".
        Assert.All(answer.Local.Checklist.Where(item => item.Id.StartsWith("service", StringComparison.Ordinal)), item => Assert.Equal(ChecklistStatuses.NotVerified, item.Status));
    }

    // ---- Ambiente remoto: a política do QA primeiro -------------------------------------------------------------------------

    [Fact]
    public async Task Ambiente_remoto_de_producao_e_recusado_pela_politica_sem_conexao()
    {
        WriteFrontendProject();
        await PrepareWorktree();

        var answer = await Service().EnvironmentAsync(ByBranch(), new EnvironmentInput(EnvironmentKinds.Production, "https://homolog.example.com", [], [], false), CancellationToken.None);

        Assert.False(answer.Remote!.Allowed);
        Assert.False(string.IsNullOrWhiteSpace(answer.Remote.Code));
        Assert.Empty(_probe.Calls);
    }

    [Fact]
    public async Task Ambiente_remoto_com_endereco_privado_sem_autorizacao_e_recusado_e_o_endereco_publico_e_conferido()
    {
        WriteFrontendProject();
        await PrepareWorktree();
        var service = Service();

        var privateHost = await service.EnvironmentAsync(ByBranch(), new EnvironmentInput(EnvironmentKinds.Staging, "http://10.0.0.5", [], [], false), CancellationToken.None);
        Assert.False(privateHost.Remote!.Allowed);
        Assert.Empty(_probe.Calls);

        var ok = await service.EnvironmentAsync(ByBranch(), new EnvironmentInput(EnvironmentKinds.Staging, "https://homolog.example.com", [], [], false), CancellationToken.None);
        Assert.True(ok.Remote!.Allowed);
        Assert.NotNull(ok.Remote.Check);
        Assert.Single(_probe.Calls);

        // Um endereço com consulta (que pode carregar token) é recusado e a consulta não volta na resposta.
        var withQuery = await service.EnvironmentAsync(ByBranch(), new EnvironmentInput(EnvironmentKinds.Staging, "https://homolog.example.com/?token=abc123", [], [], false), CancellationToken.None);
        Assert.False(withQuery.Remote!.Allowed);
        Assert.DoesNotContain("abc123", IntegrationJson.Node(withQuery)!.ToJsonString());
        Assert.Single(_probe.Calls);
    }

    // ---- A tarefa do ciclo ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Handoff_de_tarefa_do_ciclo_registra_o_artefato_por_hash_e_repetir_nao_duplica()
    {
        WriteFrontendProject();
        var taskId = CreateTaskWithBranch();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var service = Service();

        var first = await service.PrepareAsync(new HandoffTarget(_projectId, null, "ABC-1", null), null, CancellationToken.None);
        var again = await service.PrepareAsync(new HandoffTarget(_projectId, taskId, null, null), null, CancellationToken.None);

        Assert.Equal(taskId, first.Registered!.TaskId);
        Assert.True(first.Registered.Changed);
        Assert.False(again.Registered!.Changed);
        Assert.Equal(first.Handoff.Hash, again.Handoff.Hash);
        var task = _pipeline.Get(_projectId, taskId, null).Task;
        var artifact = Assert.Single(task.Artifacts.Where(item => item.Kind == AuxiliaryArtifactKinds.QaHandoff));
        Assert.Equal(first.Handoff.Hash, artifact.Hash);
        Assert.Equal(Branch, artifact.Ref);
        Assert.Equal("true", artifact.Facts["frontend"]);
        // Só referência: o conteúdo do handoff não entra no registro da tarefa.
        Assert.DoesNotContain("/pedidos", System.Text.Json.JsonSerializer.Serialize(artifact));

        // Uma mudança nova gera outro hash e o artefato anterior fica substituído.
        ChangeAndCommit(worktree, "web/src/pages/Clientes.tsx", "<main>Clientes</main>", "<main>Clientes!</main>");
        var next = await service.PrepareAsync(ByBranch(), null, CancellationToken.None);
        Assert.NotEqual(first.Handoff.Hash, next.Handoff.Hash);
        var live = _pipeline.Get(_projectId, taskId, null).Task.Artifacts.Where(item => item.Kind == AuxiliaryArtifactKinds.QaHandoff && !item.Superseded).ToList();
        Assert.Equal(next.Handoff.Hash, Assert.Single(live).Hash);
    }

    [Fact]
    public async Task Branch_sem_tarefa_do_ciclo_vale_pela_branch_e_diz_que_nao_registrou()
    {
        WriteFrontendProject();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var service = Service();

        var outcome = await service.PrepareAsync(ByBranch(), null, CancellationToken.None);

        Assert.Null(outcome.Registered);
        Assert.False(string.IsNullOrWhiteSpace(outcome.NotRegisteredReason));
        var stored = service.Get(ByBranch());
        Assert.Equal(outcome.Handoff.Hash, stored!.Hash);
    }

    [Fact]
    public async Task Ler_sem_ter_preparado_devolve_nulo_e_o_registro_corrompido_e_ignorado()
    {
        WriteFrontendProject();
        await PrepareWorktree();
        var service = Service();
        Assert.Null(service.Get(ByBranch()));

        var folder = Path.Combine(_project.DataDir, "projects", _projectId, "qa-handoff");
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.EnumerateFiles(folder)) File.Delete(file);
        File.WriteAllText(Path.Combine(folder, "qualquer.json"), "{ nao e json");

        Assert.Null(service.Get(ByBranch()));
    }

    // ---- O relatório do QA ligado à tarefa --------------------------------------------------------------------------------

    private async Task<(AssessmentExecutionService Execution, string AssessmentId)> ApprovedAndRun(QaHandoff handoff, IBrowserDriver? driver = null, string baseUrl = "http://localhost:5173")
    {
        var assessments = new QualityAssessmentService(_workspace, new GitRepositoryReader(new SystemProcessRunner()), new FileAssessmentStore(_project.DataDir),
            new EnvironmentPolicy(_resolver), new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), new AssessmentSecrets(_clock), _clock, new MemoryAudit());
        var execution = new AssessmentExecutionService(assessments, new FileAssessmentStore(_project.DataDir),
            new ScenarioExecutor(driver ?? new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), new FileAssessmentStore(_project.DataDir), new AssessmentSecrets(_clock), _clock),
            new RunTracker(), new FileRunStore(_project.DataDir), new AssessmentSecrets(_clock), _clock, new MemoryAudit());
        var id = (await assessments.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, baseUrl, [], [], false), CancellationToken.None)).Assessment.Id;

        // A pessoa revisa o rascunho e o aprova: o plano entra pelo mesmo caminho de qualquer plano da avaliação, e só então roda.
        var submission = execution.SetPlan(_projectId, id, IntegrationJson.Node(handoff.DraftPlan));
        Assert.True(submission.Accepted, string.Join("; ", submission.Problems.Select(problem => problem.Code)));
        var run = execution.Start(_projectId, id, submission.Stored!.Hash, []);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(30));
        return (execution, id);
    }

    [Fact]
    public async Task Relatorio_do_qa_liga_a_tarefa_por_hash_e_referencia_sem_copiar_o_texto()
    {
        WriteFrontendProject();
        var taskId = CreateTaskWithBranch();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var outcome = await Service().PrepareAsync(ByBranch(), null, CancellationToken.None);
        var (execution, assessmentId) = await ApprovedAndRun(outcome.Handoff);
        var service = Service(execution: execution);

        var link = service.LinkReport(_projectId, taskId, null, assessmentId);

        var report = execution.GetReport(_projectId, assessmentId)!;
        Assert.Equal(Mariliz.Core.Text.Hashing.Sha256(report.Markdown), link.Hash);
        Assert.Equal(assessmentId, link.AssessmentId);
        Assert.True(link.Changed);
        var artifact = _pipeline.Get(_projectId, taskId, null).Task.Artifacts.Single(item => item.Kind == AuxiliaryArtifactKinds.QaReport);
        Assert.Equal($"{assessmentId}/{report.RunId}", artifact.Ref);
        Assert.Equal("passed", artifact.Facts["result"]);
        Assert.StartsWith(outcome.Handoff.Hash[..16], artifact.Facts["handoff"]);
        Assert.DoesNotContain(report.Markdown, System.Text.Json.JsonSerializer.Serialize(artifact), StringComparison.Ordinal);

        Assert.False(service.LinkReport(_projectId, taskId, null, assessmentId).Changed);
    }

    private static string BrowserAdapterPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "Mariliz.Browser", "bin", "Debug", "net10.0", OperatingSystem.IsWindows() ? "Mariliz.Browser.exe" : "Mariliz.Browser");
            if (File.Exists(candidate)) return candidate;
        }
        return "";
    }

    // De ponta a ponta com o navegador de verdade: o rascunho que o handoff montou, depois de aprovado pelo mesmo caminho de qualquer plano, abre a tela
    // detectada contra a aplicação de exemplo. Só roda no Windows com o Edge (ou o Chrome) e o adaptador construído; fora disso é pulado dizendo por quê.
    [Fact]
    public async Task Rascunho_do_handoff_roda_no_navegador_de_verdade_e_o_relatorio_liga_a_tarefa()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Medido só no Windows com o Edge; os outros sistemas ainda não foram rodados.");
        Assert.SkipUnless(BrowserAdapterPath() != "", "O executável Mariliz.Browser não foi construído.");
        using var app = new SampleApp("ana.teste@exemplo.test", "Zx9-senha/secreta&de teste");
        WriteFrontendProject();
        var taskId = CreateTaskWithBranch();
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var outcome = await Service().PrepareAsync(ByBranch(), null, CancellationToken.None);
        Assert.Equal("/pedidos", Assert.Single(outcome.Handoff.DraftPlan!.Scenarios).Steps[0].Path);

        var (execution, assessmentId) = await ApprovedAndRun(outcome.Handoff, new ProcessBrowserDriver(BrowserAdapterPath()), app.BaseUrl);

        var record = execution.GetExecution(_projectId, assessmentId)!;
        if (record.Code == "BROWSER_LAUNCH_FAILED") Assert.Skip("Nem o Edge nem o Chrome estão instalados neste computador.");
        Assert.Equal(ScenarioStates.Passed, Assert.Single(record.Scenarios).State);

        var link = Service(execution: execution).LinkReport(_projectId, taskId, null, assessmentId);
        var artifact = _pipeline.Get(_projectId, taskId, null).Task.Artifacts.Single(item => item.Kind == AuxiliaryArtifactKinds.QaReport);
        Assert.Equal(link.ArtifactId, artifact.Id);
        Assert.Equal("passed", artifact.Facts["result"]);
    }

    [Fact]
    public void Ligar_relatorio_sem_tarefa_sem_avaliacoes_ligadas_ou_de_avaliacao_inexistente_e_recusado()
    {
        WriteFrontendProject();
        var taskId = CreateTaskWithBranch();

        Assert.Equal(HandoffErrors.NoReport, Assert.Throws<EngineException>(() => Service().LinkReport(_projectId, taskId, null, "a-1")).Code);
        var execution = ExecutionWithoutRuns();
        Assert.Equal(HandoffErrors.TaskRequired, Assert.Throws<EngineException>(() => Service(execution: execution).LinkReport(_projectId, null, null, "a-1")).Code);
        Assert.Equal("ASSESSMENT_NOT_FOUND", Assert.Throws<EngineException>(() => Service(execution: execution).LinkReport(_projectId, taskId, null, "a-inexistente")).Code);
    }

    private AssessmentExecutionService ExecutionWithoutRuns()
    {
        var assessments = new QualityAssessmentService(_workspace, new GitRepositoryReader(new SystemProcessRunner()), new FileAssessmentStore(_project.DataDir),
            new EnvironmentPolicy(_resolver), new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), new AssessmentSecrets(_clock), _clock, new MemoryAudit());
        var execution = new AssessmentExecutionService(assessments, new FileAssessmentStore(_project.DataDir),
            new ScenarioExecutor(new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), new FileAssessmentStore(_project.DataDir), new AssessmentSecrets(_clock), _clock),
            new RunTracker(), new FileRunStore(_project.DataDir), new AssessmentSecrets(_clock), _clock, new MemoryAudit());
        return execution;
    }

    // ---- O protocolo: o contrato que a interface lê --------------------------------------------------------------------------

    private async Task<JsonObject> CallAsync(QualityHandoffRequestHandler handler, string method, JsonObject body) =>
        await handler.HandleAsync(method, new RequestParams(body), CancellationToken.None);

    [Fact]
    public async Task Contrato_dos_metodos_vira_as_fixtures_golden_e_nao_carrega_valor_de_variavel()
    {
        WriteFrontendProject();
        CreateTaskWithBranch();
        _criteria.Result = new TaskCriteria(["Mostrar o frete na lista de pedidos"], null);
        var worktree = await PrepareWorktree();
        ChangeAndCommit(worktree, "web/src/pages/Pedidos.tsx", "<main>Pedidos</main>", "<main>Pedidos!</main>");
        var handler = new QualityHandoffRequestHandler(Service());

        var prepared = await CallAsync(handler, ProtocolMethods.QualityHandoffPrepare, new JsonObject { ["projectId"] = _projectId, ["key"] = "ABC-1" });
        var got = await CallAsync(handler, ProtocolMethods.QualityHandoffGet, new JsonObject { ["projectId"] = _projectId, ["key"] = "ABC-1" });
        var environment = await CallAsync(handler, ProtocolMethods.QualityHandoffEnvironment, new JsonObject
        {
            ["projectId"] = _projectId, ["key"] = "ABC-1",
            ["remote"] = new JsonObject { ["kind"] = "staging", ["baseUrl"] = "https://homolog.example.com", ["allowedOrigins"] = new JsonArray(), ["readOnlyOrigins"] = new JsonArray(), ["allowPrivateNetwork"] = false }
        });

        Assert.Equal(prepared["handoff"]!["hash"]!.GetValue<string>(), got["handoff"]!["hash"]!.GetValue<string>());
        Assert.NotNull(prepared["registered"]);
        GoldenFixtures.Check("quality-handoff", GoldenFixtures.Normalize(prepared, _projectId, _project.Root));
        GoldenFixtures.Check("quality-handoff-environment", GoldenFixtures.Normalize(environment, _projectId, _project.Root));

        var text = prepared.ToJsonString() + environment.ToJsonString();
        Assert.DoesNotContain(SecretValue, text);
        Assert.DoesNotContain(PlainValue, text);
    }

    [Fact]
    public async Task Parametros_invalidos_viram_erro_de_parametro()
    {
        var handler = new QualityHandoffRequestHandler(Service());

        await Assert.ThrowsAsync<ParamException>(() => CallAsync(handler, ProtocolMethods.QualityHandoffPrepare, new JsonObject()));
        await Assert.ThrowsAsync<ParamException>(() => CallAsync(handler, ProtocolMethods.QualityHandoffPrepare, new JsonObject { ["projectId"] = 12 }));
        await Assert.ThrowsAsync<ParamException>(() => CallAsync(handler, ProtocolMethods.QualityHandoffEnvironment,
            new JsonObject { ["projectId"] = _projectId, ["branch"] = Branch, ["remote"] = "https://x" }));
        await Assert.ThrowsAsync<ParamException>(() => CallAsync(handler, ProtocolMethods.QualityHandoffReport, new JsonObject { ["projectId"] = _projectId }));
        var none = await Assert.ThrowsAsync<EngineException>(() => CallAsync(handler, ProtocolMethods.QualityHandoffPrepare, new JsonObject { ["projectId"] = _projectId }));
        Assert.Equal("INVALID_PARAMS", none.Code);
    }

    [Fact]
    public void Os_metodos_so_a_interface_chama_ficam_fora_do_boot_e_do_mcp()
    {
        Assert.All(ProtocolMethods.QualityHandoff, method => Assert.StartsWith("quality.handoff.", method, StringComparison.Ordinal));
        Assert.Contains(ProtocolMethods.QualityHandoffPrepare, ProtocolMethods.Slow);
        Assert.Contains(ProtocolMethods.QualityHandoffEnvironment, ProtocolMethods.Slow);
    }
}
