using Mariliz.Application.Databases;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.AiTools;
using Mariliz.Application.Analysis;
using Mariliz.Application.Audit;
using Mariliz.Application.Boot;
using Mariliz.Application.Cloud;
using Mariliz.Application.Iac;
using Mariliz.Application.Context;
using Mariliz.Application.Ideas;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Security;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Management.Assistant;
using Mariliz.Application.Management.Investigation;
using Mariliz.Application.Mcp;
using Mariliz.Application.Models;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Permissions;
using Mariliz.Application.Quality;
using Mariliz.Application.Reporting;
using Mariliz.Application.Routines;
using Mariliz.Application.Timeline;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Application.WorkspaceSession;
using Mariliz.Application.Scaffold;

namespace Mariliz.Application.Protocol;

// Pedidos que esperam rede ou modelo (ProtocolMethods.Slow) rodam fora do laço e respondem quando terminam, para o laço nunca ficar preso. Diagnósticos são de quem hospeda a sessão (stderr).
public sealed class EngineSession
{
    private readonly string _engineVersion;
    private readonly string[] _capabilities;
    private readonly WorkspaceAuthorizer? _workspace;
    private readonly WorkflowRequestHandler? _workflows;
    private readonly IntegrationRequestHandler? _integrations;
    private readonly RunTracker? _tracker;
    private readonly IErrorReporter _errors;
    private readonly Dictionary<string, IRequestHandler> _routes;
    private readonly CancellableRequests _cancellable = new();
    private readonly SemaphoreSlim _outputGate = new(1, 1);
    private readonly ChannelAuthenticator _channels;
    private readonly Mariliz.Application.Integrations.IAuditLog? _channelAudit;
    private int _deniedRecorded;
    private TextWriter? _output;

    public EngineSession(
        string engineVersion,
        IEnumerable<string>? capabilities = null,
        WorkspaceAuthorizer? workspace = null,
        ConfigureProjectService? configure = null,
        EventRelay? relay = null,
        RunTracker? tracker = null,
        WorkflowService? workflows = null,
        ModelGateway? models = null,
        RunQueries? runs = null,
        IntegrationHub? integrations = null,
        ManagementService? management = null,
        ManagementAssistant? assistant = null,
        TechnologyProfileService? profiles = null,
        ProjectKnowledgeService? knowledge = null,
        KnowledgeRefreshService? knowledgeRefresh = null,
        HarnessStatusService? harness = null,
        HarnessRevisionService? revisions = null,
        HarnessEvalService? harnessEvals = null,
        McpInventoryService? mcp = null,
        DecisionService? decisions = null,
        Registry.KnowledgeRegistryService? knowledgeRegistry = null,
        Registry.KnowledgeRepositoryService? knowledgeRepository = null,
        Registry.SharedKnowledgeService? sharedKnowledge = null,
        ModernizationService? modernization = null,
        Analysis.Parity.ModernizationPairService? modernizationPairs = null,
        Analysis.Parity.ModernizationParityService? modernizationParity = null,
        Analysis.Parity.ParityObservationService? modernizationObservation = null,
        Analysis.Parity.ModernizationGateService? modernizationGates = null,
        ScaffoldService? scaffold = null,
        ReportService? reports = null,
        ProjectTimelineService? timeline = null,
        Trace.ExecutionTraceService? traces = null,
        ProjectAuditService? audit = null,
        InvestigationService? investigation = null,
        PortfolioAssistant? portfolioAssistant = null,
        AiToolService? aiTools = null,
        AgentRunService? agents = null,
        IdeConnection? ide = null,
        ContextReviewService? contextReview = null,
        PromptBriefService? promptBrief = null,
        Context.ContextDeliveryReader? contextDeliveries = null,
        Context.ContextDeliveryEffect? contextDeliveryEffect = null,
        Context.TaskContextService? taskContext = null,
        Context.SearchExecutionReader? searchExecutions = null,
        Context.SearchEvalService? searchEvals = null,
        SecurityService? security = null,
        GitIgnoreService? gitIgnore = null,
        IdeaArchitectService? ideas = null,
        CloudHub? cloud = null,
        IacRuntimeService? terraform = null,
        IacOperationService? iacOperations = null,
        IacStateService? iacState = null,
        IacGenerationService? iacGeneration = null,
        IacCostService? iacCosts = null,
        IacDriftScheduler? iacSchedules = null,
        BootService? boot = null,
        Func<TaskBriefReader?>? taskBriefs = null,
        CodeReviewService? quality = null,
        ReviewDecisionService? qualityDecisions = null,
        Mariliz.Application.Quality.Checks.CheckAuthorizationService? qualityChecks = null,
        DatabaseConnectionService? databases = null,
        IdeDiagnosticsService? ideDiagnostics = null,
        IdeSetupService? ideSetup = null,
        PermissionRuleService? permissions = null,
        RoutineService? routines = null,
        WorkspaceSessionService? workspaceSessions = null,
        Conversation.ConversationTurnService? conversation = null,
        Mariliz.Application.WorkContext.WorkContextService? workContext = null,
        Mariliz.Application.WorkContext.BlockerInvestigator? blockers = null,
        Mariliz.Application.Readiness.TaskReadinessService? taskReadiness = null,
        Mariliz.Application.Settings.INotificationPreferenceStore? notifications = null,
        Mariliz.Application.Settings.ILocalePreferenceStore? locales = null,
        Mariliz.Application.Settings.IUpdatePreferenceStore? updatePrefs = null,
        Mariliz.Application.Settings.UpdateChecker? updates = null,
        IErrorReporter? errors = null,
        ProjectMapService? knowledgeMap = null,
        ProjectContentSearchService? knowledgeSearch = null,
        LocalModelService? localModels = null,
        Mariliz.Application.Quality.Assessment.QualityAssessmentService? qualityAssessment = null,
        Mariliz.Application.Quality.Assessment.AssessmentExecutionService? qualityExecution = null,
        Mariliz.Application.Quality.Assessment.AssessmentSurfaceService? qualitySurface = null,
        Mariliz.Application.Quality.Assessment.AssessmentPlanProposalService? qualityProposals = null,
        Mariliz.Application.Quality.Assessment.Data.TestDataService? qualityData = null,
        Mariliz.Application.Quality.Assessment.Package.AssessmentPackageService? qualityPackage = null,
        Mariliz.Application.Quality.Assessment.Package.EvidenceCommentService? qualityComments = null,
        Mariliz.Application.Quality.Assessment.Publication.AssessmentPublicationService? qualityPublication = null,
        Mariliz.Application.Quality.Assessment.AssessmentRegressionService? qualityRegression = null,
        Mariliz.Application.Quality.Assessment.AssessmentPanelService? qualityPanel = null,
        Mariliz.Application.Quality.Delivery.DeliveryEvaluationService? qualityDelivery = null,
        Mariliz.Application.TaskEnvironments.TaskEnvironmentService? taskEnvironments = null,
        Mariliz.Application.TaskEnvironments.AgentActivityService? agentActivity = null,
        Mariliz.Application.Repositories.RepositoryServices? repositories = null,
        Mariliz.Application.Planning.PlanningService? planning = null,
        Mariliz.Application.Pipeline.PipelineService? pipeline = null,
        Mariliz.Application.Pipeline.PipelineCycle? pipelineCycle = null,
        Mariliz.Application.Iteration.IterationService? iteration = null,
        Mariliz.Application.Learning.LessonService? learning = null,
        Mariliz.Application.Preflight.PreflightService? preflight = null,
        Mariliz.Application.Quality.Handoff.QaHandoffService? qualityHandoff = null,
        Mariliz.Application.PullRequestOps.PullRequestOpsService? pullRequestOps = null,
        Mariliz.Application.Integrations.AttachmentInsightService? attachmentInsights = null,
        ChannelAuthenticator? channels = null,
        Mariliz.Application.Integrations.IAuditLog? channelAudit = null,
        Context.ContextFocusService? contextFocus = null)
    {
        _engineVersion = engineVersion;
        _channels = channels ?? ChannelAuthenticator.InProcess();
        _channelAudit = channelAudit ?? integrations?.Audit;
        _errors = errors ?? NullErrorReporter.Instance;
        _workspace = workspace;
        _tracker = tracker;
        _workflows = workflows is null ? null : new WorkflowRequestHandler(workflows);
        _integrations = integrations is null ? null : new IntegrationRequestHandler(integrations);
        if (relay is not null) relay.Target = WriteEvent;

        // A ordem é a dos grupos anunciados em engine.hello.
        IRequestHandler?[] handlers =
        [
            configure is null ? null : new ConfigureRequestHandler(configure),
            _workflows,
            runs is null ? null : new RunRequestHandler(runs),
            models is null ? null : new ModelRequestHandler(models),
            localModels is null ? null : new LocalModelRequestHandler(localModels),
            _integrations,
            management is null ? null : new ManagementRequestHandler(management, assistant, reports, investigation, portfolioAssistant),
            integrations is null ? null : new PullRequestRequestHandler(integrations.PullRequests),
            decisions is null ? null : new DecisionRequestHandler(decisions),
            knowledgeRegistry is null ? null : new KnowledgeRegistryRequestHandler(knowledgeRegistry, knowledgeRepository),
            sharedKnowledge is null ? null : new SharedKnowledgeRequestHandler(sharedKnowledge),
            modernization is null ? null : new ModernizationRequestHandler(modernization),
            modernizationPairs is null ? null : new ModernizationPairRequestHandler(modernizationPairs),
            modernizationParity is null ? null : new ModernizationParityRequestHandler(modernizationParity),
            modernizationObservation is null ? null : new ModernizationObservationRequestHandler(modernizationObservation),
            modernizationGates is null ? null : new ModernizationGateRequestHandler(modernizationGates),
            scaffold is null ? null : new ScaffoldRequestHandler(scaffold),
            timeline is null ? null : new TimelineRequestHandler(timeline),
            traces is null ? null : new TraceRequestHandler(traces),
            audit is null ? null : new AuditRequestHandler(audit),
            aiTools is null ? null : new AiToolRequestHandler(aiTools),
            agents is null ? null : new AgentRequestHandler(agents),
            taskEnvironments is null ? null : new TaskEnvironmentRequestHandler(taskEnvironments, agentActivity),
            repositories is null ? null : new RepositoryRequestHandler(repositories),
            planning is null ? null : new PlanningRequestHandler(planning, pipelineCycle),
            pipeline is null ? null : new PipelineRequestHandler(pipeline, pipelineCycle),
            iteration is null ? null : new IterationRequestHandler(iteration),
            learning is null ? null : new LearningRequestHandler(learning),
            preflight is null ? null : new PreflightRequestHandler(preflight),
            attachmentInsights is null ? null : new AttachmentInsightRequestHandler(attachmentInsights),
            qualityHandoff is null ? null : new QualityHandoffRequestHandler(qualityHandoff),
            pullRequestOps is null ? null : new PullRequestOpsRequestHandler(pullRequestOps),
            ide is null ? null : new IdeRequestHandler(ide),
            ideDiagnostics is null ? null : new IdeDiagnosticsRequestHandler(ideDiagnostics),
            ideSetup is null ? null : new IdeSetupRequestHandler(ideSetup),
            contextReview is null && promptBrief is null && contextDeliveries is null && contextDeliveryEffect is null && taskContext is null && contextFocus is null
                ? null
                : new ContextRequestHandler(contextReview, promptBrief, contextDeliveries, taskContext, contextDeliveryEffect, contextFocus),
            searchExecutions is null ? null : new SearchRequestHandler(searchExecutions),
            searchEvals is null ? null : new SearchEvalRequestHandler(searchEvals),
            security is null ? null : new SecurityRequestHandler(security),
            gitIgnore is null ? null : new GitIgnoreRequestHandler(gitIgnore),
            ideas is null ? null : new IdeaRequestHandler(ideas),
            cloud is null ? null : new CloudRequestHandler(cloud),
            terraform is null || iacOperations is null || iacState is null || iacGeneration is null ? null
                : new IacRequestHandler(terraform, iacOperations, iacState, iacGeneration, iacCosts, iacSchedules),
            profiles is null ? null : new EngineeringRequestHandler(profiles, knowledge, knowledgeRefresh, harness, revisions, harnessEvals, mcp, knowledgeMap, knowledgeSearch),
            boot is null ? null : new BootRequestHandler(boot, workspace, taskBriefs, relay),
            quality is null || qualityDecisions is null ? null : new QualityRequestHandler(quality, qualityDecisions, integrations is null || workspace is null ? null : new ReviewItemService(workspace, integrations), pipeline, qualityChecks),
            qualityDelivery is null ? null : new DeliveryEvaluationRequestHandler(qualityDelivery),
            qualityAssessment is null || qualityExecution is null ? null : new QualityAssessmentRequestHandler(qualityAssessment, qualityExecution, qualitySurface, qualityProposals, qualityRegression, qualityPanel),
            qualityData is null || qualityExecution is null ? null : new QualityDataRequestHandler(qualityData, qualityExecution),
            qualityPackage is null || qualityComments is null ? null : new QualityPackageRequestHandler(qualityPackage, qualityComments),
            qualityPublication is null ? null : new QualityPublicationRequestHandler(qualityPublication),
            databases is null ? null : new DatabaseRequestHandler(databases),
            permissions is null ? null : new PermissionRequestHandler(permissions),
            routines is null ? null : new RoutineRequestHandler(routines),
            workspaceSessions is null ? null : new WorkspaceSessionRequestHandler(workspaceSessions),
            conversation is null ? null : new ConversationRequestHandler(conversation, relay),
            workContext is null || blockers is null ? null : new WorkContextRequestHandler(workContext, blockers),
            taskReadiness is null ? null : new TaskReadinessRequestHandler(taskReadiness),
            notifications is null || locales is null || updatePrefs is null || updates is null
                ? null
                : new SettingsRequestHandler(notifications, locales, updatePrefs, updates, engineVersion)
        ];
        var present = handlers.OfType<IRequestHandler>().ToArray();
        _routes = Routes(present);
        boot?.BindEngine(new HashSet<string>(_routes.Keys, StringComparer.Ordinal),
            (method, parameters, ct) => DispatchInternalAsync(ChannelIdentity.Boot, method, parameters, ct));
        // A conversa lê pelo mesmo despacho e com a mesma identidade do Boot (ADR-0020): o que é da pessoa é recusado lá.
        conversation?.BindEngine(new HashSet<string>(_routes.Keys, StringComparer.Ordinal),
            (method, parameters, ct) => DispatchInternalAsync(ChannelIdentity.Boot, method, parameters, ct));
        // As rotinas reutilizam o mesmo despacho de leituras Direct do Boot, com o papel do próprio motor.
        routines?.BindEngine((method, parameters, ct) => DispatchInternalAsync(ChannelIdentity.Routine, method, parameters, ct));
        _capabilities =
        [
            .. capabilities ?? [],
            .. workspace is null ? Array.Empty<string>() : [ProtocolMethods.AuthorizeWorkspace],
            .. present.Any(handler => handler.Methods.Any(ProtocolMethods.Cancellable.Contains)) ? [ProtocolMethods.ProgressCancel] : Array.Empty<string>(),
            .. present.SelectMany(handler => handler.Methods)
        ];
    }

    // Um método em dois grupos é erro de montagem: falha ao criar a sessão, não no primeiro pedido.
    private static Dictionary<string, IRequestHandler> Routes(IEnumerable<IRequestHandler> handlers)
    {
        var routes = new Dictionary<string, IRequestHandler>(StringComparer.Ordinal);
        foreach (var handler in handlers)
        {
            foreach (var method in handler.Methods) routes.Add(method, handler);
        }
        return routes;
    }

    // O Boot e as rotinas só chegam aqui com o método que a ficha do catálogo autoriza (leitura ou preparação); os próprios métodos do Boot ficam de fora.
    // Nenhum dos dois é a pessoa: um método só da pessoa é recusado aqui mesmo que um catálogo errado o oferecesse.
    internal async Task<JsonObject> DispatchInternalAsync(ChannelIdentity who, string method, JsonObject parameters, CancellationToken ct)
    {
        if (ProtocolMethods.Boot.Contains(method) || ProtocolMethods.Conversation.Contains(method) || !_routes.TryGetValue(method, out var handler))
            throw new EngineException(ProtocolErrorCodes.MethodNotFound, "Método desconhecido.");
        if (Denial(method, parameters, who) is { } reason)
        {
            RecordDenied(method, who, reason);
            throw new EngineException(ProtocolErrorCodes.ActorNotPermitted, DeniedMessage);
        }
        return await handler.HandleAsync(method, new RequestParams(parameters, who), ct);
    }

    public async Task RunAsync(TextReader input, TextWriter output, CancellationToken ct)
    {
        _output = output;
        // Os pedidos longos rodam fora do laço; só o laço mexe nesta lista.
        var inFlight = new List<Task>();
        using var inFlightCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var line = await input.ReadLineAsync(ct);
                if (line is null)
                {
                    // A entrada fechou: os pedidos que ainda esperam o modelo ou a rede (cada um com o seu prazo) são respondidos.
                    await Task.WhenAll(inFlight);
                    return;
                }

                // Alguns escritores de stdin (ex.: PowerShell 5.1) prefixam a primeira linha com um BOM UTF-8.
                line = line.TrimStart('\uFEFF');
                if (string.IsNullOrWhiteSpace(line)) continue;
                inFlight.RemoveAll(task => task.IsCompleted);

                var (request, error) = ParseRequest(line);
                if (request is null)
                {
                    await WriteLineAsync(error!.ToJsonString());
                    continue;
                }

                if (ProtocolMethods.Slow.Contains(request.Method))
                {
                    inFlight.Add(RespondAsync(request, inFlightCts.Token));
                    continue;
                }

                var (response, shutdown) = await ExecuteAsync(request, ct);
                await WriteLineAsync(response.ToJsonString());
                if (shutdown) return;
            }
        }
        finally
        {
            // Ao encerrar, o que ainda espera o modelo ou a rede é cancelado, e depois nenhuma execução fica rodando.
            await inFlightCts.CancelAsync();
            try { await Task.WhenAll(inFlight).WaitAsync(TimeSpan.FromSeconds(10)); }
            catch (Exception ex) when (ex is TimeoutException or OperationCanceledException) { }
            if (_tracker is not null) await _tracker.CancelAllAndWaitAsync(TimeSpan.FromSeconds(15));
            if (_workflows is not null) await _workflows.ShutdownAsync();
            if (_integrations is not null) await _integrations.ShutdownAsync();
        }
    }

    internal (JsonObject Response, bool Shutdown) Handle(string line) => HandleAsync(line, CancellationToken.None).GetAwaiter().GetResult();

    internal async Task<(JsonObject Response, bool Shutdown)> HandleAsync(string line, CancellationToken ct)
    {
        var (request, error) = ParseRequest(line);
        return request is null ? Reply(error!) : await ExecuteAsync(request, ct);
    }

    private sealed record Request(string Id, string Method, JsonObject? Params, string? Auth);

    // O envelope vem de fora: campo com tipo errado vira erro de protocolo, nunca exceção que derruba o processo.
    private static (Request? Request, JsonObject? Error) ParseRequest(string line)
    {
        // O id vai na resposta: sem ele quem correlaciona por id nunca recebe o erro e fica esperando até o prazo.
        if (Encoding.UTF8.GetByteCount(line) > ProtocolMessages.MaxMessageBytes)
            return (null, ProtocolMessages.Error(TryReadId(line), ProtocolErrorCodes.MessageTooLarge, "Mensagem acima do limite permitido."));

        var message = ParseObject(line);
        if (message is null)
            return (null, ProtocolMessages.Error(null, ProtocolErrorCodes.InvalidMessage, "A mensagem não é um objeto JSON válido."));

        var id = JsonRead.Text(message, "id");

        if (!(message["v"] is JsonValue version && version.TryGetValue<int>(out var number) && number == ProtocolMessages.Version))
            return (null, ProtocolMessages.Error(id, ProtocolErrorCodes.UnsupportedProtocol, "Versão de protocolo não suportada."));

        var method = JsonRead.Text(message, "method");
        if (JsonRead.Text(message, "kind") != "request" || id is null || method is null)
            return (null, ProtocolMessages.Error(id, ProtocolErrorCodes.InvalidMessage, "Requisição malformada."));

        // A credencial do canal é do envelope, não dos params: nenhum tratador a vê, e um texto longo demais ou que não é texto vale como ausente.
        var auth = JsonRead.Text(message, "auth") is { Length: <= ChannelAuthenticator.MaxCredentialChars } text ? text : null;
        return (new Request(id, method, message["params"] as JsonObject, auth), null);
    }

    private const int IdPrefixChars = 4096;
    private const int MaxIdLength = 200;

    // Só o começo da linha e só o "id" do nível de cima: uma mensagem grande demais não é lida inteira, e um "id" dentro dos params
    // (que vem depois do envelope, ou aninhado) não pode ser tomado pelo id do pedido.
    internal static string? TryReadId(string line)
    {
        var prefix = Encoding.UTF8.GetBytes(line[..Math.Min(line.Length, IdPrefixChars)]);
        var reader = new Utf8JsonReader(prefix, isFinalBlock: false, state: default);
        var depth = 0;
        string? property = null;
        try
        {
            while (reader.Read())
            {
                switch (reader.TokenType)
                {
                    case JsonTokenType.StartObject or JsonTokenType.StartArray:
                        depth++;
                        break;
                    case JsonTokenType.EndObject or JsonTokenType.EndArray:
                        depth--;
                        break;
                    case JsonTokenType.PropertyName when depth == 1:
                        property = reader.GetString();
                        break;
                    case JsonTokenType.String when depth == 1 && property == "id":
                        var id = reader.GetString();
                        return id is { Length: > 0 and <= MaxIdLength } ? id : null;
                }
            }
        }
        catch (JsonException)
        {
            // O começo não é JSON: não há id a devolver.
        }
        return null;
    }

    private async Task<(JsonObject Response, bool Shutdown)> ExecuteAsync(Request request, CancellationToken ct)
    {
        try
        {
            return await DispatchAsync(request, ct);
        }
        catch (ParamException ex)
        {
            return Reply(ProtocolMessages.Error(request.Id, ProtocolErrorCodes.InvalidParams, ex.Message));
        }
        catch (EngineException ex)
        {
            return Reply(ProtocolMessages.Error(request.Id, ex.Code, ex.Message));
        }
        catch (OperationCanceledException)
        {
            return Reply(ProtocolMessages.Error(request.Id, ProtocolErrorCodes.Cancelled, "A operação foi cancelada."));
        }
        catch (Exception ex)
        {
            // Fronteira de cada pedido: nenhuma falha de um pedido derruba a sessão (e com ela o motor).
            // O texto da exceção pode conter caminhos ou dados do projeto: só o tipo vai para o protocolo.
            if (UnexpectedFailures.IsUnexpected(ex)) _errors.Report(ex);
            return Reply(ProtocolMessages.Error(request.Id, ProtocolErrorCodes.InternalError, $"Falha interna ({ex.GetType().Name})."));
        }
    }

    // A escrita da resposta é serializada com as demais.
    private async Task RespondAsync(Request request, CancellationToken ct)
    {
        var (response, _) = await ExecuteAsync(request, ct);
        try { await WriteLineAsync(response.ToJsonString()); }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            // A saída já fechou (a interface foi embora): não há para quem responder.
        }
    }

    private async Task<(JsonObject Response, bool Shutdown)> DispatchAsync(Request request, CancellationToken ct)
    {
        var (id, method, parameters) = (request.Id, request.Method, request.Params);
        if (method == ProtocolMethods.Hello) return Reply(Hello(id, parameters, request.Auth));

        var channel = _channels.Identify(request.Auth);
        if (IsServed(method) && Denial(method, parameters, channel) is { } reason)
        {
            RecordDenied(method, channel, reason);
            return Reply(ProtocolMessages.Error(id, ProtocolErrorCodes.ActorNotPermitted, DeniedMessage));
        }

        return method switch
        {
            ProtocolMethods.Shutdown => (ProtocolMessages.Ok(id, new JsonObject()), true),
            ProtocolMethods.AuthorizeWorkspace when _workspace is not null => Reply(Authorize(id, parameters)),
            ProtocolMethods.RuntimeHealth when _workflows is not null => Reply(Health(id)),
            ProtocolMethods.ProgressCancel => Reply(Cancel(id, parameters, channel)),
            _ when ProtocolMethods.Cancellable.Contains(method) && _routes.TryGetValue(method, out var handler)
                && JsonRead.Text(parameters, "progressId") is { } progressId && CancellableRequests.IsValidId(progressId) =>
                Reply(ProtocolMessages.Ok(id, await _cancellable.RunAsync(channel, progressId, ct,
                    token => handler.HandleAsync(method, new RequestParams(parameters, channel), token)))),
            _ when _routes.TryGetValue(method, out var handler) =>
                Reply(ProtocolMessages.Ok(id, await handler.HandleAsync(method, new RequestParams(parameters, channel), ct))),
            _ => Reply(ProtocolMessages.Error(id, ProtocolErrorCodes.MethodNotFound, "Método desconhecido."))
        };
    }

    private const string DeniedMessage = "Esta ação é só da pessoa, pela interface do Spock: o canal deste pedido não é o dela.";

    // Um método que o motor nem serve continua dando METHOD_NOT_FOUND, para quem for.
    private bool IsServed(string method) =>
        method == ProtocolMethods.Shutdown
        || (method == ProtocolMethods.AuthorizeWorkspace && _workspace is not null)
        || (method == ProtocolMethods.RuntimeHealth && _workflows is not null)
        || method == ProtocolMethods.ProgressCancel
        || _routes.ContainsKey(method);

    // O papel do canal decide; o "actor" do pedido só é conferido contra ele: declarar outro ator é tentativa de forjar, e é recusado.
    private static string? Denial(string method, JsonObject? parameters, ChannelIdentity channel)
    {
        if (MethodRoles.Required(method) == MethodRoles.Person && !channel.IsPerson) return channel.Why ?? "person_required";
        if (parameters?["actor"] is JsonValue claimed && claimed.TryGetValue<string>(out var actor) && !string.IsNullOrWhiteSpace(actor)
            && !string.Equals(actor, channel.Actor, StringComparison.Ordinal))
            return "actor_mismatch";
        return null;
    }

    // Só método, canal e motivo vão para a trilha: os parâmetros do pedido e a credencial nunca. Passado o teto, uma linha avisa que o resto foi omitido.
    private const int MaxDeniedRecords = 50;

    private void RecordDenied(string method, ChannelIdentity channel, string reason)
    {
        if (_channelAudit is null) return;
        var number = Interlocked.Increment(ref _deniedRecorded);
        if (number > MaxDeniedRecords + 1) return;
        var detail = number > MaxDeniedRecords
            ? new JsonObject { ["suppressed"] = true, ["limit"] = MaxDeniedRecords }
            : new JsonObject
            {
                ["method"] = method.Length <= 80 ? method : method[..80], ["channel"] = channel.Channel, ["role"] = channel.Role,
                ["required"] = MethodRoles.Required(method), ["reason"] = reason
            };
        try
        {
            _channelAudit.Record(Mariliz.Application.Audit.AuditActions.ChannelDenied, detail);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A trilha é complemento: perdê-la não muda a recusa.
        }
    }

    private JsonObject Cancel(string id, JsonObject? parameters, ChannelIdentity channel)
    {
        var progressId = JsonRead.Text(parameters, "progressId");
        if (!CancellableRequests.IsValidId(progressId))
            return ProtocolMessages.Error(id, ProtocolErrorCodes.InvalidParams, "'progressId' precisa ter até 64 caracteres entre letras, números, '-' e '_'.");
        return ProtocolMessages.Ok(id, new JsonObject { ["cancelled"] = _cancellable.Cancel(channel, progressId!) });
    }

    private JsonObject Health(string id) =>
        ProtocolMessages.Ok(id, new JsonObject
        {
            ["engine"] = "ready",
            ["aiRuntime"] = _workflows!.AiRuntimeStatus()
        });

    private static (JsonObject Response, bool Shutdown) Reply(JsonObject response) => (response, false);

    private static JsonObject? ParseObject(string line)
    {
        try { return JsonNode.Parse(line) as JsonObject; }
        catch (JsonException) { return null; }
    }

    private void WriteEvent(string runId, int seq, string type, JsonObject data, DateTimeOffset at) =>
        // Eventos vêm de outras threads; a escrita é serializada com as respostas.
        WriteLineAsync(ProtocolMessages.Event(runId, seq, type, data, at).ToJsonString()).GetAwaiter().GetResult();

    private async Task WriteLineAsync(string json)
    {
        var output = _output;
        if (output is null) return;

        await _outputGate.WaitAsync();
        try
        {
            await output.WriteLineAsync(json);
            await output.FlushAsync();
        }
        finally { _outputGate.Release(); }
    }

    private JsonObject Hello(string id, JsonObject? parameters, string? auth)
    {
        if (parameters?["protocol"] is not JsonArray offered || parameters["hostVersion"] is null)
            return ProtocolMessages.Error(id, ProtocolErrorCodes.InvalidParams, "Parâmetros de engine.hello inválidos.");

        if (!offered.Any(n => n is JsonValue v && v.TryGetValue<int>(out var version) && version == ProtocolMessages.Version))
            return ProtocolMessages.Error(id, ProtocolErrorCodes.UnsupportedProtocol, "Nenhuma versão de protocolo em comum.");

        // O hello é onde a credencial do canal da pessoa nasce; o resultado diz qual papel o motor reconheceu, para o host falhar alto se não foi o da pessoa.
        var channel = _channels.Bind(auth);
        if (channel.Why == "credential_invalid") RecordDenied(ProtocolMethods.Hello, channel, channel.Why);

        return ProtocolMessages.Ok(id, new JsonObject
        {
            ["protocol"] = ProtocolMessages.Version,
            ["engineVersion"] = _engineVersion,
            ["channel"] = new JsonObject { ["role"] = channel.Role, ["channel"] = channel.Channel },
            ["capabilities"] = new JsonArray(_capabilities.Select(c => (JsonNode)JsonValue.Create(c)!).ToArray()),
            // Em segundos. O host passa a esperar isso por esses métodos; o resto fica com o padrão dele.
            ["deadlines"] = new JsonObject(ProtocolDeadlines.ByMethod
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => KeyValuePair.Create(entry.Key, (JsonNode?)JsonValue.Create((int)entry.Value.TotalSeconds))))
        });
    }

    private JsonObject Authorize(string id, JsonObject? parameters)
    {
        if (parameters?["path"] is not JsonValue pathNode || !pathNode.TryGetValue<string>(out var path))
            return ProtocolMessages.Error(id, ProtocolErrorCodes.InvalidParams, "Parâmetros de workspace.authorize inválidos.");

        var result = _workspace!.Authorize(path);
        if (result.Project is { } project)
        {
            return ProtocolMessages.Ok(id, new JsonObject
            {
                ["projectId"] = project.ProjectId, ["displayName"] = project.DisplayName, ["displayPath"] = project.DisplayPath
            });
        }

        return result.Error switch
        {
            WorkspaceError.NotFound => ProtocolMessages.Error(id, ProtocolErrorCodes.PathNotFound, "A pasta escolhida não foi encontrada."),
            WorkspaceError.NotAllowed => ProtocolMessages.Error(id, ProtocolErrorCodes.PathNotAllowed, "Escolha a pasta de um projeto, não a raiz de uma unidade."),
            _ => ProtocolMessages.Error(id, ProtocolErrorCodes.PathNotReadable, "Não há permissão para ler a pasta escolhida.")
        };
    }
}
