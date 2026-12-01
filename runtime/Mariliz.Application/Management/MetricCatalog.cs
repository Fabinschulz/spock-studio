namespace Mariliz.Application.Management;

/// <param name="Id">O mesmo id que os cálculos e as leituras do Boot usam.</param>
/// <param name="Definition">Uma frase: o que o número diz.</param>
/// <param name="Formula">Como o motor chega nele, com os limiares que valem hoje.</param>
/// <param name="Period">A janela de tempo, ou "agora" para o retrato do momento.</param>
/// <param name="Limitations">O que o número não diz e quando ele falta.</param>
public sealed record MetricDefinition(string Id, string Label, string Unit, string Definition, string Formula, string Source, string Period,
    IReadOnlyList<string> Limitations);

// O que cada número de gestão significa, num lugar só, versionado. Quem lê um indicador (a tela, o assistente, a IDE pelo Boot) cita
// o id e a versão do catálogo; mudar uma fórmula ou um limiar sem subir a versão é o que o teste do catálogo impede.
public static class MetricCatalog
{
    /// <summary>Sobe quando uma definição, fórmula ou limiar muda.</summary>
    public const int Version = 2;

    public const string SyncedItems = "Itens sincronizados das ferramentas vinculadas ao projeto (GitHub e Jira), na última sincronização completa de cada uma.";

    private static readonly string FlowPeriod =
        $"As últimas N semanas, de {ManagementService.MinWeeks} a {ManagementService.MaxWeeks} (padrão {ManagementService.DefaultWeeks}), terminando agora.";

    public static readonly IReadOnlyList<MetricDefinition> All =
    [
        new("wip", "Em andamento", "itens",
            "Quantos itens estão agora na categoria \"em andamento\".",
            "Contagem dos itens cuja categoria de status é \"em andamento\".",
            SyncedItems, "Agora",
            ["Depende de a ferramenta classificar o status; um status sem categoria clara não entra.", FlowCalculator.NoItems]),

        new("throughput", "Entregas por semana", "itens/semana",
            "Quantos itens foram entregues em cada janela de 7 dias e a média do período.",
            "Itens entregues (concluídos com data de fechamento, fora os \"não planejado\", duplicados e pull requests fechados sem merge) por janela de 7 dias; média = total ÷ semanas.",
            SyncedItems, FlowPeriod,
            ["No Jira, item concluído sem data de resolução não pode ser contado.", "Tipos de dado não são somados: um pull request e a issue que ele fecha são o mesmo trabalho."]),

        new("leadTime", "Lead time", "dias",
            "Tempo entre a criação e a entrega dos itens entregues no período.",
            $"Mediana e percentil 85 de (fechamento − criação) dos itens entregues no período; precisa de ao menos {FlowCalculator.MinLeadTimeSample} itens.",
            SyncedItems, FlowPeriod,
            [$"Com menos de {FlowCalculator.MinLeadTimeSample} itens entregues no período, não há valor.", "Mede itens que terminaram: o trabalho que ainda está aberto não entra."]),

        new("cycleTime", "Cycle time", "dias",
            "Tempo entre o início do trabalho e a entrega dos itens entregues no período.",
            $"Mediana e percentil 85 de (fechamento − primeira mudança para um status \"em andamento\"); precisa de ao menos {FlowCalculator.MinLeadTimeSample} itens com início conhecido.",
            SyncedItems, FlowPeriod,
            [FlowCalculator.NoStartInformation, "Item entregue sem início conhecido fica fora e é contado à parte."]),

        new("blocked", "Bloqueados", "itens",
            "Quantos itens abertos estão bloqueados.",
            "Itens abertos com o rótulo \"blocked\" ou \"bloqueado\" ou com um vínculo \"is blocked by\" do Jira.",
            SyncedItems, "Agora",
            ["Só o Jira informa o vínculo; sem ele, o número vale só para rótulos.", "Um tipo de vínculo diferente do padrão \"Blocks\" não é lido."]),

        new("overdue", "Atrasados", "itens",
            "Quantos itens abertos passaram do prazo.",
            "Itens abertos cujo prazo é anterior a hoje (UTC).",
            SyncedItems, "Agora",
            ["Item sem prazo informado não conta como atrasado: não se sabe.", "Se a fonte não informa prazo para nenhum item, não há valor."]),

        new("forecast", "Previsão de entrega", "semanas",
            "Quando o trabalho aberto deve terminar, em três cenários.",
            ForecastCalculator.Method + " Cenários: otimista, provável e conservador (percentis da simulação).",
            SyncedItems, "O histórico de entregas por semana, de 6 a 12 semanas.",
            [.. ForecastCalculator.Assumptions, .. ForecastCalculator.Limitations]),

        new("milestoneOutlook", "Situação dos marcos", "situação",
            "Se cada marco cabe no prazo que o provedor guarda.",
            "Compara o prazo com a previsão do que falta no marco: no prazo se o cenário conservador cabe; em risco se só o provável cabe; atrasado se nem o provável cabe; vencido se o prazo passou com itens abertos.",
            SyncedItems, "Agora",
            [.. MilestoneCalculator.Assumptions, .. MilestoneCalculator.Limitations]),

        new("riskRules", "Riscos por regra", "riscos",
            "Riscos que as regras do motor encontram nos itens, com a evidência de cada um.",
            $"Regras: {string.Join(", ", RiskRules.All)}. Cada uma tem um limiar fixo; a tendência compara as últimas {RiskRules.CompareWeeks} semanas com as anteriores. {DeliveryPendingRule.Id} olha a última revisão da Qualidade de cada item: há risco enquanto ela tem bloqueio aberto e a entrega não foi aprovada.",
            SyncedItems, "Agora, com a tendência das últimas semanas",
            ["Só regras: nenhum risco vem de modelo de IA.", "Com fonte incompleta, um risco pode parecer resolvido só porque o item ainda não chegou."])
    ];

    public static MetricDefinition? Find(string id) => All.FirstOrDefault(metric => metric.Id == id);

    public static MetricDefinition Get(string id) => Find(id) ?? throw new InvalidOperationException($"A métrica '{id}' não está no catálogo.");
}
