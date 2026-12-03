namespace Mariliz.Application.Routines;

/// <summary>Modelos embutidos: só capacidades Direct de leitura ou preparação já existentes no Boot.</summary>
public static class RoutineTemplates
{
    public static readonly IReadOnlyList<RoutineTemplate> All =
    [
        new(
            "tpl-project-overview",
            "Resumo do projeto",
            "Lê o perfil tecnológico e o estado do Harness do projeto aberto.",
            [
                Step("engineering.project_overview"),
                Step("engineering.harness_status")
            ]),
        new(
            "tpl-project-report",
            "Relatório do projeto",
            "Gera o relatório determinístico de métricas, riscos, marcos e decisões.",
            [Step("management.report")]),
        new(
            "tpl-risks-and-flow",
            "Riscos e andamento",
            "Consulta os riscos atuais e os indicadores de fluxo do projeto.",
            [
                Step("management.risks"),
                Step("management.tracking")
            ]),
        new(
            "tpl-recent-activity",
            "Atividade recente",
            "Lê a linha do tempo e as execuções recentes do projeto.",
            [
                Step("platform.timeline"),
                Step("platform.runs")
            ]),
        new(
            "tpl-audit-and-timeline",
            "Auditoria e linha do tempo",
            "Consulta a trilha de auditoria e o que aconteceu recentemente no projeto.",
            [
                Step("platform.audit"),
                Step("platform.timeline")
            ]),
        new(
            "tpl-risks-report",
            "Riscos e relatório",
            "Lê os riscos atuais e gera o relatório determinístico do projeto.",
            [
                Step("management.risks"),
                Step("management.report")
            ])
    ];

    public static RoutineTemplate? Find(string id) => All.FirstOrDefault(item => item.Id == id);

    private static RoutineStep Step(string capabilityId) => new()
    {
        Id = "step-" + capabilityId.Replace('.', '-'),
        CapabilityId = capabilityId
    };
}
