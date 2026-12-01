using Mariliz.Application.Iac;
using Mariliz.Application.Management;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Context;

/// <summary>
/// De onde as intenções além do bootstrap leem o que já foi apurado. Cada fonte é opcional: sem ela, a intenção responde com a
/// limitação dita, nunca com um pacote que finge ter dado. O bootstrap não usa nenhuma, e por isso o hook de sessão não paga por elas.
/// </summary>
/// <param name="Management">A gestão já filtrada para a IDE: fonte fechada nem entra nos números. Montada só quando a intenção a pede.</param>
/// <param name="Decisions">As decisões que a equipe registrou.</param>
/// <param name="Reviews">As revisões da Qualidade e as decisões da pessoa sobre elas, só para leitura.</param>
/// <param name="IacLayout">As pastas de infraestrutura como código do projeto.</param>
/// <param name="IacHistory">As operações de IaC do projeto, da mais recente para a mais antiga.</param>
public sealed record ContextSources(
    Func<ManagementService>? Management = null,
    IDecisionStore? Decisions = null,
    IReviewReader? Reviews = null,
    Func<string, IacProjectLayout>? IacLayout = null,
    Func<string, IReadOnlyList<IacOperation>>? IacHistory = null);
