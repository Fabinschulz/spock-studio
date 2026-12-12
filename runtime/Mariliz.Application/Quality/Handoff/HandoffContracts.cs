using Mariliz.Application.Quality.Assessment;

namespace Mariliz.Application.Quality.Handoff;

/// <summary>A versão do formato do handoff gravado. Um registro de outra versão não é lido.</summary>
public static class HandoffContract
{
    public const string Version = "quality.handoff.v1";
}

public static class HandoffLimits
{
    public const int MaxFiles = 100;
    public const int MaxScreens = 60;
    public const int MaxScenarios = 30;
    public const int MaxVariables = 200;
    public const int MaxTitle = 120;
    public const int MaxSourceFiles = 30;
}

/// <summary>De onde saiu cada cenário sugerido: nunca de modelo. Quem lê sabe se o texto é do ticket, do pedido ao agente ou só da rota detectada.</summary>
public static class HandoffOrigins
{
    /// <summary>Um critério de aceite lido da descrição do item sincronizado (<see cref="ItemCriteriaReader"/>).</summary>
    public const string TicketCriterion = "ticket_criterion";

    /// <summary>Um critério de aceite escrito no pedido ao agente que o Spock guardou ao lado da worktree.</summary>
    public const string BriefCriterion = "brief_criterion";

    /// <summary>Abrir uma tela que o diff tocou e conferir que ela carrega e não suja o console: o único cenário que o motor sabe executar sem texto da pessoa.</summary>
    public const string RouteSmoke = "route_smoke";
}

public static class HandoffReasons
{
    public const string Direct = "direct";
    public const string Related = "related";
}

/// <summary>Os estados de um item do checklist, no vocabulário da pré-checagem do ciclo (EP-8).</summary>
public static class ChecklistStatuses
{
    public const string Ok = "ok";
    public const string Missing = "missing";
    public const string NotVerified = "not_verified";
    public const string NotApplicable = "not_applicable";
}

public static class HandoffErrors
{
    public const string NotFound = "HANDOFF_NOT_FOUND";
    public const string NoBranch = "HANDOFF_NO_BRANCH";
    public const string NoWorktree = "HANDOFF_NO_WORKTREE";
    public const string NoBase = "HANDOFF_NO_BASE";
    public const string NoReport = "HANDOFF_NO_REPORT";
    public const string TaskRequired = "HANDOFF_TASK_REQUIRED";
}

/// <param name="Frontend">O arquivo é de interface (tela, estilo, componente), não teste nem documentação.</param>
public sealed record HandoffFile(string Path, string Status, bool Frontend);

/// <param name="Present">O projeto tem um pacote de interface (React, Vue, Angular, Svelte, Next, Nuxt, Vite) ou arquivos de tela.</param>
/// <param name="Changed">A mudança tocou arquivo de interface: é isto que decide se a tarefa pede validação de tela.</param>
/// <param name="Frameworks">Os frameworks de interface achados nos pacotes, só os nomes.</param>
public sealed record HandoffFrontend(bool Present, bool Changed, IReadOnlyList<string> Frameworks, string Reason);

/// <param name="Available">O mapa de rotas foi lido da worktree. Sem ele não há tela a apontar: o motor não a inventa.</param>
/// <param name="LineAccurate">O mapa foi lido de uma worktree sem alteração fora do commit: as linhas do mapa são as do diff.</param>
public sealed record HandoffRouteMap(bool Available, string? Reason, int Pages, int Endpoints, bool LineAccurate);

/// <param name="Base">A referência de onde a branch da tarefa foi cortada e contra a qual o diff foi lido.</param>
public sealed record HandoffChange(
    string Branch, string Base, string? BaseCommit, string? Head, int ChangedFiles, bool Truncated, bool UncommittedChanges, IReadOnlyList<HandoffFile> Files);

/// <param name="Reason"><see cref="HandoffReasons"/>: <c>direct</c> (a declaração da tela ou o componente dela mudou) ou <c>related</c> (o arquivo comum mudou).</param>
/// <param name="Param">O caminho tem parâmetro (<c>/pedidos/:id</c>): não dá para abri-lo sem escolher um registro.</param>
public sealed record HandoffScreen(string Path, string Kind, string Reason, string File, int Line, bool Param);

public sealed record HandoffEndpoint(string Method, string Path, string Reason, string File);

/// <summary>Um agrupamento das telas afetadas pelo primeiro trecho do caminho. É contagem de rota, não conhecimento do fluxo de negócio.</summary>
public sealed record HandoffJourney(string Id, string Title, IReadOnlyList<string> Screens);

/// <param name="Source">O critério como estava escrito (ticket ou pedido); nulo no cenário de rota.</param>
/// <param name="Executable">O motor sabe montar passos para este cenário sem texto da pessoa. Só o de rota é; o de critério é um texto a transformar em passos.</param>
public sealed record HandoffScenario(string Id, string Title, string Origin, string? Source, string? Path, bool Executable);

/// <param name="Recommended"><c>local</c>, <c>development</c> ou <c>staging</c>. Produção nunca é recomendada nem aceita.</param>
public sealed record HandoffEnvironmentAdvice(string Recommended, string Reason, IReadOnlyList<string> Alternatives, string? BaseUrlHint, string? BaseUrlBasis);

/// <summary>Só o nome: o valor nunca é lido, guardado nem mostrado.</summary>
/// <param name="Secret">O nome tem cara de segredo (token, secret, key, password); a pessoa informa o valor, o Spock não guarda.</param>
/// <param name="NeedsValue">O modelo não traz um valor utilizável (vazio ou placeholder), ou o nome é de segredo: alguém precisa preencher. Só este booleano sai do valor lido.</param>
/// <param name="Sources">Os arquivos de modelo em que o nome aparece.</param>
public sealed record HandoffVariable(string Name, bool Secret, bool NeedsValue, IReadOnlyList<string> Sources);

/// <summary>Uma credencial que o cenário precisa e que só a pessoa tem. O valor entra pela credencial de teste da avaliação, na memória do motor.</summary>
public sealed record HandoffCredentialNeed(string Kind, string Reason);

public sealed record HandoffDataNeed(string Description, string Basis);

/// <summary>Um item do checklist de prontidão do ambiente local.</summary>
public sealed record ChecklistItem(string Id, string Label, string Status, string? Detail, string? Fix);

public sealed record StartCommand(string Source, string Name, string Command, int? Port);

public sealed record ExternalService(string Name, string Kind, string Source, int? Port);

/// <summary>
/// O que falta, ou não, para subir a aplicação desta worktree e testá-la. É leitura: nada é instalado, iniciado nem escrito.
/// </summary>
/// <param name="CanStart">Nenhum item essencial está ausente. Não prova que a aplicação sobe: o Spock não a inicia.</param>
public sealed record EnvironmentReadiness(
    bool WorktreeExists, bool CanStart, IReadOnlyList<ChecklistItem> Checklist, IReadOnlyList<string> Missing, IReadOnlyList<StartCommand> StartCommands,
    IReadOnlyList<ExternalService> Services, IReadOnlyList<int> Ports, IReadOnlyList<string> Limitations);

/// <summary>
/// A passagem da tarefa implementada para o QA: o que mudou, quais telas isso toca, o que vale testar e o que o ambiente precisa. Tudo calculado por
/// leitura (git, arquivos de modelo, mapa de rotas, texto do ticket); nenhum modelo. O que é detectado, sugerido e aprovado fica separado: a
/// aprovação do plano é da pessoa, pelo fluxo da avaliação, e nada daqui executa.
/// </summary>
/// <param name="TaskId">Nulo quando a tarefa do ciclo não existe: o handoff vale pela branch, mas não se liga a uma tarefa.</param>
/// <param name="InvolvesFrontend">A mudança tocou interface ou alguma tela do mapa. É o gatilho do cartão da Execução.</param>
/// <param name="DraftPlan">O rascunho do plano de testes só com o que o motor sabe montar (abrir a tela e conferir o console). A pessoa revisa e aprova pelo fluxo da avaliação.</param>
/// <param name="Hash">SHA-256 do conteúdo (sem este campo, sem a hora): o mesmo conteúdo dá o mesmo hash.</param>
public sealed record QaHandoff(
    string Contract,
    string ProjectId,
    string? TaskId,
    string? Key,
    DateTimeOffset CreatedAt,
    bool InvolvesFrontend,
    HandoffChange Change,
    HandoffFrontend Frontend,
    IReadOnlyList<string> Stacks,
    HandoffRouteMap RouteMap,
    IReadOnlyList<HandoffScreen> Screens,
    IReadOnlyList<HandoffEndpoint> Endpoints,
    IReadOnlyList<HandoffJourney> Journeys,
    IReadOnlyList<HandoffScenario> Scenarios,
    HandoffEnvironmentAdvice Environment,
    IReadOnlyList<HandoffVariable> Variables,
    IReadOnlyList<HandoffCredentialNeed> Credentials,
    IReadOnlyList<HandoffDataNeed> Data,
    EnvironmentReadiness Readiness,
    AssessmentPlan? DraftPlan,
    IReadOnlyList<string> Limitations,
    string Hash);

/// <summary>Onde o handoff ficou ligado à tarefa do ciclo: o artefato <c>qa_handoff</c> (tipo e hash, nunca o conteúdo).</summary>
public sealed record HandoffRegistration(string TaskId, string ArtifactId, bool Changed);

/// <param name="Registered">Nulo quando não havia tarefa do ciclo, com o motivo em <paramref name="NotRegisteredReason"/>.</param>
public sealed record HandoffOutcome(QaHandoff Handoff, HandoffRegistration? Registered, string? NotRegisteredReason);

/// <summary>A resposta de <c>quality.handoff.environment</c>: a prontidão do local e, se a pessoa pediu, a política e a resposta de um ambiente remoto.</summary>
public sealed record HandoffEnvironmentAnswer(EnvironmentReadiness Local, HandoffRemoteCheck? Remote);

/// <param name="Allowed">O ambiente passou pela política do QA (produção e rede interna sem autorização são recusadas).</param>
public sealed record HandoffRemoteCheck(string Kind, string BaseUrl, bool Allowed, string? Code, string? Message, EnvironmentCheck? Check);

/// <summary>O relatório do QA ligado à tarefa: o hash do relatório e a avaliação e execução de onde ele veio. Publicar no PR fica fora deste passo.</summary>
public sealed record HandoffReportLink(string TaskId, string ArtifactId, string Hash, string AssessmentId, string RunId, int? PullRequest, bool Changed);
