using Mariliz.Application.Integrations;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Management;

// Cruza a Qualidade com a Gestão: item sincronizado cuja última revisão ainda tem bloqueio aberto e cuja entrega ninguém aprovou.
// Só lê revisões e decisões; "bloqueio aberto" é o mesmo número que a tela de Qualidade mostra (ReviewDecisionService.Build).
public static class DeliveryPendingRule
{
    public const string Id = "delivery-pending";
    private const int ListedInEvidence = 5;

    /// <param name="visible">Ids das integrações que o consumidor enxerga; revisão de item de outra fonte não conta.</param>
    /// <param name="revealItem">Se a chave e o título do item podem sair para quem consome (a IDE só os recebe nos níveis que a política libera).</param>
    public static ProjectRisk? Evaluate(IReadOnlyList<ReviewRecord> reviews, DecisionLog decisions, IReadOnlySet<string> visible,
        Func<string, bool> revealItem, int maxItems)
    {
        var pending = reviews
            .Where(review => review.Origin is { } origin && visible.Contains(origin.IntegrationId))
            // Só a revisão mais recente de cada item vale: uma nova, limpa, encerra a pendência da anterior.
            .GroupBy(review => (review.Origin!.IntegrationId, Key: review.Origin.Key.ToUpperInvariant()))
            .Select(group => group.OrderByDescending(review => review.CreatedAt).ThenByDescending(review => review.Id, StringComparer.Ordinal).First())
            .Select(review => (Review: review, Status: ReviewDecisionService.Build(review, decisions).Status))
            .Where(entry => entry.Status.OpenBlocking > 0 && entry.Status.Delivery is not { Decision: DeliveryDecisions.Approved })
            .OrderBy(entry => entry.Review.CreatedAt)
            .ThenBy(entry => entry.Review.Id, StringComparer.Ordinal)
            .ToList();
        if (pending.Count == 0) return null;

        var evidence = new List<string>
        {
            $"{Count(pending.Count, "item com a última revisão da Qualidade ainda com bloqueio aberto", "itens com a última revisão da Qualidade ainda com bloqueio aberto")} e sem a entrega aprovada."
        };
        evidence.AddRange(pending.Take(ListedInEvidence).Select(entry => Line(entry.Review, entry.Status, revealItem(entry.Review.Origin!.IntegrationId))));
        if (pending.Count > ListedInEvidence) evidence.Add($"E mais {pending.Count - ListedInEvidence}.");

        return new ProjectRisk(
            Id,
            "Entrega com pendência",
            // Bloqueio é achado confirmado e grave (ou exigido pelo projeto): nunca baixo. Mesmo corte de 5 das regras vizinhas para alto.
            pending.Count >= 5 ? RiskSeverity.High : RiskSeverity.Medium,
            "A última revisão da Qualidade de um item sincronizado tem achado que bloqueia a entrega sem decisão que o resolva, e ninguém assinou a aprovação.",
            evidence,
            pending.Where(entry => revealItem(entry.Review.Origin!.IntegrationId)).Take(maxItems)
                .Select(entry => new RiskItem(DataKinds.Issues, entry.Review.Origin!.Key, entry.Review.Origin.Title)).ToList(),
            null,
            "Abrir a revisão na tela Qualidade, resolver cada bloqueio (corrigir, descartar ou aceitar o risco com justificativa) e assinar a aprovação da entrega.",
            RiskRules.Origin);
    }

    private static string Line(ReviewRecord review, ReviewStatus status, bool reveal)
    {
        var blockers = Count(status.OpenBlocking, "bloqueio aberto", "bloqueios abertos");
        var delivery = status.Delivery is null ? "sem decisão sobre a entrega" : "entrega recusada";
        var item = reveal ? $" do item {review.Origin!.Key}" : "";
        return $"Revisão {review.Id}{item}: {blockers}, {delivery}; feita em {review.CreatedAt:yyyy-MM-dd}.";
    }

    private static string Count(int value, string one, string many) => $"{value} {(value == 1 ? one : many)}";
}
