using System.Text.RegularExpressions;
using Mariliz.Application.Boot;
using Mariliz.Application.Planning;
using Mariliz.Core.Text;

namespace Mariliz.Application.Readiness;

/// <param name="Done">O item que bloqueia já está concluído (só vale quando <paramref name="Known"/>).</param>
/// <param name="Known">O item bloqueador está entre os sincronizados do projeto e o estado dele foi lido.</param>
internal sealed record ReadinessBlocker(string Key, string? Title, string? Status, bool Done, bool Known);

/// <summary>O ticket como as regras o leem: o que o provedor entregou, sem o que o Spock inferiu.</summary>
internal sealed record ReadinessTicket(
    string Key,
    string Title,
    string Type,
    string Description,
    string CriteriaField,
    IReadOnlyList<string> Comments,
    IReadOnlyList<string> AttachmentNames,
    IReadOnlyList<string> AttachmentTexts,
    IReadOnlyList<string> RemoteLinks,
    IReadOnlyList<ReadinessBlocker> Blockers,
    IReadOnlyList<string> Limits,
    string Hash)
{
    /// <summary>O pedido em si: título, descrição e critérios. Os sinais de tipo e risco saem só daqui; comentários e anexos não mudam o que a tarefa é.</summary>
    public string Ask => string.Join('\n', new[] { Title, Description, CriteriaField }.Where(part => !string.IsNullOrWhiteSpace(part)));

    /// <summary>Tudo o que o ticket diz, para conferir se uma informação já está nele.</summary>
    public string Corpus => string.Join('\n', new[] { Ask }.Concat(Comments).Concat(AttachmentTexts).Concat(AttachmentNames).Concat(RemoteLinks).Where(part => !string.IsNullOrWhiteSpace(part)));

    public bool HasSourceArtifact => AttachmentNames.Count > 0 || RemoteLinks.Count > 0;
}

/// <summary>O que o mapa do projeto sabe. <see cref="Checked"/> falso quer dizer que não respondeu: o impacto no código é "Sem dado". Dependentes e testes nulos: o mapa não chegou a medir.</summary>
internal sealed record ReadinessMap(bool Checked, int EvidenceFiles, int? Dependents, int? Tests)
{
    public static readonly ReadinessMap Unknown = new(false, 0, null, null);
}

internal sealed record RuleContext(ReadinessTicket Ticket, TaskSignals Signals, ReadinessMap Map, IReadOnlyList<string> MissingPaths);

/// <summary>Uma lacuna achada por uma regra. O texto próprio só existe quando a pergunta cita algo do ticket (a dependência, o arquivo).</summary>
internal sealed record RuleHit(string Id, string Rule, string? Text, ReadinessEvidence? Evidence);

internal sealed record Element(string Id, string Pattern, string Missing);

/// <summary>O que a resposta precisa trazer para a pergunta fechar: elementos conferidos por padrão de texto, ou só um tamanho mínimo.</summary>
internal sealed record Needs(IReadOnlyList<Element> Elements, int MinElements, int MinWords)
{
    public static Needs Words(int words) => new([], 0, words);

    public static Needs Of(int min, params Element[] elements) => new(elements, min, 0);

    public (bool Satisfied, IReadOnlyList<string> Missing) Check(string rawText)
    {
        if (Elements.Count == 0) return (ReadinessText.Words(rawText) >= MinWords, []);
        var folded = ReadinessText.Fold(rawText);
        var missing = Elements.Where(element => !ReadinessText.Matches(element.Pattern, folded)).Select(element => element.Missing).ToList();
        return (Elements.Count - missing.Count >= MinElements, missing);
    }
}

internal sealed record ReadinessRule(
    string Code,
    bool Blocking,
    string Question,
    string Why,
    IReadOnlyList<string> Owners,
    Needs Needs,
    Func<RuleContext, IReadOnlyList<RuleHit>> Trigger,
    // Quando o próprio ticket já cumpre o que a regra pede, a pergunta nem nasce (ou fecha, se já existia).
    Func<RuleContext, bool> TicketSatisfies);

/// <summary>
/// As regras de lacuna, versionadas em <see cref="ReadinessContract.RuleSet"/>. Cada uma diz quando dispara, o que a resposta precisa trazer, a quem costuma
/// caber e que impacto protege. É texto e regra escrita: nenhuma lê modelo, e o mesmo ticket dá sempre as mesmas perguntas.
/// </summary>
internal static class ReadinessRules
{
    public const int MinDescriptionChars = 20;

    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);

    private static readonly IReadOnlySet<string> ChangeKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        TaskKinds.Feature, TaskKinds.Bugfix, TaskKinds.Refactor, TaskKinds.Security
    };

    private const string BusinessWords =
        @"\b(regra de negocio|regras de negocio|regra de calculo|calcul\w+|desconto\w*|imposto\w*|tributo\w*|tributac\w+|icms|ipi|pis|cofins|comissa\w+|juros|multa\w*|taxa de \w+|percentual|aliquota\w*|margem|bonificac\w+|cashback|elegibilidade|frete)\b";

    private const string ExternalParty =
        @"\b(aguard\w+|esperando|depend\w+ d[aeo]s?|pendente d[aeo]s?|a confirmar com|precisa d[aeo]s?|combinar com)\s+(o |a |os |as |um |uma )?(retorno |resposta |definicao |aprovacao |validacao )?(d[aeo]s? )?(cliente|fornecedor|parceiro|terceiro|time de \w+|equipe de \w+|area de \w+|setor|juridico|financeiro|fiscal|contabilidade)\b";

    private static readonly Needs ContractNeeds = Needs.Of(2,
        new Element("endpoint", @"\b(get|post|put|patch|delete)\s+/\S+|/api/\S+|/v\d+/\S+|\b(endereco|url|rota|endpoint)\s*[:=]\s*\S+", "o endereço do serviço (a rota, por exemplo POST /pedidos)"),
        new("fields", "\\b(campos?|parametros?|payload|body|corpo|request|response|resposta|propriedades|atributos)\\b|\"\\w+\"\\s*:", "os campos de entrada e de saída"),
        new Element("errors", @"\b(erros?|codigos? de (erro|status)|status \d{3}|http \d{3}|json|xml|openapi|swagger|retrocompat\w*|versao da api)\b", "os erros possíveis e o formato (JSON, por exemplo)"));

    private static readonly Needs MigrationNeeds = Needs.Of(2,
        new Element("existing", @"\b(dados? (existentes?|antigos?|atuais|legados?)|registros? (existentes?|antigos?|atuais)|legado|historico|retroativ\w*|backfill|ja (gravad|cadastrad|existent)\w*|base atual|massa de dados)\b", "o que acontece com os dados que já existem"),
        new Element("rollback", @"\b(rollback|reverter|reversao|desfazer|voltar atras|plano de retorno|plano de contingencia|backup|migration down)\b", "como desfazer a mudança se algo der errado"));

    private static readonly Needs AccessNeeds = Needs.Of(2,
        new Element("who", @"\b(perfil|perfis|papel|papeis|role|roles|grupo|grupos|admin\w*|gestor\w*|operador\w*|vendedor\w*|usuario comum|usuarios comuns|qualquer usuario|todos os usuarios|somente|apenas)\b", "quais perfis ou papéis são afetados"),
        new Element("what", @"\b(pode|podem|podera|poderao|permit\w+|bloque\w+|acesso|visualiz\w+|edit\w+|cria\w*|exclu\w+|aprov\w+|ler|escrev\w+|nega\w*)\b", "o que cada perfil passa a poder (ou deixa de poder) fazer"));

    private static readonly Needs SourceNeeds = Needs.Of(1,
        new Element("source", @"https?://|\b(documento|documentacao|especificacao|politica|manual|wiki|confluence|norma|lei|resolucao|contrato|planilha|conforme|segundo|de acordo com|definid[oa] (pel[oa]|por)|area de|time de|equipe de|setor|diretoria|juridico|financeiro|fiscal|cliente (informou|definiu|pediu))\b", "o documento, a política ou a área que define a regra"));

    public static readonly IReadOnlyList<ReadinessRule> All =
    [
        new("description_missing", true,
            "Qual é o objetivo desta tarefa? Explique em poucas frases o que precisa mudar e para quem.",
            "Sem descrição não dá para saber o que implementar nem o que pode ser afetado.",
            [ReadinessOwners.Analyst, ReadinessOwners.Customer], Needs.Words(4),
            context => HasDescription(context.Ticket) ? [] : [Hit("description_missing", "ticket", "A descrição e os critérios do ticket têm menos de " + MinDescriptionChars + " caracteres.")],
            context => HasDescription(context.Ticket)),

        new("criteria_missing", true,
            "Como saberemos que a tarefa está pronta? Liste os critérios de aceite, com exemplos do que deve acontecer.",
            "Sem critério de aceite não há como conferir se a entrega resolve o pedido.",
            [ReadinessOwners.Analyst, ReadinessOwners.Customer], Needs.Words(6),
            context => HasCriteria(context.Ticket) ? [] : [Hit("criteria_missing", "ticket", "O ticket não tem critérios de aceite (campo, seção ou checklist).")],
            context => HasCriteria(context.Ticket)),

        new("contract_unspecified", true,
            "Qual é o formato esperado da integração (endereço, campos de entrada e saída, erros)? Quem usa hoje precisa mudar?",
            "A tarefa mexe em um contrato de integração: quem consome pode quebrar se o formato mudar sem aviso.",
            [ReadinessOwners.SystemOwner, ReadinessOwners.Documentation], ContractNeeds,
            context => context.Signals.PublicContract ? [HitWithSnippet("contract_unspecified", context.Ticket, @"\b(contrato\w*|endpoints?|rotas?|schema|api publica|openapi|swagger|breaking)\b", "ticket")] : [],
            context => ContractNeeds.Check(context.Ticket.Corpus).Satisfied),

        new("data_migration_unspecified", true,
            "O que acontece com os dados que já existem (migrar, manter ou descartar)? Como desfazer se der errado?",
            "A mudança toca a estrutura de dados: sem esse cuidado há risco de perder ou deixar inconsistente o que já está gravado.",
            [ReadinessOwners.SystemOwner, ReadinessOwners.Analyst], MigrationNeeds,
            context => context.Signals.Signals.Contains("data:migration") ? [HitWithSnippet("data_migration_unspecified", context.Ticket, @"\b(migracao|migracoes|migration\w*|esquema do banco|schema do banco|alterar tabela|colunas?)\b", "ticket")] : [],
            context => MigrationNeeds.Check(context.Ticket.Corpus).Satisfied),

        new("access_rules_unspecified", true,
            "Quem pode fazer o quê depois da mudança (perfis ou permissões)? Algum acesso atual deixa de existir?",
            "A tarefa mexe em acesso: uma regra errada pode liberar ou bloquear pessoas indevidamente.",
            [ReadinessOwners.Analyst, ReadinessOwners.SystemOwner], AccessNeeds,
            context => context.Signals.Signals.Contains("security:auth") ? [HitWithSnippet("access_rules_unspecified", context.Ticket, @"\b(autentic\w*|autoriz\w*|login|logout|senha\w*|sessao|sessoes|permissao|permissoes|perfil de acesso|jwt|oauth|sso|rbac)\b", "ticket")] : [],
            context => AccessNeeds.Check(context.Ticket.Corpus).Satisfied),

        new("business_rule_without_source", true,
            "De onde vem a regra de negócio citada (documento, política ou área responsável)? Informe valores, exceções e a fonte.",
            "Regra sem fonte vira suposição: implementar errado afeta valores ou decisões do negócio.",
            [ReadinessOwners.Analyst, ReadinessOwners.Customer, ReadinessOwners.Documentation], SourceNeeds,
            context => ReadinessText.Matches(BusinessWords, ReadinessText.Fold(context.Ticket.Ask)) ? [HitWithSnippet("business_rule_without_source", context.Ticket, BusinessWords, "ticket")] : [],
            context => context.Ticket.HasSourceArtifact || SourceNeeds.Check(context.Ticket.Corpus).Satisfied),

        new("external_dependency_open", true,
            "Esta dependência já foi resolvida? Se sim, informe o que foi entregue ou decidido.",
            "A tarefa depende de algo fora do time: começar antes pode gerar retrabalho.",
            [ReadinessOwners.Customer, ReadinessOwners.SystemOwner], Needs.Words(4),
            ExternalDependencies,
            _ => false),

        new("no_project_evidence", false,
            "Qual tela, módulo ou serviço será alterado?",
            "O Spock não achou no projeto trechos ligados a esta tarefa e não conseguiu medir o impacto no código (Sem dado).",
            [ReadinessOwners.SystemOwner], Needs.Words(3),
            context => context.Map is { Checked: true, EvidenceFiles: 0 } ? [Hit("no_project_evidence", "project", "O índice do projeto não trouxe arquivo ligado ao pedido.")] : [],
            _ => false),

        new("scope_broad", false,
            "O que fica de fora do escopo desta primeira entrega?",
            "O pedido parece amplo: sem limite, a tarefa cresce e o impacto fica difícil de medir.",
            [ReadinessOwners.Analyst], Needs.Words(6),
            context => context.Signals.Broad ? [HitWithSnippet("scope_broad", context.Ticket, @"\b(todos os modulos|varios modulos|multiplos modulos|varias camadas|todas as camadas|projeto inteiro|todo o sistema|ponta a ponta|tudo)\b", "ticket")] : [],
            _ => false),

        new("cited_file_missing", false,
            "O arquivo citado na tarefa não existe no projeto. Qual é o caminho correto, ou é um arquivo novo?",
            "Uma referência que não bate com o projeto pode levar a mudar o lugar errado.",
            [ReadinessOwners.SystemOwner], Needs.Words(3),
            context => [.. context.MissingPaths.Select(path => new RuleHit("q-cited-file-missing-" + Hashing.Sha256(path)[..6], "cited_file_missing",
                $"O arquivo '{path}' citado na tarefa não existe no projeto. Qual é o caminho correto, ou é um arquivo novo?", new ReadinessEvidence("ticket", path)))],
            _ => false)
    ];

    private static readonly IReadOnlyDictionary<string, ReadinessRule> ByCode = All.ToDictionary(rule => rule.Code, StringComparer.Ordinal);

    public static ReadinessRule? Find(string code) => ByCode.GetValueOrDefault(code);

    public static string IdOf(string code) => "q-" + code.Replace('_', '-');

    /// <summary>A porta de impacto: só tarefa de mudança, e só com sinal de que ela toca algo que importa (ou o mapa dizendo que há quem dependa).</summary>
    public static (bool HasImpact, IReadOnlyList<string> Notes) Gate(TaskSignals signals, ReadinessMap map)
    {
        var notes = new List<string>();
        if (!ChangeKinds.Contains(signals.Kind))
        {
            notes.Add(signals.ReadOnly || signals.Kind == TaskKinds.Investigation
                ? "O pedido é de investigação ou somente leitura: não muda o sistema."
                : "O pedido não tem verbo de mudança: o Spock não o trata como alteração do sistema.");
            return (false, notes);
        }

        var reasons = new List<string>();
        if (signals.Sensitive) reasons.Add("mexe em acesso, segredo ou dado sensível");
        if (signals.PublicContract) reasons.Add("cita contrato ou integração");
        if (signals.Signals.Contains("data:migration")) reasons.Add("cita migração de dados");
        if (signals.Manifest) reasons.Add("cita dependências ou manifestos do projeto");
        if (signals.Broad) reasons.Add("tem escopo amplo");
        if (signals.Risk != TaskRisks.Low) reasons.Add($"risco {(signals.Risk == TaskRisks.High ? "alto" : "médio")} pela leitura do pedido");
        if (map.Dependents is > 0) reasons.Add($"{map.Dependents} arquivo(s) dependem do que ela toca");
        if (reasons.Count == 0)
        {
            notes.Add("Nenhum sinal de impacto no pedido nem no mapa do projeto. Isso não prova que não há impacto.");
            return (false, notes);
        }

        notes.AddRange(reasons.Select(reason => "Tem impacto: " + reason + "."));
        return (true, notes);
    }

    private static bool HasDescription(ReadinessTicket ticket) =>
        (ticket.Description + ticket.CriteriaField).Trim().Length >= MinDescriptionChars;

    private static bool HasCriteria(ReadinessTicket ticket) =>
        PlanningText.HasCriteria(new PlanItemInput(ticket.Key, ticket.Title, ticket.Type, "", "", "unknown", ticket.Description, [], [], null, [], [],
            string.IsNullOrWhiteSpace(ticket.CriteriaField) ? [] : [ticket.CriteriaField]));

    private static RuleHit Hit(string code, string source, string excerpt) =>
        new(ReadinessRules.IdOf(code), code, null, new ReadinessEvidence(source, ReadinessText.Flat(excerpt, 200)));

    private static RuleHit HitWithSnippet(string code, ReadinessTicket ticket, string pattern, string source)
    {
        var snippet = ReadinessText.Snippet(ticket.Ask, pattern);
        return new(ReadinessRules.IdOf(code), code, null, snippet is null ? null : new ReadinessEvidence(source, snippet));
    }

    private static IReadOnlyList<RuleHit> ExternalDependencies(RuleContext context)
    {
        var hits = new List<RuleHit>();
        foreach (var blocker in context.Ticket.Blockers.Where(item => !(item.Known && item.Done)))
        {
            var label = string.IsNullOrWhiteSpace(blocker.Title) ? blocker.Key : $"{blocker.Key} ({ReadinessText.Flat(blocker.Title, 60)})";
            var state = blocker.Known ? $"está '{blocker.Status}'" : "não está entre os itens sincronizados, então o estado dela é Sem dado";
            hits.Add(new RuleHit("q-external-dependency-open-" + Key(blocker.Key), "external_dependency_open",
                $"A tarefa depende de {label}. Essa dependência já foi resolvida? Se sim, informe o que foi entregue ou decidido.",
                new ReadinessEvidence("link", $"Bloqueada por {blocker.Key}: {state}.")));
        }

        var snippet = ReadinessText.Snippet(context.Ticket.Ask + "\n" + string.Join('\n', context.Ticket.Comments), ExternalParty);
        if (snippet is not null)
            hits.Add(new RuleHit("q-external-dependency-open-texto", "external_dependency_open",
                "O ticket cita uma pendência com alguém de fora do time. Ela já foi resolvida? Se sim, informe a decisão ou o que foi entregue.",
                new ReadinessEvidence("ticket", snippet)));
        return hits;
    }

    private static string Key(string key) => Regex.Replace(key.ToLowerInvariant(), "[^a-z0-9]+", "-", RegexOptions.CultureInvariant, Timeout).Trim('-');
}
