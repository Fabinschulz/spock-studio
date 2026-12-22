using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

internal sealed class EngineeringRequestHandler(
    TechnologyProfileService profiles,
    ProjectKnowledgeService? knowledge,
    KnowledgeRefreshService? knowledgeRefresh,
    HarnessStatusService? harness,
    HarnessRevisionService? revisions,
    HarnessEvalService? harnessEvals,
    McpInventoryService? mcp,
    ProjectMapService? map = null,
    ProjectContentSearchService? contentSearch = null) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Engineering;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.EngineeringProfile => Profile(profiles.Get(p.Str("projectId"))),
        ProtocolMethods.EngineeringAnalyze => Profile(await profiles.RefreshAsync(p.Str("projectId"), ct)),
        ProtocolMethods.EngineeringKnowledge => IntegrationJson.Node(await Knowledge().InspectAsync(p.Str("projectId"), ct))!.AsObject(),
        // A atualização é do motor, não do pedido: quem espera recebe o resultado se ela terminar logo, ou o estado e "running".
        ProtocolMethods.EngineeringKnowledgeRefresh => IntegrationJson.Node(await KnowledgeRefresh().RefreshOrContinueAsync(p.Str("projectId"), ct))!.AsObject(),
        ProtocolMethods.EngineeringKnowledgeRefreshStatus => IntegrationJson.Node(KnowledgeRefresh().Status(p.Str("projectId")))!.AsObject(),
        // As contagens do mapa: só leitura do índice, sem ligar a inteligência local.
        ProtocolMethods.EngineeringKnowledgeMap => IntegrationJson.Node(await Map().ReadAsync(p.Str("projectId"), ct))!.AsObject(),
        // O mapa para a tela (módulos, ou os arquivos de um módulo): só leitura do índice, também sem ligar a inteligência local.
        ProtocolMethods.EngineeringKnowledgeGraph => IntegrationJson.Node(await Map().GraphAsync(p.Str("projectId"), p.OptionalStr("module"), ct))!.AsObject(),
        // Commits por mês (projeto e módulos) para a vista Evolução: só contagem, lida do índice, sem ligar a inteligência local.
        ProtocolMethods.EngineeringKnowledgeSeries => IntegrationJson.Node(await Map().SeriesAsync(p.Str("projectId"), ct))!.AsObject(),
        // O impacto de um arquivo do mapa (quem depende dele, até a profundidade pedida, com força, caminho, pontos cegos e corte): a mesma travessia da spock_impact, só leitura do índice.
        ProtocolMethods.EngineeringKnowledgeReach => IntegrationJson.Node(await Map().ReachAsync(p.Str("projectId"), p.Str("target"), p.OptionalInt("depth") ?? ReachQuery.DefaultDepth, ct))!.AsObject(),
        // A busca por conteúdo para marcar no mapa: os melhores trechos do índice, sem o corpo, e também sem ligar a inteligência local.
        ProtocolMethods.EngineeringKnowledgeSearch => IntegrationJson.Node(await ContentSearch().SearchAsync(p.Str("projectId"), p.Str("query"), ct, p.StringList("areas")))!.AsObject(),
        ProtocolMethods.EngineeringKnowledgeExcerpts => IntegrationJson.Node(await ContentSearch().ExcerptsAsync(p.Str("projectId"), p.Str("query"), ct))!.AsObject(),
        ProtocolMethods.EngineeringHarness => IntegrationJson.Node(Harness().Inspect(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.EngineeringCatalog => IntegrationJson.Node(new HarnessCatalogService(harness).Read(p.OptionalStr("projectId")))!.AsObject(),
        ProtocolMethods.EngineeringPolicy => IntegrationJson.Node(AgentPolicyService.Read())!.AsObject(),
        ProtocolMethods.EngineeringMcp => IntegrationJson.Node(Mcp().Read(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.EngineeringRevisions => IntegrationJson.Node(Revisions().Read(p.Str("projectId")))!.AsObject(),
        ProtocolMethods.EngineeringHarnessEvals => IntegrationJson.Node(HarnessEvals().Read(p.Str("projectId")))!.AsObject(),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private JsonObject Profile(TechnologyProfile? profile) => new()
    {
        ["profile"] = IntegrationJson.Node(profile),
        ["compatibility"] = IntegrationJson.Node(profiles.Compatibility(profile))
    };

    private ProjectKnowledgeService Knowledge() =>
        knowledge ?? throw new EngineException("KNOWLEDGE_UNAVAILABLE", "A visão de conhecimento não está disponível nesta sessão do motor.");

    private KnowledgeRefreshService KnowledgeRefresh() =>
        knowledgeRefresh ?? throw new EngineException("KNOWLEDGE_UNAVAILABLE", "A atualização do índice não está disponível nesta sessão do motor.");

    private ProjectMapService Map() =>
        map ?? throw new EngineException("KNOWLEDGE_UNAVAILABLE", "O mapa do conhecimento não está disponível nesta sessão do motor.");

    private ProjectContentSearchService ContentSearch() =>
        contentSearch ?? throw new EngineException("KNOWLEDGE_UNAVAILABLE", "A busca por conteúdo não está disponível nesta sessão do motor.");

    private HarnessStatusService Harness() =>
        harness ?? throw new EngineException("HARNESS_STATUS_UNAVAILABLE", "O estado do Harness não está disponível nesta sessão do motor.");

    private McpInventoryService Mcp() =>
        mcp ?? throw new EngineException("MCP_INVENTORY_UNAVAILABLE", "O inventário de MCP não está disponível nesta sessão do motor.");

    private HarnessEvalService HarnessEvals() =>
        harnessEvals ?? throw new EngineException("HARNESS_EVALS_UNAVAILABLE", "Os resultados dos evals do Harness não estão disponíveis nesta sessão do motor.");

    private HarnessRevisionService Revisions() =>
        revisions ?? throw new EngineException("HARNESS_REVISIONS_UNAVAILABLE", "As revisões do Harness não estão disponíveis nesta sessão do motor.");
}
