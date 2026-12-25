namespace Mariliz.Application.Protocol;

public static class ProtocolMethods
{
    public const string Hello = "engine.hello";
    public const string Shutdown = "engine.shutdown";
    public const string AuthorizeWorkspace = "workspace.authorize";

    public const string Discover = "project.discover";
    public const string ProjectArchitecture = "project.architecture";
    public const string Plan = "harness.plan";
    public const string Apply = "harness.apply";
    public const string Validate = "harness.validate";
    public const string Revert = "harness.revert";
    public const string Runs = "harness.runs";
    public const string Snapshot = "run.snapshot";
    public const string Cancel = "run.cancel";
    public const string RunList = "run.list";
    public const string RunDetail = "run.detail";
    public const string RunUsage = "run.usage";
    public const string RunOutcomes = "run.outcomes";
    public const string RunLink = "run.link";
    public const string RunUnlink = "run.unlink";
    public const string RunLinked = "run.linked";

    public const string WorkflowStart = "workflow.start";
    public const string WorkflowResume = "workflow.resume";
    public const string RuntimeHealth = "runtime.health";

    public const string ModelStatus = "model.status";
    public const string ModelSave = "model.save";
    public const string ModelRemove = "model.remove";
    public const string ModelDefault = "model.default";
    public const string ModelConnection = "model.connection";
    public const string ModelTest = "model.test";
    public const string ModelPurpose = "model.purpose";
    public const string ModelBudget = "model.budget";
    public const string LocalModelStatus = "localmodel.status";
    public const string LocalModelPull = "localmodel.pull";
    public const string LocalModelCancel = "localmodel.cancel";
    public const string LocalModelRemove = "localmodel.remove";
    public const string LocalModelActivate = "localmodel.activate";
    public const string LocalModelSetAiProfile = "localmodel.setAiProfile";

    public const string IntegrationCatalog = "integration.catalog";
    public const string ConnectionList = "connection.list";
    public const string ConnectionCreate = "connection.create";
    public const string ConnectionTest = "connection.test";
    public const string ConnectionRotate = "connection.rotate";
    public const string ConnectionDisconnect = "connection.disconnect";
    public const string ConnectionRemove = "connection.remove";
    public const string ConnectionReach = "connection.reach";
    public const string ConnectionOAuthBegin = "connection.oauth.begin";
    public const string ConnectionOAuthCancel = "connection.oauth.cancel";
    public const string IntegrationList = "integration.list";
    public const string IntegrationLink = "integration.link";
    public const string IntegrationConfigure = "integration.configure";
    public const string IntegrationUnlink = "integration.unlink";
    public const string IntegrationSync = "integration.sync";
    public const string IntegrationHistory = "integration.history";
    public const string IntegrationWorkItemPrepare = "integration.workitem.prepare";
    public const string IntegrationPreflight = "integration.preflight";
    public const string IntegrationAttachmentInterpret = "integration.attachment.interpret";
    public const string IntegrationAttachmentGet = "integration.attachment.get";
    public const string IntegrationAttachmentList = "integration.attachment.list";
    public const string ManagementPortfolio = "management.portfolio";
    public const string ManagementMetrics = "management.metrics";
    public const string ManagementForecast = "management.forecast";
    public const string ManagementRisks = "management.risks";
    public const string ManagementMilestones = "management.milestones";
    public const string ManagementWorkItems = "management.workitems";
    public const string ManagementTaskDelivery = "management.taskdelivery";
    public const string ManagementRiskHistory = "management.riskhistory";
    public const string ManagementPullRequestDetail = "management.pullrequest.detail";
    public const string ManagementReport = "management.report";
    public const string ManagementEvidence = "management.evidence";
    public const string ManagementAsk = "management.ask";
    public const string ManagementInvestigate = "management.investigate";
    public const string ManagementPortfolioEvidence = "management.portfolioevidence";
    public const string ManagementPortfolioAsk = "management.portfolioask";
    public const string DecisionRecord = "decision.record";
    public const string ModernizationPlan = "modernization.plan";
    public const string ModernizationDecide = "modernization.decide";
    public const string ModernizationGates = "modernization.gates";
    public const string ModernizationComplete = "modernization.complete";
    public const string ModernizationDestinationGet = "modernization.destination.get";
    public const string ModernizationDestinationRecord = "modernization.destination.record";
    public const string ModernizationPairList = "modernization.pair.list";
    public const string ModernizationPairCreate = "modernization.pair.create";
    public const string ModernizationPairRemove = "modernization.pair.remove";
    public const string ModernizationPairState = "modernization.pair.state";
    public const string ModernizationParityGet = "modernization.parity.get";
    public const string ModernizationParityCompute = "modernization.parity.compute";
    public const string ModernizationParityDeclare = "modernization.parity.declare";
    public const string ModernizationParityObservation = "modernization.parity.observation";
    public const string ModernizationParityObserve = "modernization.parity.observe";
    public const string DecisionList = "decision.list";
    public const string DecisionGet = "decision.get";
    public const string KnowledgeRegistryPropose = "knowledge.registry.propose";
    public const string KnowledgeRegistryList = "knowledge.registry.list";
    public const string KnowledgeRegistryGet = "knowledge.registry.get";
    public const string KnowledgeRegistryApprove = "knowledge.registry.approve";
    public const string KnowledgeRegistryReject = "knowledge.registry.reject";
    public const string KnowledgeRegistryInvalidate = "knowledge.registry.invalidate";
    public const string KnowledgeRegistryPublishPlan = "knowledge.registry.publish.plan";
    public const string KnowledgeRegistryPublish = "knowledge.registry.publish";
    public const string KnowledgeRegistryUnpublish = "knowledge.registry.unpublish";
    public const string KnowledgeRegistryRepository = "knowledge.registry.repository";
    public const string KnowledgeRegistryImport = "knowledge.registry.import";
    public const string KnowledgeSharedCheck = "knowledge.shared.check";
    public const string KnowledgeSharedPromote = "knowledge.shared.promote";
    public const string KnowledgeSharedDemote = "knowledge.shared.demote";
    public const string KnowledgeSharedList = "knowledge.shared.list";
    public const string KnowledgeSharedGet = "knowledge.shared.get";
    public const string KnowledgeSharedConsumption = "knowledge.shared.consumption";
    public const string KnowledgeSharedConsume = "knowledge.shared.consume";
    public const string EngineeringProfile = "engineering.profile";
    public const string EngineeringAnalyze = "engineering.analyze";
    public const string EngineeringKnowledge = "engineering.knowledge";
    public const string EngineeringKnowledgeRefresh = "engineering.knowledge.refresh";
    public const string EngineeringKnowledgeRefreshStatus = "engineering.knowledge.refresh.status";
    public const string EngineeringKnowledgeMap = "engineering.knowledge.map";
    public const string EngineeringKnowledgeGraph = "engineering.knowledge.graph";
    public const string EngineeringKnowledgeSeries = "engineering.knowledge.series";
    public const string EngineeringKnowledgeReach = "engineering.knowledge.reach";
    public const string EngineeringKnowledgeSearch = "engineering.knowledge.search";
    public const string EngineeringKnowledgeExcerpts = "engineering.knowledge.excerpts";
    public const string EngineeringHarness = "engineering.harness";
    public const string EngineeringRevisions = "engineering.revisions";
    public const string EngineeringHarnessEvals = "engineering.harness_evals";
    public const string EngineeringWorkContext = "engineering.work_context";
    public const string EngineeringBlockers = "engineering.blockers";
    public const string TaskReadinessGet = "task.readiness.get";
    public const string TaskReadinessEvaluate = "task.readiness.evaluate";
    public const string TaskReadinessAnswer = "task.readiness.answer";
    public const string TaskReadinessDismiss = "task.readiness.dismiss";
    public const string TaskReadinessTicketPreview = "task.readiness.ticket.preview";
    public const string TaskReadinessTicketRegister = "task.readiness.ticket.register";
    public const string EngineeringMcp = "engineering.mcp";
    public const string EngineeringPolicy = "engineering.policy";
    public const string EngineeringCatalog = "engineering.catalog";
    public const string TimelineRead = "timeline.read";
    public const string TimelineTraces = "timeline.traces";
    public const string AuditRead = "audit.read";
    public const string AiToolList = "aitool.list";
    public const string AgentRun = "agent.run";
    public const string AgentRuntimeDescribe = "agent.runtime.describe";
    public const string TaskEnvironmentStatus = "taskenv.status";
    public const string TaskEnvironmentHarness = "taskenv.harness";
    public const string TaskEnvironmentIntelligence = "taskenv.intelligence";
    public const string TaskEnvironmentAgent = "taskenv.agent";
    public const string RepositoryResolve = "repo.resolve";
    public const string RepositoryPrepare = "repo.prepare";
    public const string RepositoryCatalog = "repo.catalog";
    public const string RepositoryWorkspaces = "repo.workspaces";
    public const string RepositoryDiscard = "repo.discard";
    public const string RepositoryCleanup = "repo.cleanup";
    public const string RepositoryAutoCleanup = "repo.autocleanup";
    public const string IdeConnection = "ide.connection";
    public const string IdeDiagnostics = "ide.diagnostics";
    public const string IdeConfigure = "ide.configure";
    public const string ContextReview = "context.review";
    public const string ContextPromptBrief = "context.promptBrief";
    public const string ContextDeliveriesList = "context.deliveries.list";
    public const string ContextDeliveriesGet = "context.deliveries.get";
    public const string ContextDeliveriesEffect = "context.deliveries.effect";
    public const string ContextTaskContext = "context.taskContext";

    // O texto que abre a pergunta sobre uma região do mapa: caminhos, contagens e o impacto; só a tela o pede, e só lê o índice.
    public const string ContextFocus = "context.focus";
    public const string SearchExecutionsList = "search.executions.list";
    public const string SearchExecutionsGet = "search.executions.get";
    public const string SearchExecutionsSummary = "search.executions.summary";
    public const string SearchExecutionsClear = "search.executions.clear";
    public const string SearchPreferencesGet = "search.preferences.get";
    public const string SearchPreferencesSet = "search.preferences.set";
    public const string SearchEvalsDataset = "search.evals.dataset";
    public const string SearchEvalsRun = "search.evals.run";
    public const string SearchEvalsRunsList = "search.evals.runs.list";
    public const string SearchEvalsRunsGet = "search.evals.runs.get";
    public const string SearchEvalsClear = "search.evals.clear";
    public const string SecurityScan = "security.scan";
    public const string SecurityPlan = "security.plan";
    public const string SecurityFix = "security.fix";
    public const string GitIgnorePlan = "gitignore.plan";
    public const string GitIgnoreApply = "gitignore.apply";
    public const string IdeaDraft = "idea.draft";
    public const string IdeaPlan = "idea.plan";
    public const string IdeaSave = "idea.save";
    public const string ProjectDesign = "project.design";
    public const string ProjectScaffold = "project.scaffold";
    public const string CloudCatalog = "cloud.catalog";
    public const string CloudList = "cloud.list";
    public const string CloudCreate = "cloud.create";
    public const string CloudValidate = "cloud.validate";
    public const string CloudPermissions = "cloud.permissions";
    public const string CloudRemove = "cloud.remove";
    public const string CloudLinks = "cloud.links";
    public const string CloudLink = "cloud.link";
    public const string CloudConfigure = "cloud.configure";
    public const string CloudUnlink = "cloud.unlink";
    public const string CloudRead = "cloud.read";
    public const string CloudLoginBegin = "cloud.login.begin";
    public const string CloudLoginCancel = "cloud.login.cancel";
    public const string IacRuntimeStatus = "iac.runtime.status";
    public const string IacRuntimeOffer = "iac.runtime.offer";
    public const string IacRuntimeInstall = "iac.runtime.install";
    public const string IacRuntimeDecline = "iac.runtime.decline";
    public const string IacRuntimeRemove = "iac.runtime.remove";
    public const string IacRuntimeAdopt = "iac.runtime.adopt";
    public const string IacRuntimePin = "iac.runtime.pin";
    public const string IacLayout = "iac.layout";
    public const string IacValidate = "iac.validate";
    public const string IacPlan = "iac.plan";
    public const string IacOperations = "iac.operations";
    public const string IacOperation = "iac.operation";
    public const string IacApply = "iac.apply";
    public const string IacState = "iac.state";
    public const string IacStateResources = "iac.state.resources";
    public const string IacStateUnlock = "iac.state.unlock";
    public const string IacBootstrapPlan = "iac.bootstrap.plan";
    public const string IacBootstrapSave = "iac.bootstrap.save";
    public const string IacArchitectDraft = "iac.architect.draft";
    public const string IacArchitectProposal = "iac.architect.proposal";
    public const string IacGenerateOptions = "iac.generate.options";
    public const string IacGeneratePlan = "iac.generate.plan";
    public const string IacGenerateSave = "iac.generate.save";
    public const string IacDrift = "iac.drift";
    public const string IacCostEstimate = "iac.cost.estimate";
    public const string IacCostPlan = "iac.cost.plan";
    public const string IacDriftSchedule = "iac.drift.schedule";
    public const string IacDriftScheduleSet = "iac.drift.schedule.set";
    public const string BootStart = "boot.start";
    public const string BootProject = "boot.project";
    public const string BootResume = "boot.resume";
    public const string BootList = "boot.list";
    public const string BootDetail = "boot.detail";
    public const string BootCapabilities = "boot.capabilities";
    public const string WorkspaceSessionRead = "workspace.session.read";
    public const string WorkspaceSessionAppend = "workspace.session.append";
    public const string WorkspaceSessionList = "workspace.session.list";
    public const string WorkspaceSessionCreate = "workspace.session.create";
    public const string WorkspaceSessionRename = "workspace.session.rename";
    public const string WorkspaceSessionArchive = "workspace.session.archive";
    public const string WorkspaceSessionDelete = "workspace.session.delete";
    public const string ConversationTurn = "conversation.turn";
    public const string ProgressCancel = "progress.cancel";
    public const string QualityReviewStart = "quality.review.start";
    public const string QualityReviewList = "quality.review.list";
    public const string QualityReviewDetail = "quality.review.detail";
    public const string QualityGatesList = "quality.gates.list";
    public const string QualityReviewBrief = "quality.review.brief";
    public const string QualityFindingDecide = "quality.finding.decide";
    public const string QualityChecksList = "quality.checks.list";
    public const string QualityChecksAuthorize = "quality.checks.authorize";
    public const string QualityChecksRevoke = "quality.checks.revoke";
    public const string QualityDeliveryDecide = "quality.delivery.decide";
    public const string QualityItemList = "quality.item.list";
    public const string QualityItemCriteria = "quality.item.criteria";
    public const string QualityDeliveryEvaluate = "quality.delivery.evaluate";
    public const string QualityAssessmentCreate = "quality.assessment.create";
    public const string QualityAssessmentCheck = "quality.assessment.check";
    public const string QualityAssessmentList = "quality.assessment.list";
    public const string QualityAssessmentDetail = "quality.assessment.detail";
    public const string QualityAssessmentCredentialsSet = "quality.assessment.credentials.set";
    public const string QualityAssessmentCredentialsDiscard = "quality.assessment.credentials.discard";
    public const string QualityAssessmentCancel = "quality.assessment.cancel";
    public const string QualityAssessmentRemove = "quality.assessment.remove";
    public const string QualityAssessmentPlanSet = "quality.assessment.plan.set";
    public const string QualityAssessmentPlanGet = "quality.assessment.plan.get";
    public const string QualityAssessmentPlanProposal = "quality.assessment.plan.proposal";
    public const string QualityAssessmentRun = "quality.assessment.run";
    public const string QualityAssessmentExecution = "quality.assessment.execution";
    public const string QualityAssessmentFrame = "quality.assessment.frame";
    public const string QualityAssessmentPause = "quality.assessment.pause";
    public const string QualityAssessmentEvidenceImage = "quality.assessment.evidence.image";
    // O pacote para levar para fora do Spock e o comentário da pessoa sobre uma evidência (fase 5 da avaliação).
    public const string QualityPackagePreview = "quality.assessment.package.preview";
    public const string QualityPackageExport = "quality.assessment.package.export";
    public const string QualityEvidenceComments = "quality.assessment.evidence.comments";
    public const string QualityEvidenceCommentSet = "quality.assessment.evidence.comment.set";
    public const string QualityAssessmentReport = "quality.assessment.report";
    public const string QualityAssessmentHistory = "quality.assessment.history";
    public const string QualityAssessmentMapScan = "quality.assessment.map.scan";
    public const string QualityAssessmentMapGet = "quality.assessment.map.get";
    public const string QualityAssessmentMapObserve = "quality.assessment.map.observe";
    public const string QualityAssessmentRegression = "quality.assessment.regression";
    // Publicar o resultado no Jira (fase 8 da avaliação). Só a interface chama: a prévia e a confirmação são da pessoa, e nenhum destes entra no Boot nem no MCP.
    public const string QualityPublicationTargets = "quality.publication.targets";
    public const string QualityPublicationPreview = "quality.publication.preview";
    public const string QualityPublicationConfirm = "quality.publication.confirm";
    public const string QualityPublicationList = "quality.publication.list";
    // A passagem da tarefa implementada para o QA: detecta na worktree, prepara o handoff, confere o ambiente e liga o relatório à tarefa.
    public const string QualityHandoffPrepare = "quality.handoff.prepare";
    public const string QualityHandoffGet = "quality.handoff.get";
    public const string QualityHandoffEnvironment = "quality.handoff.environment";
    public const string QualityHandoffReport = "quality.handoff.report";
    // Dados de teste (T6): marcar o banco de teste, o plano de dados, o inventário e a limpeza. Só a interface escreve; nada disto entra no Boot nem no MCP.
    public const string QualityDataGet = "quality.assessment.data.get";
    public const string QualityDataTargetSet = "quality.assessment.data.target.set";
    public const string QualityDataTargetClear = "quality.assessment.data.target.clear";
    public const string QualityDataCredentialsSet = "quality.assessment.data.credentials.set";
    public const string QualityDataCredentialsDiscard = "quality.assessment.data.credentials.discard";
    public const string QualityDataSchema = "quality.assessment.data.schema";
    public const string QualityDataPlanSet = "quality.assessment.data.plan.set";
    public const string QualityDataPlanClear = "quality.assessment.data.plan.clear";
    public const string QualityDataCleanup = "quality.assessment.data.cleanup";

    public const string DatabaseList = "database.list";
    public const string DatabaseSave = "database.save";
    public const string DatabaseRemove = "database.remove";
    public const string DatabaseCheck = "database.check";
    public const string DatabaseQuery = "database.query";
    public const string DatabaseSchema = "database.schema";
    public const string DatabaseExplain = "database.explain";

    public const string PermissionRuleList = "permission.rule.list";
    public const string PermissionRuleAdd = "permission.rule.add";
    public const string PermissionRuleRevoke = "permission.rule.revoke";

    public const string RoutineList = "routine.list";
    public const string RoutineGet = "routine.get";
    public const string RoutineSave = "routine.save";
    public const string RoutineDelete = "routine.delete";
    public const string RoutineDuplicate = "routine.duplicate";
    public const string RoutineSetEnabled = "routine.setEnabled";
    public const string RoutineRun = "routine.run";
    public const string RoutineTemplates = "routine.templates";
    public const string RoutineStepCatalog = "routine.steps.catalog";
    public const string RoutineFromTemplate = "routine.fromTemplate";

    public const string SettingsNotificationsGet = "settings.notifications.get";
    public const string SettingsNotificationsSet = "settings.notifications.set";
    public const string SettingsLocaleGet = "settings.locale.get";
    public const string SettingsLocaleSet = "settings.locale.set";
    public const string SettingsUpdatesGet = "settings.updates.get";
    public const string SettingsUpdatesSet = "settings.updates.set";
    public const string SettingsUpdatesCheck = "settings.updates.check";
    public const string PlanningAnalyze = "planning.analyze";
    public const string PlanningAdjust = "planning.adjust";
    public const string PlanningGet = "planning.get";
    public const string PlanningVersions = "planning.versions";
    public const string PlanningApprove = "planning.approve";
    public const string PipelineTaskCreate = "pipeline.task.create";
    public const string PipelineTaskGet = "pipeline.task.get";
    public const string PipelineTaskList = "pipeline.task.list";
    public const string PipelineTaskAdvance = "pipeline.task.advance";
    public const string PipelineTaskRegister = "pipeline.task.register";
    public const string PipelineTaskSkip = "pipeline.task.skip";
    public const string PipelineTaskReopen = "pipeline.task.reopen";
    public const string PipelineTaskOpen = "pipeline.task.open";
    public const string PipelineTaskSync = "pipeline.task.sync";
    public const string PipelineTaskHandoff = "pipeline.task.handoff";
    public const string PipelineDecisionApprove = "pipeline.decision.approve";
    public const string PipelineDecisionRequestChanges = "pipeline.decision.requestChanges";
    public const string PipelineDecisionReject = "pipeline.decision.reject";
    public const string PipelineDecisionAnalyze = "pipeline.decision.analyze";
    public const string PipelineDecisionGet = "pipeline.decision.get";
    public const string ManagementPullRequestPrepare = "management.pullrequest.prepare";
    public const string ManagementPullRequestConfirm = "management.pullrequest.confirm";
    public const string ManagementPullRequestCancel = "management.pullrequest.cancel";
    public const string LearningLessonPropose = "learning.lesson.propose";
    public const string LearningLessonEvaluate = "learning.lesson.evaluate";
    public const string LearningLessonVersion = "learning.lesson.version";
    public const string LearningLessonPromote = "learning.lesson.promote";
    public const string LearningLessonReject = "learning.lesson.reject";
    public const string LearningLessonGet = "learning.lesson.get";
    public const string LearningLessonList = "learning.lesson.list";

    public static readonly IReadOnlyList<string> Configure =
        [Discover, ProjectArchitecture, Plan, Apply, Validate, Revert, Runs];

    public static readonly IReadOnlyList<string> RunControl = [Snapshot, Cancel, RunList, RunDetail, RunUsage, RunOutcomes, RunLink, RunUnlink, RunLinked];

    public static readonly IReadOnlyList<string> Workflow = [WorkflowStart, WorkflowResume];

    public static readonly IReadOnlyList<string> Model = [ModelStatus, ModelSave, ModelRemove, ModelDefault, ModelConnection, ModelTest, ModelPurpose, ModelBudget];

    // Só a interface chama: instalar e escolher o modelo local é ação da pessoa na tela, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> LocalModel =
        [LocalModelStatus, LocalModelPull, LocalModelCancel, LocalModelRemove, LocalModelActivate, LocalModelSetAiProfile];

    public static readonly IReadOnlyList<string> Integrations =
    [
        IntegrationCatalog, ConnectionList, ConnectionCreate, ConnectionTest, ConnectionRotate, ConnectionDisconnect, ConnectionRemove, ConnectionReach,
        ConnectionOAuthBegin, ConnectionOAuthCancel,
        IntegrationList, IntegrationLink, IntegrationConfigure, IntegrationUnlink, IntegrationSync, IntegrationHistory,
        IntegrationWorkItemPrepare
    ];

    public static readonly IReadOnlyList<string> Management = [ManagementPortfolio, ManagementMetrics, ManagementForecast, ManagementRisks, ManagementRiskHistory, ManagementMilestones, ManagementWorkItems, ManagementTaskDelivery, ManagementReport, ManagementEvidence, ManagementAsk, ManagementInvestigate, ManagementPortfolioEvidence, ManagementPortfolioAsk];

    // Lê o pull request no provedor, ao vivo e só leitura: fica fora de Management porque quem responde é o hub de integrações, não o ManagementService.
    public static readonly IReadOnlyList<string> PullRequest = [ManagementPullRequestDetail];

    // Só a interface chama: conferir o que uma execução vai precisar é leitura, mas não entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> Preflight = [IntegrationPreflight];

    // Só a interface chama: interpretar um anexo pode enviar a imagem ao provedor do modelo, e isso é decisão da pessoa na tela, com confirmação. Nenhum destes
    // entra no catálogo do Boot nem no MCP; o agente só lê a interpretação pelo contexto do ticket que já recebe.
    public static readonly IReadOnlyList<string> AttachmentInsights = [IntegrationAttachmentInterpret, IntegrationAttachmentGet, IntegrationAttachmentList];

    // O laço da sessão despacha estes pedidos sem esperar por eles: enquanto um roda, o motor segue respondendo e consegue cancelar, aprovar ou encerrar.
    public static readonly IReadOnlySet<string> Slow = new HashSet<string>(StringComparer.Ordinal)
    {
        ModelSave, ModelTest,
        // Perguntam ao motor local na rede de loopback (no máximo 2 s) antes de responder.
        LocalModelStatus, LocalModelPull, LocalModelCancel, LocalModelRemove, LocalModelActivate, LocalModelSetAiProfile,
        ConnectionCreate, ConnectionTest, ConnectionRotate, ConnectionReach, IntegrationLink,
        // Descoberta e registro no servidor de autorização; desconectar e remover revogam a autorização no provedor.
        ConnectionOAuthBegin, ConnectionDisconnect, ConnectionRemove,
        // Lê o ticket no provedor e baixa os anexos permitidos (até 20 arquivos de 10 MB).
        IntegrationWorkItemPrepare,
        // Consulta o mapa do projeto e, a pedido, o modelo.
        TaskReadinessEvaluate,
        // Escreve um comentário no ticket, só com a confirmação da pessoa.
        TaskReadinessTicketRegister,
        // Leem e conferem pelo hash todas as evidências da avaliação; o segundo ainda compacta e grava o zip.
        QualityPackagePreview, QualityPackageExport,
        ManagementAsk, ManagementInvestigate, ManagementPortfolioAsk,
        // Perguntam ao runtime de IA pelo espaço de comparação do par (até 60 s quando o runtime ainda está subindo).
        ModernizationPairState, ModernizationPairRemove,
        // Os três perguntam ao runtime de IA pelos estados do par; calcular ainda lê o levantamento inteiro dos dois índices.
        ModernizationParityGet, ModernizationParityCompute, ModernizationParityDeclare,
        // Os dois leem a paridade do par no runtime de IA e a pasta do projeto moderno pelo git.
        ModernizationGates, ModernizationComplete,
        AiToolList, ContextReview, ContextPromptBrief, ContextTaskContext, ContextFocus,
        // Roda a CLI da ferramenta (no máximo 30 s, duas vezes) ou grava o JSON dela.
        IdeConfigure,
        // Os três leem o projeto inteiro antes de responder.
        SecurityScan, SecurityPlan, SecurityFix, GitIgnorePlan,
        IdeaDraft,
        // Lê os arquivos do projeto e manda o texto ao runtime de IA para extrair as rotas.
        QualityAssessmentMapScan, QualityAssessmentMapObserve,
        // Roda o git (diff) no projeto.
        QualityAssessmentRegression,
        // Lê o histórico de commits do projeto para o sinal de mudanças da cobertura (o resultado de um commit fica em memória).
        QualityAssessmentHistory,
        // Leem o git da worktree e o mapa de rotas (texto ao runtime de IA), ou a rede do ambiente remoto.
        QualityHandoffPrepare, QualityHandoffEnvironment,
        // Leem o schema do banco de teste (no máximo 30 s) ou apagam as linhas do inventário.
        QualityDataSchema, QualityDataPlanSet, QualityDataCleanup,
        // Os quatro falam com o provedor de cloud.
        CloudCreate, CloudValidate, CloudPermissions, CloudRead,
        // Rodam o terraform da máquina, refazem o hash dos binários ou baixam da HashiCorp.
        IacRuntimeStatus, IacRuntimeOffer, IacRuntimeInstall, IacRuntimeDecline, IacRuntimeRemove, IacRuntimeAdopt, IacRuntimePin,
        // Rodam a ferramenta de IaC: init baixa providers e o plano lê o backend.
        IacValidate, IacPlan, IacApply, IacState, IacStateResources, IacStateUnlock, IacDrift,
        // Consulta a lista de preços do provedor de cloud.
        IacCostEstimate, IacCostPlan,
        // Chama o provedor de IA.
        IacArchitectDraft,
        // Executam, em sequência, leituras de outros domínios (algumas rodam processos ou leem o projeto inteiro).
        BootStart, BootProject, BootResume,
        // Espera o modelo e as leituras do catálogo: no laço, prenderia todos os outros pedidos, inclusive o de parar.
        ConversationTurn,
        // Lê o diff do git e roda a análise de arquitetura do projeto inteiro.
        QualityReviewStart,
        // Lê o diff do git (pasta de trabalho, ramo ou commit) para conferir o frescor da revisão.
        QualityDeliveryEvaluate,
        // Resolvem nomes (no máximo 15 s) e abrem conexões à aplicação em teste (no máximo 45 s).
        QualityAssessmentCreate, QualityAssessmentCheck,
        // Escreve no Jira (comentário, itens novos e anexos), em sequência.
        QualityPublicationConfirm,
        // Abre uma conexão de rede ao endereço do banco (no máximo 3 s).
        DatabaseCheck,
        // Rodam o git no projeto (leitura), e o preparo ainda consulta o servidor, clona (até 20 min) e cria a worktree.
        RepositoryResolve, RepositoryPrepare, RepositoryWorkspaces, RepositoryDiscard, RepositoryCleanup, RepositoryAutoCleanup,
        // Consulta a API do GitHub (até três páginas).
        RepositoryCatalog,
        // Sete leituras na API do GitHub, em sequência.
        ManagementPullRequestDetail,
        // Consultam o índice do projeto (uma busca por item) e o mapa de dependências antes de calcular o plano.
        PlanningAnalyze, PlanningAdjust,
        // Os adaptadores de leitura do registrar leem o git (a avaliação da entrega e o ambiente da tarefa).
        PipelineTaskRegister,
        // A sincronização lê os mesmos adaptadores do registrar (o git, o índice, o Jira e o GitHub já sincronizados).
        PipelineTaskSync,
        // A análise crítica e a decisão leem o git (a avaliação da entrega); a decisão ainda pode criar a versão do plano e reabrir passos.
        PipelineDecisionAnalyze, PipelineDecisionApprove, PipelineDecisionRequestChanges, PipelineDecisionReject,
        // Preparar lê o provedor (usuário, repositório, branches, PR, checks, revisões) e confirmar relê tudo e escreve, cada chamada com teto próprio.
        ManagementPullRequestPrepare, ManagementPullRequestConfirm,
        // A avaliação da lição roda o eval existente da camada (a busca do projeto lê o índice e o gabarito).
        LearningLessonEvaluate,
        // Lê o Jira e o GitHub (até dez chamadas, cada uma com teto) e o disco, dentro de um orçamento total.
        IntegrationPreflight,
        // Lê o arquivo baixado (PDF, texto) ou chama o modelo com visão (até 90 s) para a imagem.
        IntegrationAttachmentInterpret
    };

    public static readonly IReadOnlyList<string> Decision = [DecisionRecord, DecisionList, DecisionGet];

    // Só a interface chama: aprovar é a ação da pessoa na tela, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> KnowledgeRegistry =
        [
            KnowledgeRegistryPropose, KnowledgeRegistryList, KnowledgeRegistryGet, KnowledgeRegistryApprove, KnowledgeRegistryReject, KnowledgeRegistryInvalidate,
            KnowledgeRegistryPublishPlan, KnowledgeRegistryPublish, KnowledgeRegistryUnpublish, KnowledgeRegistryRepository, KnowledgeRegistryImport
        ];

    // Promover e despromover são ações da pessoa na tela, como aprovar: nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> KnowledgeShared =
        [KnowledgeSharedCheck, KnowledgeSharedPromote, KnowledgeSharedDemote, KnowledgeSharedList, KnowledgeSharedGet, KnowledgeSharedConsumption, KnowledgeSharedConsume];

    public static readonly IReadOnlyList<string> Modernization = [ModernizationPlan, ModernizationDecide, ModernizationDestinationGet, ModernizationDestinationRecord];

    // O par é criado e removido só pela pessoa. Nenhum destes entra no catálogo do Boot nem no MCP: a leitura da paridade pela IDE tem ferramenta própria, com o escopo do vínculo.
    public static readonly IReadOnlyList<string> ModernizationPairs = [ModernizationPairList, ModernizationPairCreate, ModernizationPairRemove, ModernizationPairState];

    // A declaração sobre a paridade é da pessoa, na tela. Nenhum destes entra no catálogo do Boot nem no MCP: nenhum caminho de agente grava declaração.
    public static readonly IReadOnlyList<string> ModernizationParity = [ModernizationParityGet, ModernizationParityCompute, ModernizationParityDeclare];

    // Mandar executar os cenários nos dois lados é só da pessoa. Nenhum destes entra no catálogo do Boot nem no MCP: o agente escreve os cenários e
    // os confere por ferramenta própria, que não executa nada.
    public static readonly IReadOnlyList<string> ModernizationObservation = [ModernizationParityObservation, ModernizationParityObserve];

    // Concluir um passo é só da pessoa, com os portões passando. Nenhum destes entra no catálogo do Boot nem no MCP: o agente executa o passo
    // aprovado e nunca o dá por concluído.
    public static readonly IReadOnlyList<string> ModernizationGate = [ModernizationGates, ModernizationComplete];

    public static readonly IReadOnlyList<string> Scaffold = [ProjectScaffold];

    public static readonly IReadOnlyList<string> Timeline = [TimelineRead];

    public static readonly IReadOnlyList<string> Trace = [TimelineTraces];

    public static readonly IReadOnlyList<string> Audit = [AuditRead];

    public static readonly IReadOnlyList<string> AiTool = [AiToolList];

    public static readonly IReadOnlyList<string> Agent = [AgentRun, AgentRuntimeDescribe];

    // Só a interface chama: criar a worktree de uma tarefa é decisão da pessoa na tela, e nenhum destes entra no catálogo do Boot nem no MCP,
    // para que agente nenhum crie branch e pasta por conta própria.
    public static readonly IReadOnlyList<string> TaskEnvironment = [TaskEnvironmentStatus, TaskEnvironmentHarness, TaskEnvironmentIntelligence, TaskEnvironmentAgent];

    // Só a interface chama: escolher o repositório, clonar e criar o ambiente de uma tarefa é decisão da pessoa na tela, e nenhum destes
    // entra no catálogo do Boot nem no MCP, para que agente nenhum clone repositório ou apague ambiente por conta própria.
    public static readonly IReadOnlyList<string> Repository = [RepositoryResolve, RepositoryPrepare, RepositoryCatalog, RepositoryWorkspaces, RepositoryDiscard, RepositoryCleanup, RepositoryAutoCleanup];

    public static readonly IReadOnlyList<string> Ide = [IdeConnection];

    public static readonly IReadOnlyList<string> IdeDiagnostic = [IdeDiagnostics];

    // Só a interface chama: registrar o Spock numa ferramenta é ação da pessoa na tela, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> IdeSetup = [IdeConfigure];

    public static readonly IReadOnlyList<string> Context = [ContextReview, ContextPromptBrief, ContextDeliveriesList, ContextDeliveriesGet, ContextDeliveriesEffect, ContextTaskContext, ContextFocus];

    public static readonly IReadOnlyList<string> Search =
        [SearchExecutionsList, SearchExecutionsGet, SearchExecutionsSummary, SearchExecutionsClear, SearchPreferencesGet, SearchPreferencesSet];

    public static readonly IReadOnlyList<string> SearchEvals = [SearchEvalsDataset, SearchEvalsRun, SearchEvalsRunsList, SearchEvalsRunsGet, SearchEvalsClear];

    public static readonly IReadOnlyList<string> Security = [SecurityScan, SecurityPlan, SecurityFix];

    public static readonly IReadOnlyList<string> GitIgnore = [GitIgnorePlan, GitIgnoreApply];

    public static readonly IReadOnlyList<string> Idea = [IdeaDraft, IdeaPlan, IdeaSave, ProjectDesign];

    public static readonly IReadOnlyList<string> Cloud =
        [CloudCatalog, CloudList, CloudCreate, CloudValidate, CloudPermissions, CloudRemove, CloudLinks, CloudLink, CloudConfigure, CloudUnlink, CloudRead, CloudLoginBegin, CloudLoginCancel];

    public static readonly IReadOnlyList<string> Iac =
        [IacRuntimeStatus, IacRuntimeOffer, IacRuntimeInstall, IacRuntimeDecline, IacRuntimeRemove, IacRuntimeAdopt, IacRuntimePin,
            IacLayout, IacValidate, IacPlan, IacOperations, IacOperation, IacApply, IacState, IacStateResources, IacStateUnlock, IacBootstrapPlan,
            IacBootstrapSave, IacArchitectDraft, IacArchitectProposal, IacGenerateOptions, IacGeneratePlan, IacGenerateSave, IacDrift, IacCostEstimate, IacCostPlan, IacDriftSchedule, IacDriftScheduleSet];

    public static readonly IReadOnlyList<string> Boot = [BootStart, BootProject, BootResume, BootList, BootDetail, BootCapabilities];

    public static readonly IReadOnlyList<string> WorkspaceSession =
    [
        WorkspaceSessionRead, WorkspaceSessionAppend, WorkspaceSessionList, WorkspaceSessionCreate,
        WorkspaceSessionRename, WorkspaceSessionArchive, WorkspaceSessionDelete
    ];

    public static readonly IReadOnlyList<string> Conversation = [ConversationTurn];

    /// <summary>Os pedidos longos que a pessoa pode parar por <see cref="ProgressCancel"/>, pelo <c>progressId</c> que mandaram.</summary>
    public static readonly IReadOnlySet<string> Cancellable = new HashSet<string>(StringComparer.Ordinal) { BootStart, BootProject, BootResume, ConversationTurn };

    public static readonly IReadOnlyList<string> Database = [DatabaseList, DatabaseSave, DatabaseRemove, DatabaseCheck, DatabaseQuery, DatabaseSchema, DatabaseExplain];

    // Só a interface chama: nenhum destes entra no catálogo do Boot nem no MCP, para que agente nenhum crie a regra que o dispensa.
    public static readonly IReadOnlyList<string> Permission = [PermissionRuleList, PermissionRuleAdd, PermissionRuleRevoke];

    public static readonly IReadOnlyList<string> Quality = [QualityReviewStart, QualityReviewList, QualityReviewDetail, QualityGatesList, QualityReviewBrief, QualityFindingDecide, QualityDeliveryDecide, QualityItemList, QualityItemCriteria, QualityChecksList, QualityChecksAuthorize, QualityChecksRevoke];

    // Só lê: o diff pelo git e a revisão gravada. Nenhum destes roda revisão, modelo, build nem testes.
    public static readonly IReadOnlyList<string> QualityDelivery = [QualityDeliveryEvaluate];

    // Só a interface chama: a avaliação recebe credenciais de teste e define para onde o Spock pode navegar, e nenhum destes
    // entra no catálogo do Boot nem no MCP, para que agente nenhum crie ou amplie um ambiente.
    public static readonly IReadOnlyList<string> QualityAssessment =
    [
        QualityAssessmentCreate, QualityAssessmentCheck, QualityAssessmentList, QualityAssessmentDetail,
        QualityAssessmentCredentialsSet, QualityAssessmentCredentialsDiscard, QualityAssessmentCancel, QualityAssessmentRemove,
        QualityAssessmentPlanSet, QualityAssessmentPlanGet, QualityAssessmentPlanProposal, QualityAssessmentRun, QualityAssessmentExecution, QualityAssessmentFrame, QualityAssessmentPause, QualityAssessmentEvidenceImage,
        QualityAssessmentReport, QualityAssessmentHistory,
        QualityAssessmentMapScan, QualityAssessmentMapGet, QualityAssessmentMapObserve,
        QualityAssessmentRegression
    ];

    // Só a interface chama: o ambiente remoto e a credencial de teste são decisão da pessoa, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> QualityPublication =
        [QualityPublicationTargets, QualityPublicationPreview, QualityPublicationConfirm, QualityPublicationList];

    public static readonly IReadOnlyList<string> QualityHandoff = [QualityHandoffPrepare, QualityHandoffGet, QualityHandoffEnvironment, QualityHandoffReport];

    // Só a interface chama: gravar um arquivo na pasta Downloads da pessoa e escrever o comentário dela são decisões dela, e nenhum destes entra no Boot nem no MCP.
    public static readonly IReadOnlyList<string> QualityPackage =
        [QualityPackagePreview, QualityPackageExport, QualityEvidenceComments, QualityEvidenceCommentSet];

    // Dados de teste da avaliação. Só a interface chama: marcar um banco como de teste e aprovar o que o Spock escreve nele é decisão
    // da pessoa, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> QualityData =
    [
        QualityDataGet, QualityDataTargetSet, QualityDataTargetClear, QualityDataCredentialsSet, QualityDataCredentialsDiscard, QualityDataSchema,
        QualityDataPlanSet, QualityDataPlanClear, QualityDataCleanup
    ];

    public static readonly IReadOnlyList<string> Routine =
        [RoutineList, RoutineGet, RoutineSave, RoutineDelete, RoutineDuplicate, RoutineSetEnabled, RoutineRun, RoutineTemplates, RoutineStepCatalog, RoutineFromTemplate];

    public static readonly IReadOnlyList<string> Settings =
    [
        SettingsNotificationsGet, SettingsNotificationsSet, SettingsLocaleGet, SettingsLocaleSet,
        SettingsUpdatesGet, SettingsUpdatesSet, SettingsUpdatesCheck
    ];

    // Só a interface chama: aprovar o plano de várias tarefas é decisão da pessoa na tela, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> Planning = [PlanningAnalyze, PlanningAdjust, PlanningGet, PlanningVersions, PlanningApprove];

    // Só a interface chama por enquanto: expor o registro de artefatos ao agente (MCP) é decisão à parte, porque é por aqui que a tarefa vira "feita".
    public static readonly IReadOnlyList<string> Pipeline =
        [PipelineTaskCreate, PipelineTaskGet, PipelineTaskList, PipelineTaskAdvance, PipelineTaskRegister, PipelineTaskSkip, PipelineTaskReopen, PipelineTaskOpen, PipelineTaskSync, PipelineTaskHandoff];

    // Só a interface chama: decidir sobre a entrega é da pessoa. Aprovar a avaliação do Spock não aprova o pull request nem faz o merge.
    public static readonly IReadOnlyList<string> PipelineDecision =
        [PipelineDecisionApprove, PipelineDecisionRequestChanges, PipelineDecisionReject, PipelineDecisionAnalyze, PipelineDecisionGet];

    // Só a interface chama: escrever no provedor Git é ação da pessoa, com confirmação por ação, e nenhum destes entra no catálogo do Boot nem no MCP.
    public static readonly IReadOnlyList<string> PullRequestWrite =
        [ManagementPullRequestPrepare, ManagementPullRequestConfirm, ManagementPullRequestCancel];

    // Só a interface chama, e de propósito: promover uma lição muda o que os agentes seguem, então não há ferramenta do MCP que a promova.
    public static readonly IReadOnlyList<string> Learning =
        [LearningLessonPropose, LearningLessonEvaluate, LearningLessonVersion, LearningLessonPromote, LearningLessonReject, LearningLessonGet, LearningLessonList];

    public static readonly IReadOnlyList<string> WorkContext = [EngineeringWorkContext, EngineeringBlockers];

    // Tarefa impedida: perguntas por regra (e, se a pessoa pedir, por modelo) até a tarefa ficar implementável. Só a interface responde e dispensa.
    public static readonly IReadOnlyList<string> TaskReadiness = [TaskReadinessGet, TaskReadinessEvaluate, TaskReadinessAnswer, TaskReadinessDismiss, TaskReadinessTicketPreview, TaskReadinessTicketRegister];

    public static readonly IReadOnlyList<string> Engineering = [EngineeringProfile, EngineeringAnalyze, EngineeringKnowledge, EngineeringKnowledgeRefresh, EngineeringKnowledgeRefreshStatus, EngineeringKnowledgeMap, EngineeringKnowledgeGraph, EngineeringKnowledgeSeries, EngineeringKnowledgeReach, EngineeringKnowledgeSearch, EngineeringKnowledgeExcerpts, EngineeringHarness, EngineeringRevisions, EngineeringHarnessEvals, EngineeringCatalog, EngineeringMcp, EngineeringPolicy];
}
