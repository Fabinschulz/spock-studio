using Mariliz.Core.Policy;
using Mariliz.Application.Cloud;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Registry;

namespace Mariliz.Application.Context;

// O que as intenções além do bootstrap e da arquitetura têm em comum: o recorte do projeto que o Compose já leu, o que cada uma devolve
// e o tratamento do texto que vem de fora do Spock.
public sealed partial class ContextEngine
{
    private static readonly (string Id, string Title)[] DevelopmentSections =
    [
        ("identity", "Identidade"),
        ("versions", "Restrições de versão"),
        ("focus", "Foco do pedido"),
        ("evidence", "Evidência do índice para o foco"),
        ("history", "Histórico do arquivo (commits que o tocaram)"),
        ("releases", "Versões do projeto (tags do git e os commits de cada uma)"),
        ("relations", "Relações no mapa do projeto (quem usa e o que usa)"),
        ("knowledge", "Conhecimento aprovado pela equipe"),
        ("retired", "Conhecimento que saiu de uso (não vale mais)"),
        ("shared", "Conhecimento de outros projetos seus (referência)"),
        ("stacks", "Tecnologias do projeto"),
        ("commands", "Comandos do projeto"),
        ("harness", "Harness"),
        ("decisions", "Decisões registradas"),
        ("warnings", "Avisos")
    ];

    private static readonly (string Id, string Title)[] ManagementSections =
    [
        ("identity", "Identidade"),
        ("sources", "Fontes e frescor"),
        ("flow", "Indicadores"),
        ("risks", "Riscos"),
        ("items", "Itens dos riscos (texto da fonte)"),
        ("milestones", "Marcos"),
        ("warnings", "Avisos")
    ];

    private static readonly (string Id, string Title)[] InfrastructureSections =
    [
        ("identity", "Identidade"),
        ("policies", "Leituras liberadas aos agentes"),
        ("connections", "Conexões cloud"),
        ("iac", "Infraestrutura como código"),
        ("warnings", "Avisos")
    ];

    private static readonly (string Id, string Title)[] DeliverySections =
    [
        ("identity", "Identidade"),
        ("state", "Entrega"),
        ("origin", "Item de origem"),
        ("pending", "Pendências"),
        ("unverifiable", "Não verificável"),
        ("verified", "Verificado"),
        ("decisions", "Decisões da pessoa"),
        ("warnings", "Avisos")
    ];

    // A ordem é a de prioridade em ContextEngine.Investigation: o que corta primeiro, no orçamento, é o que está mais abaixo.
    private static readonly (string Id, string Title)[] InvestigationSections =
    [
        ("identity", "Identidade"),
        ("versions", "Restrições de versão"),
        ("focus", "Foco do pedido"),
        ("evidence", "Evidência do índice para o foco"),
        ("history", "Histórico do arquivo (commits que o tocaram)"),
        ("releases", "Versões do projeto (tags do git e os commits de cada uma)"),
        ("relations", "Relações no mapa do projeto (quem usa e o que usa)"),
        ("knowledge", "Conhecimento aprovado pela equipe"),
        ("retired", "Conhecimento que saiu de uso (não vale mais)"),
        ("shared", "Conhecimento de outros projetos seus (referência)"),
        ("state", "Última revisão da Qualidade"),
        ("pending", "Pendências da revisão"),
        ("changes", "Mudanças recentes no Spock"),
        ("iac", "Infraestrutura como código"),
        ("decisions", "Decisões registradas"),
        ("sources", "Fontes e frescor"),
        ("flow", "Indicadores"),
        ("risks", "Riscos"),
        ("items", "Itens dos riscos (texto da fonte)"),
        ("milestones", "Marcos"),
        ("warnings", "Avisos")
    ];

    // Uma entrada só deste arquivo conhece as seções de cada intenção: o schema do MCP deriva daqui.
    private static (string Id, string Title)[] SectionsOf(string intent) => intent switch
    {
        ContextIntents.Architecture => ArchitectureSections,
        ContextIntents.Development => DevelopmentSections,
        ContextIntents.Management => ManagementSections,
        ContextIntents.Infrastructure => InfrastructureSections,
        ContextIntents.Delivery => DeliverySections,
        ContextIntents.Investigation => InvestigationSections,
        _ => BootstrapSections
    };

    /// <summary>Os ids de seção que as intenções dadas usam, sem repetir, na ordem em que aparecem.</summary>
    public static IReadOnlyList<string> SectionIds(IEnumerable<string> intents) =>
        [.. intents.SelectMany(intent => SectionsOf(intent).Select(section => section.Id)).Distinct(StringComparer.Ordinal)];

    // IaC: um plano vale o que a política de aplicação diz (24 h); validação, aplicação e drift não têm prazo próprio, e uma semana é o que
    // o estudo (§5) dá ao perfil, que muda no mesmo ritmo que a infraestrutura de um projeto.
    internal static readonly TimeSpan IacFreshFor = TimeSpan.FromDays(7);

    // A revisão da Qualidade é um retrato: ela não sabe se o código mudou depois. Passado um dia, vale como velha.
    internal static readonly TimeSpan ReviewFreshFor = TimeSpan.FromHours(24);

    private sealed record IntentScope(
        string ProjectId,
        DateTimeOffset Now,
        HarnessNaming Naming,
        HarnessStatus Status,
        TechnologyProfile? Profile,
        IReadOnlyList<ContextItem> Versions,
        IReadOnlyList<ProjectIntegration> AllLinks,
        IReadOnlyList<ProjectIntegration> Links,
        int ClosedForIde,
        IReadOnlyList<CloudProjectLink> CloudLinks,
        string? StableId,
        IReadOnlyList<DecisionEntry>? Decisions,
        ReadFailures Failures,
        FocusResolution? Focus = null,
        ContextConsumer Consumer = ContextConsumer.Ide,
        IReadOnlyList<KnowledgeEntry>? Knowledge = null,
        bool KnowledgeFailed = false,
        string QuestionKind = QuestionKinds.General);

    // Uma leitura que falhou agora (arquivo travado por outro processo) vira limitação no pacote, e o pacote não pode ser guardado para o
    // próximo pedido: a falha é do momento, não do projeto.
    private sealed class ReadFailures
    {
        public bool Any { get; private set; }

        public void Note() => Any = true;
    }

    /// <param name="Items">Em ordem de prioridade: se o orçamento apertar, saem os do fim.</param>
    private sealed record IntentComposition(
        (string Id, string Title)[] Sections,
        IReadOnlyList<ContextItem> Items,
        IReadOnlyList<string> Limitations);

    private static ContextItem Item(string section, string text, string source, string reference, string classification, DateTimeOffset? observedAt,
        string freshness) => new(section, text, source, reference, classification, observedAt, freshness);

    // Um número que depende de várias fontes vale tão pouco quanto a mais velha delas.
    private static string Worst(IEnumerable<string> freshness)
    {
        var all = freshness.ToList();
        return all.Contains(ContextFreshness.Stale) ? ContextFreshness.Stale
            : all.Contains(ContextFreshness.Unknown) || all.Count == 0 ? ContextFreshness.Unknown
            : ContextFreshness.Fresh;
    }

    private static string AgeFreshness(DateTimeOffset at, DateTimeOffset now, TimeSpan freshFor) =>
        now - at > freshFor ? ContextFreshness.Stale : ContextFreshness.Fresh;

    private static string ClosedForIdeLimitation(int closed) =>
        $"{closed} {(closed == 1 ? "integração vinculada" : "integrações vinculadas")} com o contexto fechado para a IDE por decisão do projeto: nada dela aparece aqui.";

    /// <summary>
    /// Texto que veio de fora do Spock (título de item, critério, trecho de código, mensagem de uma ferramenta): uma linha só, entre aspas,
    /// sem segredo e sem as marcas que um texto usaria para se passar por parte do pacote. Quem lê trata como dado.
    /// </summary>
    internal static string Quoted(string? text, int max) => $"\"{Cleaned(text, max)}\"";

    // O mesmo tratamento, sem as aspas: para um identificador que também vem da fonte.
    internal static string Cleaned(string? text, int max)
    {
        var flat = string.Join(' ', new string([.. (text ?? "").Select(c => char.IsControl(c) ? ' ' : c)])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)).Replace('"', '\'').Replace('`', '\'');
        flat = Redacted(flat);
        return flat.Length > max ? flat[..(max - 1)].TrimEnd() + "…" : flat;
    }

    // Troca só o trecho que parece segredo: omitir a linha inteira esconderia o título, a mensagem de erro ou o comando em que ele está.
    private static string Redacted(string text) => SecretScanner.Redact(text, "[segredo omitido]");
}
