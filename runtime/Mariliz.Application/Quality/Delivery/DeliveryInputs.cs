using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

/// <param name="Items">Os critérios, um por entrada.</param>
/// <param name="Origin">Ver <see cref="CriteriaOrigins"/>.</param>
/// <param name="Marks">Como um teste cita cada critério; só os de história do backlog têm.</param>
public sealed record DeliveryCriteria(IReadOnlyList<string> Items, string Origin, IReadOnlyList<CriterionMark>? Marks = null);

/// <summary>A marca de um critério de história: <c>US-8 CA2</c> é a segunda caixa de aceite da US-8 no backlog.</summary>
/// <param name="Text">O texto do critério, como entrou em <see cref="DeliveryCriteria.Items"/>.</param>
public sealed record CriterionMark(string Text, int Story, int Position)
{
    public string Label => $"US-{Story} CA{Position}";
}

/// <param name="Paths">Arquivos ou áreas que o passo toca: caminho exato, pasta (termina em /) ou padrão com * e **. Vazio: o passo não é conferível contra o diff.</param>
public sealed record DeliveryPlanStep(string Id, string Title, IReadOnlyList<string> Paths);

/// <param name="Source">De onde o plano veio (informado, brief do Boot, workflow); entra só nas fontes do indicador.</param>
public sealed record DeliveryPlan(string Source, IReadOnlyList<DeliveryPlanStep> Steps);

/// <summary>
/// Tudo o que a avaliação lê, e nada além: o que faltar vira indicador "não mensurável", nunca um palpite. A função que avalia não lê
/// disco, relógio, git nem rede; quem monta isto é que lê (<see cref="DeliveryEvaluationService"/>).
/// </summary>
/// <param name="Freshness">fresh, stale, unknown ou not_applicable, como em spock_delivery_check.</param>
/// <param name="Changes">As alterações que a revisão leu, quando ainda são as mesmas. Nulo quando não se leu o diff ou ele já não é o revisado.</param>
/// <param name="ExtraGates">Resultados de build e teste que não estão na revisão (por exemplo, rodados depois dela).</param>
/// <param name="VisualCheckOffered">O projeto tem o script check:visual, na pasta autorizada ou na cópia da tarefa.</param>
public sealed record DeliveryInputs(
    ReviewView View,
    string Freshness,
    DeliveryCriteria? Criteria,
    DeliveryPlan? Plan,
    IReadOnlyList<ChangedFile>? Changes,
    IReadOnlyList<GateResult>? ExtraGates = null,
    bool VisualCheckOffered = false);
