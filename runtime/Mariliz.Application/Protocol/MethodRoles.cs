namespace Mariliz.Application.Protocol;

/// <summary>
/// O papel que cada método do protocolo exige, declarado aqui um a um. <see cref="Open"/> é o que qualquer canal pode pedir (leitura, ou o que o Boot e as
/// rotinas executam por conta própria); <see cref="Person"/> é só do canal da pessoa. Um método que ninguém declarou é tratado como <see cref="Person"/>
/// (o agente nunca ganha um método por esquecimento), e um teste falha se um método de <see cref="ProtocolMethods"/> ficar sem declaração.
/// </summary>
public static class MethodRoles
{
    public const string Open = "open";
    public const string Person = "person";

    private static readonly IReadOnlyDictionary<string, string> Declared = Declare();

    public static string Required(string method) => Declared.GetValueOrDefault(method, Person);

    public static bool IsDeclared(string method) => Declared.ContainsKey(method);

    public static IReadOnlyCollection<string> Methods(string role) => [.. Declared.Where(entry => entry.Value == role).Select(entry => entry.Key).Order(StringComparer.Ordinal)];

    private static Dictionary<string, string> Declare()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        // Um método em dois papéis é erro de montagem, e falha no primeiro uso da classe.
        void Set(string role, params string[] methods)
        {
            foreach (var method in methods) map.Add(method, role);
        }

        Set(Open,
            ProtocolMethods.Hello, ProtocolMethods.Shutdown, ProtocolMethods.RuntimeHealth,
            ProtocolMethods.Discover, ProtocolMethods.ProjectArchitecture, ProtocolMethods.Plan, ProtocolMethods.Validate, ProtocolMethods.Runs,
            ProtocolMethods.Snapshot, ProtocolMethods.RunList, ProtocolMethods.RunDetail, ProtocolMethods.RunUsage, ProtocolMethods.RunOutcomes, ProtocolMethods.RunLinked,
            ProtocolMethods.ModelStatus, ProtocolMethods.ModelConnection, ProtocolMethods.LocalModelStatus,
            ProtocolMethods.IntegrationCatalog, ProtocolMethods.ConnectionList, ProtocolMethods.IntegrationList, ProtocolMethods.IntegrationHistory,
            ProtocolMethods.ManagementPortfolio, ProtocolMethods.ManagementMetrics, ProtocolMethods.ManagementForecast, ProtocolMethods.ManagementRisks,
            ProtocolMethods.ManagementMilestones, ProtocolMethods.ManagementWorkItems, ProtocolMethods.ManagementTaskDelivery, ProtocolMethods.ManagementRiskHistory,
            ProtocolMethods.ManagementPullRequestDetail, ProtocolMethods.ManagementReport, ProtocolMethods.ManagementEvidence, ProtocolMethods.ManagementAsk,
            ProtocolMethods.ManagementInvestigate, ProtocolMethods.ManagementPortfolioEvidence, ProtocolMethods.ManagementPortfolioAsk,
            ProtocolMethods.DecisionList, ProtocolMethods.DecisionGet, ProtocolMethods.ModernizationPlan, ProtocolMethods.ModernizationDestinationGet,
            ProtocolMethods.ModernizationPairList, ProtocolMethods.ModernizationPairState, ProtocolMethods.ModernizationParityGet,
            ProtocolMethods.ModernizationParityObservation, ProtocolMethods.ModernizationGates,
            ProtocolMethods.KnowledgeRegistryList, ProtocolMethods.KnowledgeRegistryGet, ProtocolMethods.KnowledgeRegistryRepository,
            ProtocolMethods.KnowledgeSharedCheck, ProtocolMethods.KnowledgeSharedList, ProtocolMethods.KnowledgeSharedGet, ProtocolMethods.KnowledgeSharedConsumption,
            ProtocolMethods.EngineeringProfile, ProtocolMethods.EngineeringAnalyze, ProtocolMethods.EngineeringKnowledge, ProtocolMethods.EngineeringKnowledgeRefresh,
            ProtocolMethods.EngineeringKnowledgeRefreshStatus, ProtocolMethods.EngineeringKnowledgeMap, ProtocolMethods.EngineeringKnowledgeGraph,
            ProtocolMethods.EngineeringKnowledgeSeries, ProtocolMethods.EngineeringKnowledgeReach, ProtocolMethods.EngineeringKnowledgeSearch, ProtocolMethods.EngineeringKnowledgeExcerpts, ProtocolMethods.EngineeringHarness,
            ProtocolMethods.EngineeringRevisions, ProtocolMethods.EngineeringHarnessEvals, ProtocolMethods.EngineeringMcp, ProtocolMethods.EngineeringPolicy,
            ProtocolMethods.EngineeringCatalog, ProtocolMethods.EngineeringWorkContext, ProtocolMethods.EngineeringBlockers, ProtocolMethods.TaskReadinessGet,
            ProtocolMethods.TimelineRead, ProtocolMethods.TimelineTraces, ProtocolMethods.AuditRead, ProtocolMethods.AiToolList,
            ProtocolMethods.AgentRuntimeDescribe,
            ProtocolMethods.IdeConnection, ProtocolMethods.IdeDiagnostics,
            ProtocolMethods.ContextReview, ProtocolMethods.ContextPromptBrief, ProtocolMethods.ContextDeliveriesList, ProtocolMethods.ContextDeliveriesGet, ProtocolMethods.ContextDeliveriesEffect,
            ProtocolMethods.ContextTaskContext, ProtocolMethods.ContextFocus,
            ProtocolMethods.SearchExecutionsList, ProtocolMethods.SearchExecutionsGet, ProtocolMethods.SearchExecutionsSummary, ProtocolMethods.SearchPreferencesGet,
            ProtocolMethods.SearchEvalsDataset, ProtocolMethods.SearchEvalsRunsList, ProtocolMethods.SearchEvalsRunsGet,
            ProtocolMethods.SecurityScan, ProtocolMethods.SecurityPlan, ProtocolMethods.GitIgnorePlan, ProtocolMethods.IdeaDraft, ProtocolMethods.IdeaPlan,
            ProtocolMethods.CloudCatalog, ProtocolMethods.CloudList, ProtocolMethods.CloudLinks, ProtocolMethods.CloudRead,
            ProtocolMethods.IacRuntimeStatus, ProtocolMethods.IacLayout, ProtocolMethods.IacValidate, ProtocolMethods.IacPlan, ProtocolMethods.IacOperations,
            ProtocolMethods.IacOperation, ProtocolMethods.IacState, ProtocolMethods.IacStateResources, ProtocolMethods.IacBootstrapPlan,
            ProtocolMethods.IacArchitectProposal, ProtocolMethods.IacGenerateOptions, ProtocolMethods.IacGeneratePlan, ProtocolMethods.IacDrift,
            ProtocolMethods.IacCostEstimate, ProtocolMethods.IacCostPlan, ProtocolMethods.IacDriftSchedule,
            ProtocolMethods.BootList, ProtocolMethods.BootDetail, ProtocolMethods.BootCapabilities, ProtocolMethods.WorkspaceSessionRead, ProtocolMethods.WorkspaceSessionList,
            ProtocolMethods.QualityReviewStart, ProtocolMethods.QualityReviewList, ProtocolMethods.QualityReviewDetail, ProtocolMethods.QualityGatesList, ProtocolMethods.QualityChecksList, ProtocolMethods.QualityReviewBrief,
            ProtocolMethods.QualityItemList, ProtocolMethods.QualityItemCriteria, ProtocolMethods.QualityDeliveryEvaluate,
            ProtocolMethods.QualityAssessmentList, ProtocolMethods.QualityAssessmentPlanGet, ProtocolMethods.QualityAssessmentPlanProposal,
            ProtocolMethods.QualityAssessmentExecution, ProtocolMethods.QualityAssessmentReport, ProtocolMethods.QualityAssessmentHistory,
            ProtocolMethods.QualityAssessmentMapGet,
            ProtocolMethods.RoutineList, ProtocolMethods.RoutineGet, ProtocolMethods.RoutineTemplates, ProtocolMethods.RoutineStepCatalog,
            ProtocolMethods.SettingsNotificationsGet, ProtocolMethods.SettingsLocaleGet, ProtocolMethods.SettingsUpdatesGet,
            ProtocolMethods.PlanningGet, ProtocolMethods.PlanningVersions,
            ProtocolMethods.PipelineTaskGet, ProtocolMethods.PipelineTaskList, ProtocolMethods.PipelineDecisionGet,
            ProtocolMethods.LearningLessonGet, ProtocolMethods.LearningLessonList);

        // As decisões da pessoa, as operações no provedor Git, as lições, abrir/dispensar/reabrir passo e todo o resto que escreve,
        // gasta, instala, aprova ou entrega credencial. A lista é de propósito explícita: o que não está em Open fica aqui mesmo sem aparecer.
        Set(Person,
            ProtocolMethods.AuthorizeWorkspace,
            ProtocolMethods.Apply, ProtocolMethods.Revert,
            ProtocolMethods.Cancel, ProtocolMethods.RunLink, ProtocolMethods.RunUnlink,
            ProtocolMethods.WorkflowStart, ProtocolMethods.WorkflowResume,
            ProtocolMethods.ModelSave, ProtocolMethods.ModelRemove, ProtocolMethods.ModelDefault, ProtocolMethods.ModelTest, ProtocolMethods.ModelPurpose, ProtocolMethods.ModelBudget,
            ProtocolMethods.LocalModelPull, ProtocolMethods.LocalModelCancel, ProtocolMethods.LocalModelRemove, ProtocolMethods.LocalModelActivate, ProtocolMethods.LocalModelSetAiProfile,
            ProtocolMethods.ConnectionCreate, ProtocolMethods.ConnectionTest, ProtocolMethods.ConnectionRotate, ProtocolMethods.ConnectionDisconnect,
            ProtocolMethods.ConnectionRemove, ProtocolMethods.ConnectionReach, ProtocolMethods.ConnectionOAuthBegin, ProtocolMethods.ConnectionOAuthCancel,
            ProtocolMethods.IntegrationLink, ProtocolMethods.IntegrationConfigure, ProtocolMethods.IntegrationUnlink, ProtocolMethods.IntegrationSync,
            ProtocolMethods.IntegrationWorkItemPrepare, ProtocolMethods.IntegrationPreflight,
            ProtocolMethods.IntegrationAttachmentInterpret, ProtocolMethods.IntegrationAttachmentGet, ProtocolMethods.IntegrationAttachmentList,
            ProtocolMethods.DecisionRecord, ProtocolMethods.ModernizationDecide,
            // O destino da modernização é escolha da pessoa, com justificativa: o agente lê a decisão, nunca a cria.
            ProtocolMethods.ModernizationDestinationRecord,
            ProtocolMethods.ModernizationPairCreate, ProtocolMethods.ModernizationPairRemove,
            // O estado de paridade que a pessoa declara vence a evidência: o agente lê a declaração, nunca a grava nem dispara o cálculo.
            ProtocolMethods.ModernizationParityCompute, ProtocolMethods.ModernizationParityDeclare,
            // Os cenários rodam contra as duas aplicações: o agente os escreve, e só a pessoa manda executar.
            ProtocolMethods.ModernizationParityObserve,
            // Concluir um passo do plano é a pessoa dizendo que a funcionalidade está entregue: o agente lê os portões, nunca conclui.
            ProtocolMethods.ModernizationComplete,
            ProtocolMethods.KnowledgeRegistryPropose, ProtocolMethods.KnowledgeRegistryApprove, ProtocolMethods.KnowledgeRegistryReject,
            ProtocolMethods.KnowledgeRegistryInvalidate, ProtocolMethods.KnowledgeRegistryPublishPlan, ProtocolMethods.KnowledgeRegistryPublish,
            ProtocolMethods.KnowledgeRegistryUnpublish, ProtocolMethods.KnowledgeRegistryImport,
            ProtocolMethods.KnowledgeSharedPromote, ProtocolMethods.KnowledgeSharedDemote, ProtocolMethods.KnowledgeSharedConsume,
            ProtocolMethods.AgentRun,
            ProtocolMethods.TaskEnvironmentStatus, ProtocolMethods.TaskEnvironmentHarness, ProtocolMethods.TaskEnvironmentIntelligence, ProtocolMethods.TaskEnvironmentAgent,
            ProtocolMethods.RepositoryResolve, ProtocolMethods.RepositoryPrepare, ProtocolMethods.RepositoryCatalog, ProtocolMethods.RepositoryWorkspaces,
            ProtocolMethods.RepositoryDiscard, ProtocolMethods.RepositoryCleanup, ProtocolMethods.RepositoryAutoCleanup,
            ProtocolMethods.IdeConfigure,
            ProtocolMethods.SearchExecutionsClear, ProtocolMethods.SearchPreferencesSet, ProtocolMethods.SearchEvalsRun, ProtocolMethods.SearchEvalsClear,
            ProtocolMethods.SecurityFix, ProtocolMethods.GitIgnoreApply, ProtocolMethods.IdeaSave, ProtocolMethods.ProjectDesign, ProtocolMethods.ProjectScaffold,
            ProtocolMethods.CloudCreate, ProtocolMethods.CloudValidate, ProtocolMethods.CloudPermissions, ProtocolMethods.CloudRemove, ProtocolMethods.CloudLink,
            ProtocolMethods.CloudConfigure, ProtocolMethods.CloudUnlink, ProtocolMethods.CloudLoginBegin, ProtocolMethods.CloudLoginCancel,
            ProtocolMethods.IacRuntimeOffer, ProtocolMethods.IacRuntimeInstall, ProtocolMethods.IacRuntimeDecline, ProtocolMethods.IacRuntimeRemove,
            ProtocolMethods.IacRuntimeAdopt, ProtocolMethods.IacRuntimePin, ProtocolMethods.IacApply, ProtocolMethods.IacStateUnlock,
            ProtocolMethods.IacBootstrapSave, ProtocolMethods.IacArchitectDraft, ProtocolMethods.IacGenerateSave, ProtocolMethods.IacDriftScheduleSet,
            ProtocolMethods.BootStart, ProtocolMethods.BootProject, ProtocolMethods.BootResume, ProtocolMethods.WorkspaceSessionAppend,
            // Criar, renomear, arquivar e excluir conversas é escolha da pessoa.
            ProtocolMethods.WorkspaceSessionCreate, ProtocolMethods.WorkspaceSessionRename,
            ProtocolMethods.WorkspaceSessionArchive, ProtocolMethods.WorkspaceSessionDelete,
            // A conversa gasta tokens do modelo e grava na sessão: é a pessoa que pede, nunca o Boot, uma rotina ou um agente.
            ProtocolMethods.ConversationTurn,
            // Parar é da pessoa que pediu; o canal precisa ser o mesmo do pedido.
            ProtocolMethods.ProgressCancel,
            ProtocolMethods.QualityFindingDecide, ProtocolMethods.QualityDeliveryDecide,
            // Autorizar o Spock a rodar código do projeto para o agente é só da pessoa: nenhum agente, rotina ou Boot se autoriza.
            ProtocolMethods.QualityChecksAuthorize, ProtocolMethods.QualityChecksRevoke,
            ProtocolMethods.QualityAssessmentCreate, ProtocolMethods.QualityAssessmentCheck, ProtocolMethods.QualityAssessmentDetail,
            ProtocolMethods.QualityAssessmentCredentialsSet, ProtocolMethods.QualityAssessmentCredentialsDiscard, ProtocolMethods.QualityAssessmentCancel,
            ProtocolMethods.QualityAssessmentRemove, ProtocolMethods.QualityAssessmentPlanSet, ProtocolMethods.QualityAssessmentRun,
            ProtocolMethods.QualityAssessmentFrame, ProtocolMethods.QualityAssessmentPause, ProtocolMethods.QualityAssessmentEvidenceImage,
            ProtocolMethods.QualityAssessmentMapScan, ProtocolMethods.QualityAssessmentMapObserve, ProtocolMethods.QualityAssessmentRegression,
            // Publicação Jira (fase 8): só Person - não repetir em Open (TypeInitializationException).
            ProtocolMethods.QualityPublicationTargets, ProtocolMethods.QualityPublicationPreview, ProtocolMethods.QualityPublicationConfirm, ProtocolMethods.QualityPublicationList,
            ProtocolMethods.QualityHandoffPrepare, ProtocolMethods.QualityHandoffGet, ProtocolMethods.QualityHandoffEnvironment, ProtocolMethods.QualityHandoffReport,
            ProtocolMethods.QualityDataGet, ProtocolMethods.QualityDataTargetSet, ProtocolMethods.QualityDataTargetClear, ProtocolMethods.QualityDataCredentialsSet,
            ProtocolMethods.QualityDataCredentialsDiscard, ProtocolMethods.QualityDataSchema, ProtocolMethods.QualityDataPlanSet, ProtocolMethods.QualityDataPlanClear,
            ProtocolMethods.QualityDataCleanup,
            // Pacote em Downloads e comentário sobre evidência (fase 5): decisão da pessoa.
            ProtocolMethods.QualityPackagePreview, ProtocolMethods.QualityPackageExport, ProtocolMethods.QualityEvidenceComments, ProtocolMethods.QualityEvidenceCommentSet,
            ProtocolMethods.DatabaseList, ProtocolMethods.DatabaseSave, ProtocolMethods.DatabaseRemove, ProtocolMethods.DatabaseCheck, ProtocolMethods.DatabaseQuery,
            ProtocolMethods.DatabaseSchema, ProtocolMethods.DatabaseExplain,
            ProtocolMethods.PermissionRuleList, ProtocolMethods.PermissionRuleAdd, ProtocolMethods.PermissionRuleRevoke,
            ProtocolMethods.RoutineSave, ProtocolMethods.RoutineDelete, ProtocolMethods.RoutineDuplicate, ProtocolMethods.RoutineSetEnabled, ProtocolMethods.RoutineRun,
            ProtocolMethods.RoutineFromTemplate,
            ProtocolMethods.SettingsNotificationsSet, ProtocolMethods.SettingsLocaleSet, ProtocolMethods.SettingsUpdatesSet, ProtocolMethods.SettingsUpdatesCheck,
            ProtocolMethods.PlanningAnalyze, ProtocolMethods.PlanningAdjust, ProtocolMethods.PlanningApprove,
            ProtocolMethods.TaskReadinessEvaluate, ProtocolMethods.TaskReadinessAnswer, ProtocolMethods.TaskReadinessDismiss,
            ProtocolMethods.TaskReadinessTicketPreview, ProtocolMethods.TaskReadinessTicketRegister,
            ProtocolMethods.PipelineTaskCreate, ProtocolMethods.PipelineTaskAdvance, ProtocolMethods.PipelineTaskRegister, ProtocolMethods.PipelineTaskSkip,
            ProtocolMethods.PipelineTaskReopen, ProtocolMethods.PipelineTaskOpen, ProtocolMethods.PipelineTaskSync, ProtocolMethods.PipelineTaskHandoff,
            ProtocolMethods.PipelineDecisionApprove, ProtocolMethods.PipelineDecisionRequestChanges, ProtocolMethods.PipelineDecisionReject,
            ProtocolMethods.PipelineDecisionAnalyze,
            ProtocolMethods.ManagementPullRequestPrepare, ProtocolMethods.ManagementPullRequestConfirm, ProtocolMethods.ManagementPullRequestCancel,
            ProtocolMethods.LearningLessonPropose, ProtocolMethods.LearningLessonEvaluate, ProtocolMethods.LearningLessonVersion, ProtocolMethods.LearningLessonPromote,
            ProtocolMethods.LearningLessonReject);
        return map;
    }
}
