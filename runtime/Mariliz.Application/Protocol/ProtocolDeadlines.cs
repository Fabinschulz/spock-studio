using Mariliz.Application.Ideas;
using Mariliz.Application.Iac;
using Mariliz.Application.Management.Investigation;
using Mariliz.Application.Models;

namespace Mariliz.Application.Protocol;

// Quanto o host deve esperar por cada método longo, anunciado no engine.hello. Antes o host tinha a própria
// tabela: um método novo ou um prazo mudado no motor caía nos 120 s padrão sem aviso, e a tela mostrava ENGINE_TIMEOUT
// com o motor ainda trabalhando. Cada espera é o prazo do motor mais uma folga; quem não está aqui fica com o padrão do
// host.
public static class ProtocolDeadlines
{
    // O que o motor faz fora do prazo medido (ler o pedido, gravar o resultado, responder).
    public static readonly TimeSpan InvestigationMargin = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan DownloadMargin = TimeSpan.FromSeconds(60);

    // O desenho da infraestrutura pode pedir duas respostas ao modelo.
    public static readonly TimeSpan ArchitectDraft = TimeSpan.FromSeconds(180);

    // O Boot executa em sequência as leituras de vários domínios (a análise do projeto lê as pastas; a lista de agentes roda os
    // programas instalados). Cada leitura tem o próprio prazo, e o Boot não passa disso por muito.
    public static readonly TimeSpan Boot = TimeSpan.FromSeconds(300);

    // Até quatro chamadas ao modelo de 60 s e oito leituras do catálogo entre elas (ADR-0020).
    public static readonly TimeSpan Conversation = TimeSpan.FromSeconds(420);

    // Cinco chamadas de git de 60 s, a análise de arquitetura do projeto inteiro e, se pedidas, duas chamadas de modelo e até quatro
    // verificações do projeto de 5 min cada. O motor tem prazos próprios para cada uma; este é o teto do pedido.
    public static readonly TimeSpan QualityReview = TimeSpan.FromMinutes(30);

    // O pedido espera a atualização por pouco tempo (KnowledgeRefreshService.ForegroundWait) e responde; o trabalho longo continua em
    // segundo plano, com o orçamento dele. A folga cobre a fila do projeto quando outra atualização está rodando.
    public static readonly TimeSpan KnowledgeRefresh = TimeSpan.FromMinutes(2);

    // Cada etapa da ideia pode pedir duas respostas ao modelo (a segunda corrige o que as checagens recusaram), e cada uma tem o
    // prazo de chat do motor. Com os 120 s padrão do host, uma Arquitetura lenta dava ENGINE_TIMEOUT com o motor ainda trabalhando.
    public static TimeSpan IdeaDraft => ModelTimeouts.Chat * IdeaArchitectService.MaxAttempts + InvestigationMargin;

    // Clone (até 20 min), busca da base (2 min) e a worktree (3 min); se pedidos, todos os submódulos juntos (até 30 min) e o LFS (até 20 min).
    public static readonly TimeSpan RepositoryPrepare = TimeSpan.FromMinutes(90);

    // Até 50 itens por limpeza, cada um com a leitura do git e a remoção da pasta (até 2 min).
    public static readonly TimeSpan RepositoryCleanup = TimeSpan.FromMinutes(30);

    // Até 100 itens, cada um com uma busca no índice e até três consultas ao mapa de dependências.
    public static readonly TimeSpan Planning = TimeSpan.FromMinutes(5);

    // Consulta o mapa do projeto e, a pedido, o modelo (no máximo 25 s): bem abaixo do planejamento.
    public static readonly TimeSpan Readiness = TimeSpan.FromMinutes(2);

    // A avaliação da entrega e o ambiente da tarefa leem o git do projeto.
    public static readonly TimeSpan PipelineRegister = TimeSpan.FromMinutes(3);

    // Preparar e confirmar uma operação de PR fazem até uns dez pedidos ao provedor, cada um com teto de 20 s.
    public static readonly TimeSpan PullRequestWrite = TimeSpan.FromMinutes(3);

    // O orçamento da pré-checagem (PreflightBudget.Default.Total) mais a folga de ler o pedido e responder.
    public static readonly TimeSpan PreflightCheck = Mariliz.Application.Preflight.PreflightBudget.Default.Total + InvestigationMargin;

    // O git da worktree (diff contra a base, até 60 s por leitura) e o mapa de rotas, que manda o código ao runtime de IA.
    public static readonly TimeSpan QualityHandoffPrepare = TimeSpan.FromMinutes(5);

    // A leitura de imagem espera o modelo com visão (ModelVisionReader.DefaultTimeout) e o PDF tem o orçamento de leitura dele; vale o maior mais a folga.
    public static readonly TimeSpan AttachmentInterpret = Mariliz.Application.Integrations.ModelVisionReader.DefaultTimeout + InvestigationMargin;

    public static readonly IReadOnlyDictionary<string, TimeSpan> ByMethod = Build();

    private static Dictionary<string, TimeSpan> Build()
    {
        var waits = new Dictionary<string, TimeSpan>(StringComparer.Ordinal)
        {
            // Antes de falar com o runtime, a investigação pode esperar o índice do projeto ficar em dia.
            [ProtocolMethods.ManagementInvestigate] = InvestigationService.MemoryRefreshBudget + InvestigationService.StandardDeadline + InvestigationMargin,
            [ProtocolMethods.IacArchitectDraft] = ArchitectDraft,
            [ProtocolMethods.IdeaDraft] = IdeaDraft,
            [ProtocolMethods.IacRuntimeInstall] = IacTimeouts.Download + DownloadMargin,
            [ProtocolMethods.BootStart] = Boot,
            [ProtocolMethods.BootProject] = Boot,
            [ProtocolMethods.BootResume] = Boot,
            [ProtocolMethods.ConversationTurn] = Conversation,
            [ProtocolMethods.QualityReviewStart] = QualityReview,
            [ProtocolMethods.EngineeringKnowledgeRefresh] = KnowledgeRefresh,
            [ProtocolMethods.RepositoryPrepare] = RepositoryPrepare,
            [ProtocolMethods.RepositoryCleanup] = RepositoryCleanup,
            [ProtocolMethods.RepositoryAutoCleanup] = RepositoryCleanup,
            [ProtocolMethods.PlanningAnalyze] = Planning,
            [ProtocolMethods.PlanningAdjust] = Planning,
            [ProtocolMethods.TaskReadinessEvaluate] = Readiness,
            [ProtocolMethods.TaskReadinessTicketRegister] = Readiness,
            [ProtocolMethods.PipelineTaskRegister] = PipelineRegister,
            [ProtocolMethods.PipelineTaskSync] = PipelineRegister,
            [ProtocolMethods.PipelineDecisionAnalyze] = PipelineRegister,
            [ProtocolMethods.PipelineDecisionApprove] = PipelineRegister,
            [ProtocolMethods.PipelineDecisionRequestChanges] = PipelineRegister,
            [ProtocolMethods.PipelineDecisionReject] = PipelineRegister,
            [ProtocolMethods.ManagementPullRequestPrepare] = PullRequestWrite,
            [ProtocolMethods.ManagementPullRequestConfirm] = PullRequestWrite,
            [ProtocolMethods.LearningLessonEvaluate] = Planning,
            [ProtocolMethods.IntegrationPreflight] = PreflightCheck,
            [ProtocolMethods.IntegrationAttachmentInterpret] = AttachmentInterpret,
            [ProtocolMethods.QualityHandoffPrepare] = QualityHandoffPrepare
        };
        foreach (var (method, total) in IacTimeouts.ByMethod) waits[method] = total + IacTimeouts.HostMargin;
        return waits;
    }
}
