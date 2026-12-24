using Mariliz.Application;
using Mariliz.Application.Analysis;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Registry;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Checks;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Cloud;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Runtime;

// Modo iniciado pela IDE: lê o que o aplicativo já gravou, anota cada leitura na trilha de auditoria e nunca autoriza pasta nova. Do
// conhecimento do projeto, a única coisa que grava é o índice de busca, com a mesma atualização do aplicativo, antes de buscar.
internal static class McpEntry
{
    public static async Task<int> RunAsync(string[] args, CancellationToken ct)
    {
        McpOptions options;
        try
        {
            options = McpOptions.Parse(args).WithDirectoryResolved(DeclarationIn, allowWithoutDeclaration: true);
        }
        catch (McpOptionsException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        if (options.WithoutDeclaration) return await RunNewProjectAsync(options, ct);

        var dataRoot = FileRunStore.DefaultDataRoot();
        var clock = new SystemClock();
        // Não derruba: o projeto pode ser aberto no Spock depois, e o registro é relido a cada chamada.
        var startup = LocalWorkspaces.Remembered(dataRoot);
        var known = startup.Projects().SelectMany(p => new[] { p.ProjectId, startup.StableIdOf(p.ProjectId) }).OfType<string>().ToHashSet();
        foreach (var missing in options.Scope.Where(id => !known.Contains(id)).Order(StringComparer.Ordinal))
            Console.Error.WriteLine($"Aviso: o projeto {missing} não está aberto no Spock nesta máquina; as ferramentas vão recusá-lo até que esteja.");
        // Com --project-dir, é a pasta da IDE que escolhe a cópia, mesmo que o processo tenha sido iniciado em outra.
        var workingDirectory = options.ProjectDirectory ?? Environment.CurrentDirectory;
        // Um Python só deste processo, subido na primeira busca: o do aplicativo tem token próprio e pode nem estar aberto.
        var runtime = new LoopbackAiRuntime();
        Func<WorkspaceAuthorizer> workspaces = () => LocalWorkspaces.Remembered(dataRoot);
        // Cada processo é uma sessão de IDE: toda linha que ele grava na auditoria leva o id desta conexão.
        var connection = new McpConnection();
        var audit = new ConnectionAuditLog(new FileAuditLog(dataRoot, clock), connection);
        using var composition = new EngineComposition(dataRoot, clock, audit, new SystemProcessRunner(), BuildEdition.IacPolicy());
        // A gestão só lê o que o aplicativo já sincronizou; o transporte existe porque o hub de integrações o exige, e aqui nunca é usado.
        using var connectorTransport = new HttpsConnectorTransport();
        var cloud = new CloudMcpTools(LocalCloudHub.Create(dataRoot, workspaces(), clock, audit), workspaces, workingDirectory, options.Scope);
        // O servidor MCP nunca instala a ferramenta nem planeja: consulta, valida sobre uma cópia e lê planos já gerados. Por isso a
        // IaC daqui não recebe a cloud: nada do que ela expõe lê a conta, e sem a cloud nenhum caminho futuro passa a ler por engano.
        var iac = new IacMcpTools(workspaces, composition.IacRuntimes,
            authorizer => composition.IacOperations(composition.IacRuntimes(authorizer), authorizer, cloud: null),
            workingDirectory, options.Scope,
            authorizer => composition.IacState(authorizer, cloud: null, new LocalProjectFilesFactory(), new FileRunStore(dataRoot), new RunTracker()),
            new LocalProjectFilesFactory());
        var tokenizers = new TiktokenTokenizers();
        // A atualização em curso não segura o encerramento: termina com o processo, antes de o Python dele ser derrubado.
        using var session = CancellationTokenSource.CreateLinkedTokenSource(ct);
        // Uma só fábrica do gateway: MCP, Boot e (no hook) o mesmo índice/ContextEngine.
        var stack = IntelligenceGatewayComposition.CreateIdeContextStack(dataRoot, clock, audit, connectorTransport, runtime, composition, session.Token);
        ContextEngine ContextFactory(WorkspaceAuthorizer workspace) => stack.Engine(workspace, clock, audit, tokenizers);
        var tools = new ProjectContextTools(
            workspaces,
            new LocalProjectFilesFactory(),
            clock,
            new FileTechnologyProfileStore(dataRoot),
            new FileDecisionStore(dataRoot),
            workingDirectory,
            options.Scope,
            stack.Indexed,
            dataRoot,
            audit,
            workspace => composition.Management(workspace, LocalIntegrationHub.Create(dataRoot, workspace, clock, connectorTransport), forIde: true),
            ContextFactory,
            stack.Indexed,
            new FileKnowledgeStore(dataRoot),
            stack.SharedAccess,
            composition.SearchExecutions(),
            workspace => IntelligenceGatewayComposition.IndexCheck(workspace, dataRoot, stack.RefreshStore),
            new FileArchitectureReportStore(dataRoot),
            // A paridade do par de modernização: a mesma leitura da tela, montada por chamada como o registro de pastas. Calcular e declarar não passam por aqui.
            workspace => ParityReader(workspace, dataRoot, clock, runtime));
        // O mesmo pacote do bootstrap, anexável por URI; a invalidação usa o contextVersion (notifications/resources/list_changed).
        var contextResources = new McpContextResources(workspaces, ContextFactory, workingDirectory, options.Scope);
        // O Boot da IDE: nível 0; leituras + atualização do índice (pasta de dados). Montado por chamada (BootComposition).
        var bootTool = new BootTool(workspaces,
            (workspace, projectId) => BootComposition.Create(projectId, workspace, dataRoot, clock, audit, connectorTransport, tokenizers, composition,
                stack.RefreshIndex, stack.RefreshStore, stack.Indexed, stack.Packages),
            workingDirectory, options.Scope, audit,
            // O brief da tarefa lê o mesmo índice da busca, sem registrar o pedido no histórico de buscas, e o perfil e o Harness do projeto.
            briefs: workspace =>
            {
                var files = new LocalProjectFilesFactory();
                var profiles = new FileTechnologyProfileStore(dataRoot);
                return new TaskBriefReader(
                    new PromptBriefService(workspace, files, new FileDecisionStore(dataRoot), stack.Indexed, dataRoot, registry: new FileKnowledgeStore(dataRoot), shared: stack.SharedAccess),
                    profiles, new HarnessStatusService(workspace, files, clock), knowledge: new FileKnowledgeStore(dataRoot), files: files);
            });
        try
        {
            // A única ferramenta que grava: cria um candidato na pasta de dados, fora de qualquer contexto, até a pessoa aprovar na tela.
            var knowledgePropose = new KnowledgeProposeTool(workspaces,
                workspace => new KnowledgeRegistryService(workspace, new FileKnowledgeStore(dataRoot), new LocalProjectFilesFactory(), audit, clock),
                workingDirectory, options.Scope);
            // Só leitura: de onde veio cada item entregue às IDEs, sem o texto (o registro nunca o guardou).
            var contextDeliveries = new ContextDeliveriesTool(workspaces, workspace => new ContextDeliveryReader(workspace, new FileContextDeliveryStore(dataRoot)),
                workingDirectory, options.Scope);
            var harnessRules = new HarnessRulesTool(workspaces, workspace => new HarnessStatusService(workspace, new LocalProjectFilesFactory(), clock), workingDirectory, options.Scope);
            var architectureReports = new ArchitectureReportService(new ProjectStructureMap(runtime, dataRoot), new FileArchitectureReportStore(dataRoot), clock);
            var qualityState = new QualityStateTools(workspaces, new LocalProjectFilesFactory(), architectureReports, workspace => new HarnessEvalService(workspace, new FileRunStore(dataRoot)), workingDirectory, options.Scope);
            var reviewHistory = new ReviewHistoryTool(workspaces, new FileReviewStore(dataRoot), workingDirectory, options.Scope);
            var assessmentStore = new FileAssessmentStore(dataRoot);
            var systemQuality = new SystemQualityTools(workspaces, assessmentStore, assessmentStore, new LocalProjectFilesFactory(), clock, workingDirectory, options.Scope);
            var assessment =new ArchitectureAssessmentTools(workspaces, new LocalProjectFilesFactory(), workingDirectory, options.Scope, audit);
            var assessmentPlan = new AssessmentPlanTools(workspaces, new LocalProjectFilesFactory(), workingDirectory, options.Scope, audit);
            // Os cenários de comportamento de um par: a leitura da paridade usa os mesmos armazenamentos do motor, e o par só aparece com os dois projetos no escopo.
            var parityDeclarations = new FileParityDeclarationStore(dataRoot);
            var parityObservations = new FileParityObservationStore(dataRoot);
            var parityScenarios = new ParityScenarioTools(workspaces, new LocalProjectFilesFactory(), workspace =>
            {
                var pairs = new Mariliz.Application.Analysis.Parity.ModernizationPairService(workspace, new FileModernizationPairStore(dataRoot), clock,
                    new Mariliz.Application.Analysis.Parity.ParitySpaceClient(runtime, dataRoot), new Mariliz.Application.Analysis.Parity.ParityMatchClient(runtime, dataRoot),
                    parityDeclarations, parityObservations);
                return new ParityReading(pairs, new Mariliz.Application.Analysis.Parity.ModernizationParityService(pairs, parityDeclarations,
                    new Mariliz.Application.Analysis.Parity.ParityStateClient(runtime, dataRoot), clock,
                    new Mariliz.Application.Analysis.Parity.ParityObservationReader(parityObservations, assessmentStore)));
            }, workingDirectory, options.Scope, audit);
            var modernization = new ModernizationPlanTools(workspaces, new LocalProjectFilesFactory(), workingDirectory, options.Scope,
                new FileModernizationApprovalStore(dataRoot), audit, clock);
            var design = new ProjectDesignTools(workspaces, new LocalProjectFilesFactory(), workingDirectory, options.Scope, audit);
            var scaffold = new ProjectScaffoldTools(workspaces, new LocalProjectFilesFactory(), workingDirectory, options.Scope, clock, audit);
            var theme = new DesignThemeTools(workspaces, new LocalProjectFilesFactory(), workingDirectory, options.Scope, audit);
            var workItem = new WorkItemContextTool(workspaces, workspace => LocalIntegrationHub.Create(dataRoot, workspace, clock, connectorTransport),
                workingDirectory, options.Scope, audit, clock);
            // A lista de tarefas é a da tela, montada como para a IDE (forIde): só fonte que libera o nível 'items'.
            var workItems = new WorkItemsTool(workspaces, workspace => LocalIntegrationHub.Create(dataRoot, workspace, clock, connectorTransport),
                (workspace, hub) => composition.Management(workspace, hub, forIde: true), workingDirectory, options.Scope, audit);
            // A entrega só lê a revisão que a pessoa já rodou na tela Qualidade e as decisões dela: o serviço de decisões entra só para a leitura.
            var reviewStore = new FileReviewStore(dataRoot);
            // O ambiente de uma tarefa é uma worktree: git, revisão e entrega leem a dela quando o git prova que é do projeto autorizado.
            var workingCopies = new WorkingCopyResolver(new SystemProcessRunner());
            var reviewChanges = new ReviewChangesTool(workspaces, authorizer => new CodeReviewService(authorizer,
                new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory()), reviewStore, clock, new LocalProjectFilesFactory(), audit),
                workingDirectory, options.Scope, workingCopies, worktree => TaskEnvironmentService.BaseCandidatesOf(dataRoot, worktree));
            var deliveryGit = new GitChangeReader(new SystemProcessRunner(), new LocalProjectFilesFactory());
            // A única ferramenta do MCP que executa código do projeto: roda só o que a pessoa autorizou na tela, na pasta do agente, e grava o que observou.
            var checkStore = new FileCheckStore(dataRoot);
            var checkProcesses = new SystemProcessRunner();
            var runChecks = new RunChecksTool(workspaces,
                authorizer => new CheckRunService(authorizer, checkStore, new QualityGateCatalog(new LocalProjectFilesFactory()),
                    new QualityGateRunner(checkProcesses, new QualityGateCatalog(new LocalProjectFilesFactory())), deliveryGit, clock, audit),
                workingDirectory, options.Scope, workingCopies);
            var delivery = new DeliveryCheckTool(workspaces, workspace => LocalIntegrationHub.Create(dataRoot, workspace, clock, connectorTransport), reviewStore,
                workspace => new ReviewDecisionService(workspace, reviewStore, clock, audit), workingDirectory, options.Scope, audit, deliveryGit.ReadWorkingTreeAsync, new LocalProjectFilesFactory(), workingCopies, deliveryGit, checkStore);
            // O git só é lido (status, diff, log, worktree list), pelo mesmo executor de processos do motor, na pasta autorizada ou na worktree provada dela.
            var gitChanges = new GitChangesTool(workspaces, new SystemProcessRunner(), workingDirectory, options.Scope, audit);
            var pullRequests = new PullRequestStatusTool(workspaces, workspace => LocalIntegrationHub.Create(dataRoot, workspace, clock, connectorTransport),
                workingDirectory, options.Scope, audit, clock);
            // O ciclo tarefa → pull request: o agente lê o estado da tarefa e registra o progresso dos passos dele no mesmo arquivo que o aplicativo usa
            // (a trava do store vale entre processos); nenhuma decisão passa por aqui.
            var cycleStore = new Mariliz.Infrastructure.Pipeline.FilePipelineStore(dataRoot);
            var cycle = new TaskCycleTools(workspaces,
                workspace => new Mariliz.Application.Pipeline.PipelineAgentPort(new Mariliz.Application.Pipeline.PipelineService(workspace, cycleStore, clock), new Mariliz.Application.Pipeline.PipelineTrail(audit)),
                workingDirectory, options.Scope, audit);
            // O andamento do agente na tarefa: o aviso explícito (spock_task_progress) e, a cada ferramenta chamada na pasta de um ambiente de tarefa, o sinal de vida.
            var activity = new Mariliz.Application.TaskEnvironments.AgentActivityService(
                new Mariliz.Application.TaskEnvironments.TaskEnvironmentService(
                    workspaces(), new SystemProcessRunner(), new LocalProjectFilesFactory(), new Mariliz.Infrastructure.LocalFileSystem(), dataRoot, clock),
                new SystemProcessRunner(), new Mariliz.Infrastructure.LocalFileSystem(), dataRoot, clock);
            var progress = new TaskProgressTool(workspaces, activity, workingDirectory, options.Scope, audit);
            var heartbeat = new Mariliz.Application.TaskEnvironments.AgentHeartbeat(activity, workingDirectory, TimeProvider.System);
            await new McpServer(BuildInfo.Version, [.. tools.Tools(), .. bootTool.Tools(), .. knowledgePropose.Tools(), .. contextDeliveries.Tools(), .. harnessRules.Tools(), .. qualityState.Tools(), .. reviewHistory.Tools(), .. systemQuality.Tools(), .. assessment.Tools(), .. assessmentPlan.Tools(), .. parityScenarios.Tools(), .. modernization.Tools(), .. design.Tools(), .. scaffold.Tools(), .. theme.Tools(), .. workItem.Tools(), .. workItems.Tools(), .. reviewChanges.Tools(), .. delivery.Tools(), .. iac.Tools(), .. gitChanges.Tools(), .. pullRequests.Tools(), .. cycle.Tools(), .. progress.Tools(), .. runChecks.Tools()], audit,
                () => new McpProjectResolver(workspaces(), workingDirectory, options.Scope).Current()?.ProjectId,
                // As leituras de nuvem dependem do que o projeto liberou: a lista é relida a cada tools/list e a IDE é avisada da mudança.
                liveTools: cloud.Tools,
                resources: contextResources,
                connection: connection,
                limits: McpLimits.FromEnvironment(Environment.GetEnvironmentVariable),
                onCall: heartbeat.Beat)
                .RunStdioAsync(ct);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            await session.CancelAsync();
            await runtime.ShutdownAsync();
        }
        return 0;
    }

    // Pasta sem spock.yaml: o primeiro passo do projeto novo. Sem id estável, a conexão enxerga só a cópia autorizada que contém a pasta, e só
    // com as ferramentas de design e scaffold (que leem); o resto do catálogo recusa e continua exigindo o Harness.
    private static async Task<int> RunNewProjectAsync(McpOptions options, CancellationToken ct)
    {
        var folder = options.ProjectDirectory!;
        var dataRoot = FileRunStore.DefaultDataRoot();
        var clock = new SystemClock();
        Func<WorkspaceAuthorizer> workspaces = () => LocalWorkspaces.Remembered(dataRoot);
        // Não derruba: a pasta pode ser autorizada no Spock depois, e o registro é relido a cada chamada.
        if (new McpProjectResolver(workspaces(), folder, options.Scope, folderOnly: true).Current() is null)
            Console.Error.WriteLine($"Aviso: a pasta {folder} não está autorizada no Spock nesta máquina; as ferramentas vão recusá-la até que esteja.");
        var connection = new McpConnection();
        var audit = new ConnectionAuditLog(new FileAuditLog(dataRoot, clock), connection);
        var design = new ProjectDesignTools(workspaces, new LocalProjectFilesFactory(), folder, options.Scope, audit, folderOnly: true);
        var scaffold = new ProjectScaffoldTools(workspaces, new LocalProjectFilesFactory(), folder, options.Scope, clock, audit, folderOnly: true);
        try
        {
            await new McpServer(BuildInfo.Version, [.. design.Tools(), .. scaffold.Tools()], audit,
                () => new McpProjectResolver(workspaces(), folder, options.Scope, folderOnly: true).Current()?.ProjectId,
                connection: connection,
                limits: McpLimits.FromEnvironment(Environment.GetEnvironmentVariable),
                newProjectOnly: true)
                .RunStdioAsync(ct);
        }
        catch (OperationCanceledException)
        {
        }
        return 0;
    }

    private static ModernizationParityReader ParityReader(WorkspaceAuthorizer workspace, string dataRoot, IClock clock, LoopbackAiRuntime runtime)
    {
        var declarations = new FileParityDeclarationStore(dataRoot);
        var pairs = new ModernizationPairService(workspace, new FileModernizationPairStore(dataRoot), clock, new ParitySpaceClient(runtime, dataRoot),
            new ParityMatchClient(runtime, dataRoot), declarations);
        return new ModernizationParityReader(pairs, new ModernizationParityService(pairs, declarations, new ParityStateClient(runtime, dataRoot), clock));
    }

    internal static string? DeclarationIn(string directory)
    {
        // Na mesma ordem da detecção do projeto: spock.yaml, depois o mariliz.yaml de um projeto anterior à troca de nome.
        foreach (var naming in Core.Policy.HarnessNaming.All)
        {
            var file = new FileInfo(Path.Combine(directory, naming.Declaration));
            try
            {
                if (file.Exists && file.Length <= 256 * 1024) return File.ReadAllText(file.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
        return null;
    }
}
