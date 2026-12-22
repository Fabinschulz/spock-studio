using Mariliz.Core.Policy;
using System.Globalization;
using System.Text;
using Mariliz.Application.Cloud;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Context;

// F2 (CONTEXT_ENGINE.md): para um projeto, uma intenção e um orçamento, devolve um pacote ordenado, compacto e rastreável.
// Só compõe o que os serviços já sabem; não calcula métrica, não chama fonte externa e não usa modelo para escolher. O bootstrap e a
// arquitetura ficam neste arquivo; as demais intenções, em ContextEngine.<Intenção>.cs, o foco, em ContextEngine.Focus.cs, e o
// reaproveitamento e o registro do que foi entregue, em ContextEngine.Reuse.cs.
public sealed partial class ContextEngine(
    WorkspaceAuthorizer workspace,
    HarnessStatusService harness,
    ITechnologyProfileStore profiles,
    ITokenizers tokenizers,
    IClock clock,
    IntegrationHub? integrations = null,
    CloudHub? cloud = null,
    ReleaseCatalog? releases = null,
    ContextSources? sources = null,
    IKnowledgeRefreshStore? index = null,
    IContextDeliveryStore? deliveries = null,
    ContextPackageCache? cache = null)
{
    /// <summary>Só a medição (ContextQuestionsEvaluationTests) desliga: sem a ordem por tipo de pergunta o pacote segue a ordem da intenção, para comparar as duas.</summary>
    internal bool QuestionStrategy { get; init; } = true;

    public const int DefaultBootstrapBudget = 1500;
    public const int MinBudget = 200;
    public const int MaxBudget = 20_000;

    // Prazos de frescor do estudo (§5): dados de gestão 24 h; perfil 7 dias.
    public static readonly TimeSpan IntegrationFreshFor = TimeSpan.FromHours(24);
    public static readonly TimeSpan ProfileFreshFor = TimeSpan.FromDays(7);

    // O índice é conferido com o aplicativo aberto e quando a IDE busca. Depois de um dia sem conferência, o agente precisa saber, antes
    // de confiar no que já leu, que a próxima busca parte de um índice de antes das últimas mudanças e vai conferi-lo.
    public static readonly TimeSpan IndexFreshFor = TimeSpan.FromHours(24);

    private static readonly (string Id, string Title)[] BootstrapSections =
    [
        ("identity", "Identidade"),
        ("versions", "Restrições de versão"),
        ("policies", "O que cada vínculo libera"),
        ("connections", "Conexões e frescor"),
        ("harness", "Harness"),
        ("warnings", "Avisos")
    ];

    // O agente recebe o mapa do índice (módulos, ligações com a classe de confiança, ciclos e o que o mapa não vê) e o índice dos padrões que valem para a
    // stack (id e uma linha); o texto dos padrões ele busca quando precisa. A ordem é a do texto; a prioridade do orçamento é a de Draft.
    private static readonly (string Id, string Title)[] ArchitectureSections =
    [
        ("identity", "Identidade"),
        ("stacks", "Tecnologias do projeto"),
        ("versions", "Restrições de versão"),
        ("map", "Mapa do projeto"),
        ("blindspots", "O que o mapa não vê"),
        ("cycles", "Ciclos entre módulos"),
        ("modules", "Módulos"),
        ("boundaries", "Fronteiras entre módulos (quem usa quem)"),
        ("references", "Referências da Organização"),
        ("warnings", "Avisos")
    ];

    /// <param name="destination">Para quem o pacote vai; fica no registro da entrega. Com <see cref="ContextDestination.None"/> a composição não é registrada.</param>
    /// <param name="role">Quem usa o pacote; muda as seções das intenções compostas (<see cref="ContextRoles"/>), e o padrão é o pacote inteiro.</param>
    /// <param name="task">A execução e a tarefa a que a entrega serve; só entra no registro.</param>
    public ContextPackage Compose(string projectId, string intent, int? budgetTokens = null, ContextConsumer consumer = ContextConsumer.Ide,
        ContextDestination? destination = null, ContextRole role = ContextRole.Implementer, ContextTaskRef? task = null)
    {
        var destinationOrDefault = destination ?? ContextDestination.Unspecified;
        var (budget, note) = Check(projectId, intent, budgetTokens, destinationOrDefault);
        var reading = Read(new PackageRequest(projectId, intent, budget, consumer, destinationOrDefault, null, null, note, role, task));
        return Reused(reading) ?? Delivered(reading, null);
    }

    // A autorização vem antes de tudo, e o orçamento e a intenção antes de qualquer leitura (o foco e a pergunta, em ComposeAsync, também).
    // O orçamento é o pedido, ou o padrão do destino, sem passar do teto do canal (ContextBudgets).
    private (int Budget, string? Note) Check(string projectId, string intent, int? budgetTokens, ContextDestination destination)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        if (!ContextIntents.Available.Contains(intent, StringComparer.Ordinal))
            throw new EngineException("CONTEXT_INTENT_UNKNOWN",
                $"Intenção '{intent}' não disponível. Disponíveis nesta versão: {string.Join(", ", ContextIntents.Available)}.");
        if (budgetTokens is < MinBudget or > MaxBudget)
            throw new EngineException("CONTEXT_BUDGET_INVALID", $"O orçamento precisa ficar entre {MinBudget} e {MaxBudget} tokens.");
        return ContextBudgets.Resolve(budgetTokens, intent, destination);
    }

    /// <summary>O que o pedido lê antes de compor: o bastante para a versão do pacote, sem buscar no índice nem contar tokens.</summary>
    /// <param name="Decisions">Só nas intenções que as trazem; nulo nas demais e quando a montagem não tem as decisões.</param>
    /// <param name="Index">O registro da última conferência do índice; nulo sem índice ou sem o registro na montagem.</param>
    /// <param name="Version">O contextVersion do pacote deste pedido.</param>
    private sealed record Reading(
        PackageRequest Request,
        DateTimeOffset Now,
        AuthorizedProject Project,
        string? StableId,
        HarnessNaming Naming,
        HarnessStatus Status,
        IReadOnlyList<ProjectIntegration> AllLinks,
        IReadOnlyList<ProjectIntegration> Links,
        int ClosedForIde,
        IReadOnlyList<CloudProjectLink> CloudLinks,
        TechnologyProfile? Profile,
        IReadOnlyList<ContextItem> Versions,
        IReadOnlyList<DecisionEntry>? Decisions,
        KnowledgeRefreshState? Index,
        string Version,
        IReadOnlyList<KnowledgeEntry>? Knowledge = null,
        bool KnowledgeFailed = false);

    /// <param name="Complete">Falso quando uma leitura falhou no meio (arquivo travado, índice fora do ar): o pacote sai, mas não é reaproveitado.</param>
    /// <param name="Skipped">O que ficou de fora antes do orçamento, por um motivo que não é ele (<see cref="OmissionCodes"/>).</param>
    private sealed record PackageDraft((string Id, string Title)[] Sections, IReadOnlyList<ContextItem> Candidates, IReadOnlyList<string> Limitations, bool Complete,
        IReadOnlyList<ContextOmission>? Skipped = null);

    private Reading Read(PackageRequest request)
    {
        var (projectId, intent) = (request.ProjectId, request.Intent);
        var now = clock.UtcNow;
        var project = workspace.Projects().Single(p => p.ProjectId == projectId);
        var stableId = workspace.StableIdOf(projectId);
        var naming = workspace.NamingOf(projectId);
        var status = harness.Inspect(projectId);
        var allLinks = integrations?.Projects.List(projectId) ?? [];
        // F4: a IDE não vê fonte com IdeLevel.None nem pelo nome; a tela (App) vê o vínculo e a política.
        var links = request.Consumer == ContextConsumer.Ide
            ? allLinks.Where(link => link.Policy.Ide != IdeLevel.None).ToList()
            : allLinks;
        var closedForIde = request.Consumer == ContextConsumer.Ide ? allLinks.Count - links.Count : 0;
        var cloudLinks = cloud?.Projects.List(projectId) ?? [];
        var profile = profiles.Read(projectId);
        // Cada intenção as põe logo depois da identidade: é o que impede o agente de trazer recurso de outra geração para o projeto.
        var versions = Versions(profile, now).ToList();
        var decisions = intent is (ContextIntents.Development or ContextIntents.Investigation) && sources?.Decisions is { } store
            ? new DecisionMemory(workspace, store).Entries(projectId)
            : null;

        // O que a pessoa aprovou muda o que o agente deve saber, como uma decisão: o candidato nunca entra, e uma mudança de estado (válido que passa a
        // superado) muda o pacote.
        var (knowledge, knowledgeFailed) = intent is (ContextIntents.Development or ContextIntents.Investigation) && sources?.Knowledge is { } registry
            ? ReadKnowledge(registry, projectId)
            : (null, false);

        var version = Version(project, stableId, allLinks, cloudLinks, status);
        if (versions.Count > 0) version = Versioned([version, .. versions.Select(item => item.Text)]);
        if (intent == ContextIntents.Architecture)
        {
            var stacks = Stacks(profile);
            version = Versioned([version, .. stacks.Select(item => item.Ref), .. ArchitecturePatterns(stacks).Select(pattern => pattern.Id)]);
        }
        // O nome da intenção entra no hash: dois pacotes diferentes do mesmo projeto não podem ter a mesma versão.
        else if (intent is not ContextIntents.Bootstrap) version = Versioned([version, intent, .. IntentVersionParts(request, decisions, knowledge)]);

        return new Reading(request, now, project, stableId, naming, status, allLinks, links, closedForIde, cloudLinks, profile, versions, decisions,
            index?.Read(projectId), version, knowledge, knowledgeFailed);
    }

    // O que é declarado ou aprovado e não está na versão-base: o foco e a pergunta pedidos, as decisões da equipe e o conhecimento aprovado (um novo, ou
    // um que sai de uso, muda o que o agente deve saber). Sai do pedido e do que já foi lido, antes de compor: é o que deixa a versão decidir o
    // reaproveitamento do pacote. A pergunta entra pelo resumo: dois textos diferentes são dois pacotes, e o texto não vira parte da versão.
    private static IEnumerable<string> IntentVersionParts(PackageRequest request, IReadOnlyList<DecisionEntry>? decisions, IReadOnlyList<KnowledgeEntry>? knowledge)
    {
        if (request.Focus is not null) yield return FocusKey(request.Focus);
        if (request.Role != ContextRole.Implementer) yield return "r|" + ContextRoles.NameOf(request.Role);
        if (request.Question is not null) yield return "q|" + Hashing.Sha256(request.Question)[..12];
        if (decisions is { Count: > 0 })
            yield return "d|" + string.Join(",", decisions.Select(entry => entry.Decision.Id).Order(StringComparer.Ordinal));
        if (knowledge is { Count: > 0 })
            yield return "k|" + string.Join(",", knowledge.Select(entry => $"{entry.Id}:{entry.State}").Order(StringComparer.Ordinal));
    }

    // Só o que já foi decidido por uma pessoa: o candidato fica na tela de revisão. Um arquivo travado agora não derruba o pedido; o pacote sai
    // sem o conhecimento, diz isso e não é guardado.
    private static (IReadOnlyList<KnowledgeEntry>? Entries, bool Failed) ReadKnowledge(IKnowledgeStore registry, string projectId)
    {
        try
        {
            return ([.. registry.List(projectId).Where(entry => entry.State != KnowledgeStates.Candidate)], false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, true);
        }
    }

    private static string Versioned(IEnumerable<string> parts) => "ctx-" + Hashing.Sha256(string.Join("\n", parts))[..16];

    private static List<ReferencePattern> ArchitecturePatterns(IReadOnlyList<ContextItem> stacks) =>
        [.. OrganizationReferences.Patterns.Where(pattern => pattern.AppliesTo(stacks.Select(item => item.Ref).ToHashSet()))];

    private PackageDraft Draft(Reading r, FocusResolution? focus, ArchitectureMap? map = null)
    {
        var intent = r.Request.Intent;
        var limitations = new List<string>();
        if (r.Request.BudgetNote is { } budgetNote) limitations.Add(budgetNote);
        var candidates = new List<ContextItem>();
        candidates.AddRange(Identity(r.Project, r.StableId, r.Now, r.Naming));
        if (intent == ContextIntents.Architecture)
        {
            var stacks = Stacks(r.Profile);
            var mapped = map ?? MapNotConsulted();
            // O aviso entra antes do mapa e das referências no orçamento (o texto o mostra no fim): sem perfil, ele explica por que não há filtro. O mapa é o
            // que é deste projeto e vem antes das referências, que valem para qualquer projeto da stack; dentro dele, o que o mapa não vê e os ciclos vêm antes das ligações.
            candidates.AddRange(stacks);
            candidates.AddRange(r.Versions);
            candidates.AddRange(ArchitectureWarnings(r.Profile, r.Now));
            candidates.AddRange(mapped.Items);
            candidates.AddRange(References(ArchitecturePatterns(stacks)));
            limitations.AddRange(mapped.Limitations);
            return new PackageDraft(ArchitectureSections, candidates, limitations, mapped.Complete, [.. ClosedLinks(r), .. mapped.Skipped]);
        }
        if (intent is not ContextIntents.Bootstrap)
        {
            var scope = new IntentScope(r.Request.ProjectId, r.Now, r.Naming, r.Status, r.Profile, r.Versions, r.AllLinks, r.Links, r.ClosedForIde, r.CloudLinks,
                r.StableId, r.Decisions, new ReadFailures(), focus, r.Request.Consumer, r.Knowledge, r.KnowledgeFailed, r.Request.Kind);
            var composed = intent switch
            {
                ContextIntents.Development => Development(scope),
                ContextIntents.Investigation => Investigation(scope),
                ContextIntents.Management => Management(scope),
                ContextIntents.Infrastructure => Infrastructure(scope),
                _ => Delivery(scope)
            };
            candidates.AddRange(composed.Items);
            limitations.AddRange(composed.Limitations);
            // O papel tira seções inteiras antes do orçamento: o que ele não leva não disputa tokens, e o registro diz por quê.
            var skipped = ClosedLinks(r).Concat(focus?.Skipped ?? []).ToList();
            if (r.Request.Role != ContextRole.Implementer)
            {
                var role = ContextRoles.NameOf(r.Request.Role);
                skipped.AddRange(candidates.Where(item => !ContextRoles.Receives(r.Request.Role, item.Section)).Select(item =>
                    new ContextOmission(item.Section, item.Ref, $"A seção '{item.Section}' não vai ao papel {role}.", OmissionCodes.OutsideRole)));
                candidates.RemoveAll(item => !ContextRoles.Receives(r.Request.Role, item.Section));
            }
            // O tipo da pergunta só reordena: o que é cortado primeiro no orçamento muda, o texto de cada item não.
            return new PackageDraft(composed.Sections, QuestionStrategy ? ContextStrategy.Prioritize(candidates, r.Request.Kind) : candidates, limitations,
                !scope.Failures.Any && (focus?.Complete ?? true), skipped);
        }

        if (integrations is null) limitations.Add("As integrações não estão disponíveis nesta sessão do motor: o pacote não fala de Jira, GitHub e afins.");
        if (cloud is null) limitations.Add("As conexões cloud não estão disponíveis nesta sessão do motor.");
        candidates.AddRange(r.Versions);
        candidates.AddRange(Policies(r.Links, r.CloudLinks, r.ClosedForIde));
        candidates.AddRange(Connections(r.Links, r.CloudLinks, r.ClosedForIde, r.Now));
        candidates.AddRange(KnowledgeIndex(r.Index, r.Now));
        candidates.AddRange(Harness(r.Status, r.Naming));
        candidates.AddRange(Warnings(r.StableId, r.Profile, r.Now, r.Naming));
        return new PackageDraft(BootstrapSections, candidates, limitations, true, ClosedLinks(r));
    }

    // A política fecha a fonte à IDE: o pacote só conta quantas (nem o nome aparece), e o registro guarda o id do vínculo para a pessoa achar a regra.
    private static List<ContextOmission> ClosedLinks(Reading r) => [.. r.AllLinks.Where(link => r.Links.All(open => open.Id != link.Id)).Select(link =>
        new ContextOmission("policies", link.Id, "A política do vínculo fecha esta fonte para a IDE.", OmissionCodes.IdeClosed))];

    // Cada seção da esquerda só se lê com a da direita: os indicadores pedem as fontes com a data, os riscos pedem os indicadores, o que foi apurado pede o
    // estado da entrega, e nada do mapa aparece sem o que ele não vê.
    private static readonly Dictionary<string, string> SectionNeeds = new(StringComparer.Ordinal)
    {
        ["flow"] = "sources", ["risks"] = "flow", ["items"] = "risks", ["milestones"] = "sources",
        ["pending"] = "state", ["unverifiable"] = "state", ["verified"] = "state",
        ["blindspots"] = "map", ["cycles"] = "blindspots", ["modules"] = "blindspots", ["boundaries"] = "blindspots"
    };

    private ContextPackage Fit(Reading r, PackageDraft draft, ContextFocusInfo? focus)
    {
        var (sections, limitations, budget) = (draft.Sections, draft.Limitations, r.Request.Budget);
        var counter = tokenizers.For(null, null);
        var title = $"# Contexto do projeto {r.Project.DisplayName} ({r.Request.Intent})";
        var kept = new List<ContextItem>();
        var omitted = new List<ContextOmission>();
        // A ordem dos candidatos é a prioridade, estrita dentro de cada seção: depois do primeiro que não cabe, nada da mesma seção entra, mesmo que coubesse.
        // As outras seções seguem, na ordem, com o que sobrou: um bloco grande não leva junto o conhecimento, as decisões e os avisos que vêm depois.
        // A exceção são as seções que só se leem junto com outra (SectionNeeds): sem ela, ficam de fora também.
        var closed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in draft.Candidates)
        {
            var open = !closed.Contains(item.Section) && !(SectionNeeds.TryGetValue(item.Section, out var needed) && closed.Contains(needed));
            if (open && counter.Count(Render(title, sections, [.. kept, item], limitations)) <= budget) kept.Add(item);
            else
            {
                closed.Add(item.Section);
                omitted.Add(new ContextOmission(item.Section, item.Ref, "Não coube no orçamento de tokens."));
            }
        }
        // O aviso do que ficou de fora também gasta tokens: se ele estourar o orçamento, sai mais um item do fim.
        var text = Render(title, sections, kept, limitations, omitted.Count);
        while (kept.Count > 0 && counter.Count(text) > budget)
        {
            var last = kept[^1];
            kept.RemoveAt(kept.Count - 1);
            omitted.Insert(0, new ContextOmission(last.Section, last.Ref, "Não coube no orçamento de tokens."));
            text = Render(title, sections, kept, limitations, omitted.Count);
        }

        return new ContextPackage(r.Request.ProjectId, r.StableId, r.Request.Intent, budget, counter.Count(text), counter.Method,
            r.Version, r.Now, kept, omitted, limitations, text, focus, draft.Skipped is { Count: > 0 } ? draft.Skipped : null);
    }

    private static IEnumerable<ContextItem> Identity(AuthorizedProject project, string? stableId, DateTimeOffset now, HarnessNaming naming)
    {
        yield return stableId is null
            ? new ContextItem("identity", $"{project.DisplayName}: cópia {project.ProjectId} em {project.DisplayPath}, sem id estável.",
                "spock", project.ProjectId, ContextClassifications.Discovered, now, ContextFreshness.Fresh)
            : new ContextItem("identity", $"{project.DisplayName}: projeto {stableId}, cópia {project.ProjectId} em {project.DisplayPath}.",
                naming.Declaration, stableId, ContextClassifications.Declared, now, ContextFreshness.Fresh);
    }

    private IEnumerable<ContextItem> Policies(IReadOnlyList<ProjectIntegration> links, IReadOnlyList<CloudProjectLink> cloudLinks, int closedForIde)
    {
        foreach (var link in links)
        {
            var reach = link.Policy.FeedsKnowledge
                ? "o conteúdo entra no índice de conhecimento do projeto"
                : "o conteúdo fica só na gestão, fora do índice de conhecimento";
            yield return new ContextItem("policies",
                $"{IntegrationName(link)} ({link.Provider}) · {link.Scope.ResourceName}: {reach}; {IdeReach(link.Policy.Ide)}.",
                "spock", link.Id, ContextClassifications.Declared, link.LinkedAt, ContextFreshness.Fresh);
        }
        if (closedForIde > 0)
            yield return new ContextItem("policies",
                $"{closedForIde} {(closedForIde == 1 ? "integração vinculada" : "integrações vinculadas")} com o contexto fechado para a IDE por decisão do projeto: nada dela aparece aqui.",
                "spock", "ide-closed", ContextClassifications.Declared, DateTimeOffset.UnixEpoch, ContextFreshness.Fresh);
        foreach (var link in cloudLinks)
        {
            var agents = link.AgentAccess ? "agentes podem ler" : "agentes não leem";
            yield return new ContextItem("policies",
                $"{CloudName(link)} ({link.Provider}): {link.Capabilities.Count} leituras liberadas; {agents}.",
                "spock", link.Id, ContextClassifications.Declared, link.LinkedAt, ContextFreshness.Fresh);
        }
    }

    private IEnumerable<ContextItem> Connections(IReadOnlyList<ProjectIntegration> links, IReadOnlyList<CloudProjectLink> cloudLinks,
        int closedForIde, DateTimeOffset now)
    {
        if (links.Count == 0 && cloudLinks.Count == 0 && closedForIde > 0) yield break;
        if (links.Count == 0 && cloudLinks.Count == 0)
        {
            yield return new ContextItem("connections", "Nenhuma integração nem conexão cloud vinculada a este projeto.",
                "spock", "connections", ContextClassifications.Declared, now, ContextFreshness.Fresh);
            yield break;
        }
        foreach (var link in links)
        {
            var synced = integrations!.Projects.Data(link).AsOf;
            var freshness = synced is null ? ContextFreshness.Unknown
                : now - synced.Value <= IntegrationFreshFor ? ContextFreshness.Fresh : ContextFreshness.Stale;
            var when = synced is { } at ? $"dados lidos em {Stamp(at)}" : "ainda sem dados lidos";
            var age = freshness == ContextFreshness.Stale ? " (mais de 24 h: podem estar desatualizados)" : "";
            var connection = integrations.Connections.List().FirstOrDefault(c => c.Id == link.ConnectionId);
            var state = connection is null || connection.Status == ConnectionStatus.Connected ? "" : $"; conexão {Describe(connection.Status)}";
            yield return new ContextItem("connections", $"{IntegrationName(link)} · {link.Scope.ResourceName}: {when}{age}{state}.",
                link.Provider, link.Id, ContextClassifications.Integration, synced, freshness);
        }
        foreach (var link in cloudLinks)
        {
            var connection = cloud!.Connections.List().FirstOrDefault(c => c.Id == link.ConnectionId);
            if (connection is null) continue;
            var freshness = now - connection.CheckedAt <= IntegrationFreshFor ? ContextFreshness.Fresh : ContextFreshness.Stale;
            yield return new ContextItem("connections",
                $"{connection.Name} ({link.Provider}): {Describe(connection.Status)}, verificada em {Stamp(connection.CheckedAt)}; as leituras são feitas na hora.",
                $"cloud:{link.Provider}", link.Id, ContextClassifications.Integration, connection.CheckedAt, freshness);
        }
    }

    // O registro da última conferência é um arquivo pequeno, lido uma vez por pedido: o hook de sessão chama o bootstrap a cada abertura.
    private IEnumerable<ContextItem> KnowledgeIndex(KnowledgeRefreshState? state, DateTimeOffset now)
    {
        if (index is null) yield break;
        const string name = "Índice de busca do projeto (spock_search_project)";
        var last = state?.Last;
        if (last is null)
        {
            yield return new ContextItem("connections", $"{name}: ainda não montado. A primeira busca da sessão monta o índice; num projeto grande, os trechos só aparecem depois de alguns minutos.",
                "spock", "knowledge-index", ContextClassifications.Calculated, null, ContextFreshness.Unknown);
            yield break;
        }
        var documents = $"{last.Documents} {(last.Documents == 1 ? "documento" : "documentos")}";
        if (last.Pending > 0)
            yield return new ContextItem("connections",
                $"{name}: incompleto. Conferido em {Stamp(last.RefreshedAt)}, com {documents} e {last.Pending} {(last.Pending == 1 ? "fonte" : "fontes")} ainda por indexar.",
                "spock", "knowledge-index", ContextClassifications.Calculated, last.RefreshedAt, ContextFreshness.Stale);
        else if (now - last.RefreshedAt > IndexFreshFor)
            yield return new ContextItem("connections",
                $"{name}: conferido em {Stamp(last.RefreshedAt)}, há mais de 24 h, com {documents}. A primeira busca da sessão confere o índice de novo antes de responder.",
                "spock", "knowledge-index", ContextClassifications.Calculated, last.RefreshedAt, ContextFreshness.Stale);
        else
            yield return new ContextItem("connections", $"{name}: em dia, conferido em {Stamp(last.RefreshedAt)}, com {documents}.",
                "spock", "knowledge-index", ContextClassifications.Calculated, last.RefreshedAt, ContextFreshness.Fresh);
    }

    private static IEnumerable<ContextItem> Harness(HarnessStatus status, HarnessNaming naming)
    {
        if (!status.Applied)
        {
            yield return new ContextItem("harness", "Harness não aplicado: o projeto não tem as regras gerenciadas pelo Spock.",
                naming.Lock, "harness", ContextClassifications.Discovered, status.InspectedAt, ContextFreshness.Fresh);
            yield break;
        }
        var target = status.AiEnvironment is null ? "Aplicado" : $"Aplicado para {status.AiEnvironment}";
        var specification = status.SpecificationVersion is null ? "" : $", especificação {status.SpecificationVersion}";
        yield return new ContextItem("harness",
            $"{target}{specification}: {status.Intact} íntegros, {status.Kept} mantidos pela equipe, {status.Modified} modificados à mão, {status.Missing} faltando.",
            naming.Lock, "harness", ContextClassifications.Discovered, status.InspectedAt, ContextFreshness.Fresh);
        foreach (var component in status.Components.Where(component => component.State != "intact"))
            yield return new ContextItem("harness", $"{component.Label}: {State(component.State)}.",
                naming.Lock, component.Id, ContextClassifications.Discovered, status.InspectedAt, ContextFreshness.Fresh);
    }

    // Só as stacks do registro: o perfil também lista frameworks (Vite, Zod...), que não decidem quais referências valem.
    private static List<ContextItem> Stacks(TechnologyProfile? profile) => profile is null ? [] : profile.Technologies
        .Where(technology => Discovery.Technologies.Find(technology.Id) is not null)
        .DistinctBy(technology => technology.Id)
        .Select(technology => new ContextItem("stacks",
            $"{technology.Name}{(technology.Versions.Count > 0 ? $" {string.Join(", ", technology.Versions)}" : "")}.",
            "spock", technology.Id, ContextClassifications.Discovered, profile.AnalyzedAt,
            ContextFreshness.Fresh))
        .ToList();

    // Uma restrição por pasta e tecnologia (stack e runtime fixado). Frameworks do catálogo vão numa linha só: a versão
    // deles importa, mas a regra é a mesma da stack. Sem perfil, o aviso de tecnologias não analisadas já cobre.
    private IEnumerable<ContextItem> Versions(TechnologyProfile? profile, DateTimeOffset now)
    {
        if (profile is null) yield break;
        var freshness = now - profile.AnalyzedAt > ProfileFreshFor ? ContextFreshness.Stale : ContextFreshness.Fresh;
        if (profile.Modules.Count == 0)
        {
            yield return new ContextItem("versions",
                "O perfil foi gravado antes das restrições por pasta: reanalise o projeto no Spock e, até lá, leia os manifestos antes de usar recurso que dependa de versão.",
                "spock", "modules", ContextClassifications.Calculated, profile.AnalyzedAt, ContextFreshness.Stale);
            yield break;
        }

        var report = CompatibilityAssessor.Assess(profile.Modules, releases ?? ReleaseCatalog.Embedded, now);
        foreach (var module in report.Modules.Where(module => module.Origin != ProjectModules.Framework))
            yield return new ContextItem("versions",
                $"{module.Guidance} Situação: {module.StatusLabel.ToLowerInvariant()}{(module.Eol is { } eol ? $" (suporte até {eol})" : "")}.",
                "spock", $"{module.Root}:{module.TechnologyId}:{module.Origin}", ContextClassifications.Calculated, profile.AnalyzedAt, freshness);

        var frameworks = report.Modules.Where(module => module.Origin == ProjectModules.Framework).ToList();
        if (frameworks.Count > 0)
            yield return new ContextItem("versions",
                $"Versões fixadas no projeto, a manter: {string.Join("; ", frameworks.Select(module => $"{module.Name} {module.Version} em {module.Root}"))}.",
                "spock", "frameworks", ContextClassifications.Discovered, profile.AnalyzedAt, freshness);
        if (report.CatalogStale)
            yield return new ContextItem("versions",
                $"O catálogo de versões é de {Stamp(report.CatalogGeneratedAt)} ou teve fonte indisponível: a situação de suporte pode estar desatualizada.",
                "spock", "catalog", ContextClassifications.Calculated, report.CatalogGeneratedAt, ContextFreshness.Stale);
    }

    // Padrões da stack primeiro, depois os gerais: se o orçamento apertar, sai primeiro o que vale para qualquer projeto.
    private static IEnumerable<ContextItem> References(IReadOnlyList<ReferencePattern> patterns)
    {
        if (patterns.Count == 0) yield break;
        var analyzed = patterns.Max(pattern => pattern.AnalyzedAt);
        yield return new ContextItem("references",
            $"Padrões extraídos de outros projetos ({patterns[0].Source}, análise de {analyzed:yyyy-MM-dd}): são argumento de engenharia, " +
            "não são convenção deste projeto. O padrão inteiro está em spock_architecture_reference, pelo id.",
            "organizacao", "organizacao", ContextClassifications.Reference, analyzed, ContextFreshness.Fresh);
        foreach (var pattern in patterns.OrderBy(pattern => pattern.Technologies.Count == 0))
            yield return new ContextItem("references", $"{pattern.Id} · {OneLine(pattern.Title)} ({pattern.Section}).",
                "organizacao", pattern.Id, ContextClassifications.Reference, pattern.AnalyzedAt, ContextFreshness.Fresh);
    }

    // O pacote leva "uma linha de cada padrão" para caber em 1.500 tokens; o texto inteiro está em spock_architecture_reference, pelo id.
    private const int MaxReferenceLine = 90;

    private static string OneLine(string title) => title.Length <= MaxReferenceLine ? title : title[..(MaxReferenceLine - 1)].TrimEnd() + "…";

    private static IEnumerable<ContextItem> ArchitectureWarnings(TechnologyProfile? profile, DateTimeOffset now)
    {
        if (profile is null)
            yield return new ContextItem("warnings",
                "Tecnologias ainda não analisadas no Spock: o pacote traz referências de todas as stacks. Analise o projeto para filtrar.",
                "spock", "profile", ContextClassifications.Calculated, now, ContextFreshness.Unknown);
        else if (now - profile.AnalyzedAt > ProfileFreshFor)
            yield return new ContextItem("warnings",
                $"Perfil de tecnologias de {Stamp(profile.AnalyzedAt)}, com mais de 7 dias: reanalise no Spock se o projeto mudou.",
                "spock", "profile", ContextClassifications.Calculated, profile.AnalyzedAt, ContextFreshness.Stale);
    }

    private static IEnumerable<ContextItem> Warnings(string? stableId, TechnologyProfile? profile, DateTimeOffset now, HarnessNaming naming)
    {
        if (stableId is null)
            yield return new ContextItem("warnings",
                $"Sem id estável (project.id no {naming.Declaration}): planeje e aplique o Harness no Spock para que clones e worktrees sejam o mesmo projeto.",
                "spock", "project.id", ContextClassifications.Calculated, now, ContextFreshness.Fresh);
        if (profile is null)
            yield return new ContextItem("warnings", "Tecnologias ainda não analisadas no Spock.",
                "spock", "profile", ContextClassifications.Calculated, now, ContextFreshness.Unknown);
        else if (now - profile.AnalyzedAt > ProfileFreshFor)
            yield return new ContextItem("warnings",
                $"Perfil de tecnologias de {Stamp(profile.AnalyzedAt)}, com mais de 7 dias: reanalise no Spock se o projeto mudou.",
                "spock", "profile", ContextClassifications.Calculated, profile.AnalyzedAt, ContextFreshness.Stale);
    }

    private static string Render(string title, (string Id, string Title)[] sections, IReadOnlyList<ContextItem> items,
        IReadOnlyList<string> limitations, int omitted = 0)
    {
        var text = new StringBuilder(title).Append('\n');
        foreach (var (id, heading) in sections)
        {
            var section = items.Where(item => item.Section == id).ToList();
            if (section.Count == 0) continue;
            text.Append("\n## ").Append(heading).Append('\n');
            foreach (var item in section) text.Append("- ").Append(item.Text).Append('\n');
        }
        if (limitations.Count > 0 || omitted > 0)
        {
            text.Append("\n## Limitações\n");
            foreach (var limitation in limitations) text.Append("- ").Append(limitation).Append('\n');
            if (omitted > 0) text.Append("- ").Append(omitted).Append(" itens ficaram de fora pelo orçamento de tokens.\n");
        }
        return text.ToString();
    }

    // Só o que é declarado ou aprovado: frescor, contagens e estado dos arquivos ficam de fora, senão a versão mudaria a cada
    // sincronização ou edição.
    private string Version(AuthorizedProject project, string? stableId, IReadOnlyList<ProjectIntegration> links,
        IReadOnlyList<CloudProjectLink> cloudLinks, HarnessStatus status)
    {
        var parts = new List<string> { project.ProjectId, stableId ?? "", project.DisplayName };
        parts.AddRange(links.OrderBy(link => link.Id, StringComparer.Ordinal)
            .Select(link => $"i|{link.Id}|{IntegrationName(link)}|{link.Scope.ResourceName}|{link.Policy.FeedsKnowledge}|{link.Policy.Ide}"));
        parts.AddRange(cloudLinks.OrderBy(link => link.Id, StringComparer.Ordinal)
            .Select(link => $"c|{link.Id}|{CloudName(link)}|{string.Join(",", link.Capabilities.Order(StringComparer.Ordinal))}|{link.AgentAccess}"));
        parts.Add($"h|{status.Applied}|{status.AiEnvironment}|{status.SpecificationVersion}");
        parts.AddRange(status.Components.Select(component => $"h|{component.Id}|{component.Version}").Order(StringComparer.Ordinal));
        parts.AddRange(status.Excluded.Select(component => $"x|{component.Id}").Order(StringComparer.Ordinal));
        return "ctx-" + Hashing.Sha256(string.Join("\n", parts))[..16];
    }

    private static string IdeReach(IdeLevel level) => level switch
    {
        IdeLevel.Items => "a IDE recebe números, estados e datas e, do item que pedir pelo id, título, situação e demais metadados, sem a descrição",
        IdeLevel.Full => "a IDE recebe números, estados e datas e, do item que pedir pelo id, os metadados e a descrição (texto da fonte, não confiável)",
        _ => "a IDE recebe só números, estados e datas, sem títulos de itens"
    };

    private string IntegrationName(ProjectIntegration link) =>
        integrations?.Connections.List().FirstOrDefault(c => c.Id == link.ConnectionId)?.Name ?? link.Provider;

    private string CloudName(CloudProjectLink link) =>
        cloud?.Connections.List().FirstOrDefault(c => c.Id == link.ConnectionId)?.Name ?? link.Provider;

    private static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);

    private static string Describe(ConnectionStatus status) => status switch
    {
        ConnectionStatus.Connected => "conectada",
        ConnectionStatus.Error => "com erro",
        _ => "desconectada (os dados já lidos continuam)"
    };

    private static string Describe(CloudConnectionStatus status) => status switch
    {
        CloudConnectionStatus.Connected => "conectada",
        CloudConnectionStatus.NotAuthenticated => "aguardando autenticação",
        CloudConnectionStatus.Expired => "credencial vencida",
        CloudConnectionStatus.InvalidIdentity => "identidade inválida",
        CloudConnectionStatus.PermissionDenied => "sem permissão",
        CloudConnectionStatus.InvalidRegion => "região inválida",
        _ => "indisponível"
    };

    private static string State(string state) => state switch
    {
        "kept" => "mantido pela equipe",
        "modified" => "modificado à mão",
        "missing" => "faltando",
        "outOfScope" => "fora do que o Spock gerencia",
        _ => state
    };
}
