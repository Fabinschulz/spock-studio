namespace Mariliz.Application.Audit;

// Os nomes gravados no arquivo de auditoria. Quem grava e a trilha do projeto que os descreve leem daqui, e o
// teste de cobertura exige descrição própria para toda ação de projeto.
public static class AuditActions
{
    public const string IntegrationLinked = "integration.linked";
    public const string IntegrationScopeChanged = "integration.scope_changed";
    public const string IntegrationUnlinked = "integration.unlinked";
    public const string IntegrationSynced = "integration.synced";
    public const string IntegrationPullRequestRead = "integration.pullrequest_read";
    public const string IntegrationSyncListenerFailed = "integration.sync_listener_failed";
    public const string IntegrationSyncBookkeepingFailed = "integration.sync_bookkeeping_failed";
    public const string IntegrationWorkItemPrepared = "integration.work_item_prepared";
    // Cada tentativa de escrever num pull request: quem, qual ação, qual PR, o resultado e o traceId da tarefa; nunca o texto enviado nem a credencial.
    public const string IntegrationPullRequestWrite = "integration.pullrequest_write";
    public const string IntegrationAttachmentInterpreted = "integration.attachment_interpreted";

    public const string ConnectionCreated = "connection.created";
    public const string ConnectionCredentialUpdated = "connection.credential_updated";
    public const string ConnectionDisconnected = "connection.disconnected";
    public const string ConnectionRemoved = "connection.removed";
    public const string ConnectionOAuthRenewed = "connection.oauth_renewed";
    public const string ConnectionAuthLost = "connection.auth_lost";

    public const string CloudLinked = "cloud.linked";
    public const string CloudScopeChanged = "cloud.scope_changed";
    public const string CloudUnlinked = "cloud.unlinked";
    public const string CloudRead = "cloud.read";
    public const string CloudConnectionCreated = "cloud.connection_created";
    public const string CloudConnectionValidated = "cloud.connection_validated";
    public const string CloudPermissionsChecked = "cloud.permissions_checked";
    public const string CloudConnectionRemoved = "cloud.connection_removed";
    public const string CloudConnectionLogin = "cloud.connection_login";

    public const string DecisionRecorded = "decision.recorded";
    public const string KnowledgeProposed = "knowledge.proposed";
    public const string KnowledgeApproved = "knowledge.approved";
    public const string KnowledgeRejected = "knowledge.rejected";
    public const string KnowledgeInvalidated = "knowledge.invalidated";
    public const string KnowledgePublished = "knowledge.published";
    public const string KnowledgeUnpublished = "knowledge.unpublished";
    public const string KnowledgeImported = "knowledge.imported";
    public const string SharedKnowledgePromoted = "knowledge.shared_promoted";
    public const string SharedKnowledgeDemoted = "knowledge.shared_demoted";
    public const string SharedKnowledgeConsumption = "knowledge.shared_consumption";
    public const string SharedKnowledgeRead = "knowledge.shared_read";
    public const string IdeContextRead = "ide.context_read";
    public const string IdeBootstrap = "ide.bootstrap";
    public const string IdePrompt = "ide.prompt";
    public const string IdeStop = "ide.stop";
    public const string IdeBoot = "ide.boot";
    public const string IdeDenied = "ide.denied";
    public const string IdeIndexRefreshed = "ide.index_refreshed";
    public const string IdeConfigured = "ide.configured";
    public const string RunLinked = "run.linked";
    public const string RunUnlinked = "run.unlinked";
    public const string ProfileRefreshed = "engineering.profile_refreshed";
    public const string AssistantAnswered = "management.assistant_answered";
    public const string InvestigationAnswered = "management.investigation_answered";
    public const string PortfolioAnswered = "management.portfolio_answered";
    public const string BootStarted = "boot.started";
    public const string BootFinished = "boot.finished";
    public const string BootIntentModel = "boot.intent_model";
    public const string ConversationTurn = "conversation.turn";
    public const string QualityReviewed = "quality.reviewed";
    public const string QualityFindingDecided = "quality.finding_decided";
    public const string QualityDeliveryDecided = "quality.delivery_decided";
    public const string QualityCheckAuthorized = "quality.check_authorized";
    public const string QualityCheckRevoked = "quality.check_revoked";
    public const string QualityCheckRun = "quality.check_run";
    public const string QualityAssessmentCreated = "quality.assessment_created";
    public const string QualityAssessmentChecked = "quality.assessment_checked";
    // O registro diz que houve credencial de teste e quando saiu; o usuário e a senha nunca chegam aqui.
    public const string QualityAssessmentCredentialsSet = "quality.assessment_credentials_set";
    public const string QualityAssessmentCredentialsDiscarded = "quality.assessment_credentials_discarded";
    public const string QualityAssessmentCancelled = "quality.assessment_cancelled";
    public const string QualityAssessmentRemoved = "quality.assessment_removed";
    public const string QualityAssessmentPlanSet = "quality.assessment_plan_set";
    public const string QualityAssessmentSurfaceScanned = "quality.assessment_surface_scanned";
    public const string QualityAssessmentSurfaceObserved = "quality.assessment_surface_observed";
    public const string QualityAssessmentPlanApproved = "quality.assessment_plan_approved";
    public const string QualityAssessmentRunStarted = "quality.assessment_run_started";
    public const string QualityAssessmentRunFinished = "quality.assessment_run_finished";
    public const string QualityAssessmentRunPaused = "quality.assessment_run_paused";
    public const string QualityAssessmentRunResumed = "quality.assessment_run_resumed";
    // Pacote exportável e comentário da pessoa sobre uma evidência. Só ids, contagens e tamanhos: nem o texto do comentário nem o caminho da pasta entram.
    public const string QualityPackageExported = "quality.package_exported";
    public const string QualityEvidenceCommented = "quality.evidence_commented";
    // Comentário da prontidão da tarefa no ticket: só sai com a confirmação da pessoa. Leva a chave, a rodada e o desfecho, nunca o texto do comentário.
    public const string ReadinessTicketComment = "readiness.ticket_comment";
    // Publicação no Jira: a confirmação da pessoa (antes de qualquer envio) e o desfecho. Leva chaves e endereços do que foi criado, nunca o texto.
    public const string QualityPublicationConfirmed = "quality.publication_confirmed";
    public const string QualityPublicationFinished = "quality.publication_finished";
    // Dados de teste (T6). Só identificadores, contagens e códigos: nenhum valor de coluna, nenhum usuário, nenhuma senha.
    public const string QualityDataTargetSet = "quality.data_target_set";
    public const string QualityDataTargetCleared = "quality.data_target_cleared";
    public const string QualityDataCredentialsSet = "quality.data_credentials_set";
    public const string QualityDataCredentialsDiscarded = "quality.data_credentials_discarded";
    public const string QualityDataPlanSet = "quality.data_plan_set";
    public const string QualityDataPrepared = "quality.data_prepared";
    public const string QualityDataCleaned = "quality.data_cleaned";

    // O que mexeu na tarefa do ciclo: o detalhe leva o taskId como traceId, o passo e o tipo do artefato, nunca a chave do item nem conteúdo.
    public const string PipelineProgress = "pipeline.progress";

    // Cada pedido recusado porque o canal não é o da pessoa (ou declarou outro ator): método, canal, papel e motivo; nunca os parâmetros nem a credencial.
    public const string ChannelDenied = "channel.denied";

    // A regra "sempre permitir" nunca nasce, vale ou deixa de valer sem um registro aqui. Só o motor grava estas.
    public const string PermissionRuleCreated = "permission_rule.created";
    public const string PermissionRuleRevoked = "permission_rule.revoked";
    public const string PermissionRuleUsed = "permission_rule.used";
    public const string PermissionRuleSkipped = "permission_rule.skipped";
    public const string PermissionRuleFileQuarantined = "permission_rule.file_quarantined";

    // Preparação do ambiente isolado de uma tarefa. O clone vale para o computador (é compartilhado entre tarefas e projetos).
    public const string RepositoryPrepared = "repository.prepared";
    public const string RepositoryCloned = "repository.cloned";
    public const string RepositoryCloneRemoved = "repository.clone_removed";
    public const string WorkspaceDiscarded = "workspace.discarded";

    public const string IacValidate = "iac.validate";
    public const string IacPlan = "iac.plan";
    public const string IacDrift = "iac.drift";
    public const string IacApply = "iac.apply";
    public const string IacApplyApproved = "iac.apply_approved";
    public const string IacDriftScheduleChanged = "iac.drift_schedule_changed";
    public const string IacDriftScheduleFailed = "iac.drift_schedule_failed";
    public const string IacBootstrapWritten = "iac.bootstrap_written";
    public const string IacGenerated = "iac.generated";
    public const string IacArchitectureDrafted = "iac.architecture_drafted";
    public const string IacStateRead = "iac.state_read";
    public const string IacStateUnlocked = "iac.state_unlocked";
    public const string IacRuntimePinned = "iac.runtime.pinned";
    public const string IacRuntimeUnpinned = "iac.runtime.unpinned";
    public const string IacRuntimeInstalled = "iac.runtime.installed";
    public const string IacRuntimeInstallFailed = "iac.runtime.install_failed";
    public const string IacRuntimeInstallBlocked = "iac.runtime.install_blocked";
    public const string IacRuntimeDeclined = "iac.runtime.declined";
    public const string IacRuntimeRemoved = "iac.runtime.removed";
    public const string IacRuntimeAdopted = "iac.runtime.adopted";
    public const string IacRuntimeAdoptBlocked = "iac.runtime.adopt_blocked";

    // Valem para o computador inteiro, não para um projeto: não carregam projectId e não entram na trilha de um projeto.
    public static readonly IReadOnlySet<string> MachineWide = new HashSet<string>(StringComparer.Ordinal)
    {
        PortfolioAnswered, ChannelDenied, RepositoryCloned, RepositoryCloneRemoved,
        IacRuntimeInstalled, IacRuntimeInstallFailed, IacRuntimeInstallBlocked, IacRuntimeDeclined,
        IacRuntimeRemoved, IacRuntimeAdopted, IacRuntimeAdoptBlocked
    };

    public static bool IsConnection(string action) =>
        action.StartsWith("connection.", StringComparison.Ordinal)
        || action.StartsWith("cloud.connection_", StringComparison.Ordinal)
        || action == CloudPermissionsChecked;
}
