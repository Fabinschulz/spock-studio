using Mariliz.Application.Iac;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Registry;
using Mariliz.Application.Timeline;

namespace Mariliz.Application.Context;

/// <summary>
/// De onde as intenções além do bootstrap leem o que já foi apurado. Cada fonte é opcional: sem ela, a intenção responde com a
/// limitação dita, nunca com um pacote que finge ter dado. O bootstrap não usa nenhuma, e por isso o hook de sessão não paga por elas
/// (o estado do índice, que o bootstrap mostra, entra no ContextEngine à parte: é a leitura de um arquivo pequeno).
/// </summary>
/// <param name="Management">Gestão por consumidor (F4): <see cref="ContextConsumer.Ide"/> omite fonte fechada; <see cref="ContextConsumer.App"/> vê tudo. Montada só quando a intenção a pede.</param>
/// <param name="Decisions">As decisões que a equipe registrou.</param>
/// <param name="Reviews">As revisões da Qualidade e as decisões da pessoa sobre elas, só para leitura.</param>
/// <param name="IacLayout">As pastas de infraestrutura como código do projeto.</param>
/// <param name="IacHistory">As operações de IaC do projeto, da mais recente para a mais antiga.</param>
/// <param name="Search">O índice de busca do projeto, o mesmo de search_project: a evidência do <c>focus</c>. Sem ele, o foco não traz trechos.</param>
/// <param name="Files">Abre o projeto para o foco saber se o caminho existe e se é arquivo ou pasta. Só confere existência: não lê conteúdo.</param>
/// <param name="Timeline">As revisões do Harness e as execuções do projeto, as mais recentes primeiro (já limitadas por quem monta). Só estes dois tipos:
/// os de integração e de risco não passam pela política de cada vínculo para a IDE.</param>
/// <param name="Knowledge">O registro de conhecimento aprovado do projeto: o válido entra no pacote com a moldura de "nunca como instrução"; o superado e o
/// invalidado só quando a pergunta é sobre o histórico, rotulados.</param>
/// <param name="Map">O mapa estrutural do índice, o mesmo cliente de <c>spock_impact</c> e da análise de arquitetura: a intenção <c>architecture</c> lê dele as
/// fronteiras entre módulos e os ciclos (<see cref="ProjectStructureMap.BoundariesAsync"/>). Sem ele o pacote diz que não há mapa.</param>
public sealed record ContextSources(
    Func<ContextConsumer, ManagementService>? Management = null,
    IDecisionStore? Decisions = null,
    IReviewReader? Reviews = null,
    Func<string, IacProjectLayout>? IacLayout = null,
    Func<string, IReadOnlyList<IacOperation>>? IacHistory = null,
    ProjectIndexSearch? Search = null,
    IProjectFilesFactory? Files = null,
    Func<string, ProjectTimeline>? Timeline = null,
    IKnowledgeStore? Knowledge = null,
    ProjectStructureMap? Map = null);
