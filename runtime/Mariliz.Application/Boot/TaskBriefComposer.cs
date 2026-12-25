using Mariliz.Application.Context;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Boot;

/// <summary>
/// Junta o que o pedido diz (<see cref="TaskSignalReader"/>) com o que o projeto sabe (<see cref="TaskBriefSources"/>) e monta o brief pela tabela
/// de plano mínimo adaptativo (docs/integration-audit/spock-target-architecture.md §5.3). Puro e determinístico: sem modelo, sem disco, sem
/// relógio. O que não se sabe entra em <see cref="TaskBrief.Limitations"/>, nunca é inventado.
/// </summary>
public static class TaskBriefComposer
{
    public const int MaxSignals = 14;
    public const int MaxEvidence = 5;

    public static TaskBrief Compose(string? request, TaskBriefSources sources)
    {
        var read = TaskSignalReader.Read(request);
        var limitations = new List<string>(sources.Limitations);

        var existing = read.CitedPaths.Where(sources.ExistingPaths.Contains).ToList();
        var missing = read.CitedPaths.Count - existing.Count;
        if (missing > 0) limitations.Add($"{missing} caminho(s) citado(s) no pedido não existem no projeto e foram ignorados.");
        if (read.IgnoredPaths.Count > 0) limitations.Add("Caminho absoluto ou fora do projeto no pedido foi ignorado: só caminhos relativos à raiz entram.");

        var signals = new List<string>(read.Signals);
        var modules = Modules(existing, sources.Evidence);
        foreach (var module in modules.Take(4)) signals.Add($"touches:{module}");
        foreach (var layer in Layers(existing.Concat(sources.Evidence?.Select(item => item.Path) ?? [])).Take(3)) signals.Add($"layer:{layer}");
        var multi = read.Broad || modules.Count >= 2;
        if (modules.Count >= 2) signals.Add("scope:multi_module");

        var kind = read.Kind;
        var risk = TaskSignalReader.RiskOf(kind, read.Sensitive, read.PublicContract, read.Manifest, read.Broad, existing.Count, modules.Count);

        var focus = existing.Count > 0 ? existing[0] : sources.Evidence is { Count: > 0 } evidence ? ModuleOf(evidence[0].Path) : null;
        var intent = kind == TaskKinds.Investigation ? "investigation" : "development";
        var context = new TaskBriefContext("spock_context_bootstrap", intent, focus, [.. (sources.Evidence ?? []).Take(MaxEvidence)]);

        var stories = Quality.Delivery.BacklogStories.Cited(request);
        var asked = Quality.Delivery.BacklogStories.CitedCount(request);
        var plan = Plan(kind, read, multi, existing, focus, intent, sources.PendingAgentProposals, stories, asked > stories.Count);
        var constraints = new List<string>(sources.Constraints);
        constraints.AddRange(RuleConstraints(kind, read));

        limitations.Insert(0, "Brief determinístico, sem modelo: tipo e risco saem das palavras do pedido, dos caminhos citados e do índice; não é leitura do código.");
        if (modules.Count == 0 && sources.Evidence is null) limitations.Add("Módulos tocados não estimados: sem evidência do índice. Confirme com spock_impact antes de editar.");
        if (kind == TaskKinds.Investigation) limitations.Add("Investigação sem alteração: o plano não tem passos de verificação. Se a tarefa virar mudança, peça um novo brief.");

        // Um pedido grande demais gasta a sessão antes da revisão: o aviso vai para a pessoa (limites) e a ordem de partir, para o agente.
        if (kind != TaskKinds.Investigation && asked > Quality.Delivery.BacklogStories.MaxCited)
        {
            limitations.Insert(0, $"Pedido grande: cita {asked} histórias do backlog, mais do que uma sessão costuma entregar e revisar. Para gastar menos e revisar cada parte, peça até {Quality.Delivery.BacklogStories.MaxCited} por tarefa.");
            constraints.Insert(0, $"O pedido cita {asked} histórias: entregue em partes de até {Quality.Delivery.BacklogStories.MaxCited}, na ordem do backlog. Feche cada parte (testes, conferência das telas quando o projeto tiver npm run check:visual, spock_review_changes, spock_delivery_check e commit) antes de começar a próxima, rode a conferência já na primeira tela pronta e diga no fim quais ficaram para outra tarefa.");
        }
        // O que fica para o fim é o que a sessão sem orçamento não faz: a conferência acompanha cada história.
        else if (kind != TaskKinds.Investigation && asked > 1)
            constraints.Insert(0, $"O pedido cita {asked} histórias: feche uma de cada vez (testes, conferência das telas quando o projeto tiver npm run check:visual, e commit) antes de começar a próxima; rode a conferência já na primeira tela pronta, não deixe para o fim.");

        return new TaskBrief(kind, risk, [.. signals.Distinct(StringComparer.Ordinal).Take(MaxSignals)], context, constraints, plan, Approvals(kind, read), limitations);
    }

    private static TaskBriefPlan Plan(string kind, TaskSignals read, bool multi, IReadOnlyList<string> existing, string? focus, string intent, int? pendingProposals,
        IReadOnlyList<string> stories, bool moreStories)
    {
        var steps = new List<TaskBriefStep>();
        var required = new List<string>();
        var optional = new List<string>();

        void Add(TaskBriefStep step, bool mandatory)
        {
            if (steps.Any(item => item.Id == step.Id)) return;
            steps.Add(step);
            (mandatory ? required : optional).Add(step.Id);
        }

        var contextArgs = new Dictionary<string, string> { ["intent"] = intent };
        if (focus is not null) contextArgs["focus"] = focus;
        Add(new("context", "spock_context_bootstrap", TaskBriefWhen.Start,
            kind == TaskKinds.Investigation ? "O pacote de investigação: o que mudou, achados, decisões e riscos sobre o assunto." : "O pacote de desenvolvimento sobre o foco: evidências, testes do foco e conhecimento aprovado.",
            contextArgs), kind == TaskKinds.Investigation);

        // Investigar sem alterar não verifica nada: não há o que revisar nem o que conferir na entrega.
        if (kind == TaskKinds.Investigation) return new TaskBriefPlan(steps, required, optional);

        var target = existing.Count > 0 ? existing[0] : focus;
        // Dois saltos e os testes numa lista própria: é o que o plano precisa para dizer o que rodar, e a força de cada arquivo diz o quanto confiar.
        var impactArgs = new Dictionary<string, string>();
        if (target is not null) impactArgs["target"] = target;
        impactArgs["depth"] = TaskImpactReader.Depth.ToString(System.Globalization.CultureInfo.InvariantCulture);
        impactArgs["include"] = "tests";

        if (kind == TaskKinds.Refactor)
            Add(new("architecture_reference", "spock_architecture_reference", TaskBriefWhen.BeforeEdit, "Os padrões da Organização para o que será reorganizado: quando usar e quando evitar."), false);
        if (kind == TaskKinds.Feature && !multi)
            Add(new("decisions", "decisions", TaskBriefWhen.BeforeEdit, "As decisões registradas que cobrem a área, antes de criar algo que as contradiga."), false);

        if (multi || read.PublicContract || kind == TaskKinds.Refactor || kind == TaskKinds.Security)
        {
            var why = read.PublicContract ? "Contrato público: quem depende dele, com a linha, antes de mudar."
                : kind == TaskKinds.Security ? "Área sensível: quem depende do código que será corrigido, para a correção não quebrar quem o usa."
                : "Mais de um módulo: quem depende do que será mudado, com a linha e os testes.";
            why += " Com depth segue os dependentes dos dependentes (cada arquivo vem com a distância e a força do caminho, que é uma faixa e não uma probabilidade) e com include tests traz os testes a rodar; leia os pontos cegos da resposta.";
            if (target is null) why += " Informe `target` com o arquivo assim que souber qual é.";
            Add(new("impact", "spock_impact", TaskBriefWhen.BeforeEdit, why, impactArgs),
                multi || read.PublicContract || kind == TaskKinds.Security && target is not null);
        }

        if (multi || kind == TaskKinds.Refactor)
            Add(new("architecture_assessment", "spock_architecture_assessment_prepare", TaskBriefWhen.BeforeDone,
                kind == TaskKinds.Refactor ? "Avaliação de arquitetura antes e depois: a refatoração não pode piorar camadas e dependências." : "Camadas ou módulos diferentes: confira a arquitetura depois de mudar."), false);

        Add(new("tests", null, TaskBriefWhen.BeforeDone, "Rode os testes que cobrem o que mudou (os comandos estão em project_briefing). O Spock não os roda pelo MCP."), false);

        if (read.Manifest)
            Add(new("version_check", "spock_version_check", TaskBriefWhen.BeforeDone, "Manifesto ou dependência no caminho: confere versão trocada sem pedido e combinação incompatível."), true);

        Add(new("review", "spock_review_changes", TaskBriefWhen.BeforeDone,
            kind == TaskKinds.Security || read.Sensitive
                ? "Obrigatória: área sensível. Qualquer achado QR-SEC reprova a entrega; corrija e chame de novo."
                : "Revisa as alterações não commitadas com os juízes determinísticos antes de encerrar o turno; com a pasta limpa, revisa os commits da branch contra a base da tarefa (`base` escolhe outra). Vale antes ou depois do commit, se o conteúdo não mudar."), true);

        // O pedido que nomeia histórias do backlog leva os ids delas ao passo: é o que faz o juiz de cobertura receber os critérios de aceite de todas.
        var cited = string.Join(", ", stories);
        var named = stories.Count == 1 ? $"a história {cited} do backlog: informe `story` para o Spock ler os critérios de aceite dela"
            : $"as histórias {cited} do backlog: informe todas em `story`, separadas por vírgula, para o Spock ler os critérios de aceite de cada uma";
        var next = moreStories ? " O pedido cita mais: nas partes seguintes, passe em `story` as histórias de cada uma." : "";
        Add(new("delivery", "spock_delivery_check", TaskBriefWhen.BeforeDone,
            stories.Count > 0 ? $"O pedido cita {named} e medir a cobertura (gates DG-001 e DG-005).{next} {DeliveryEvaluationSummary.CriterionMarkGuide} Se a tarefa veio de um item de trabalho, informe também `item`. Uma revisão feita antes do commit continua valendo depois dele se o conteúdo não mudou (DG-002). Testes (DG-004) só contam se o Spock os executou: o que você rodou é relato."
            : read.PublicContract ? "Contrato público: confira a entrega contra os critérios do item (informe `item`)." : "Se a tarefa veio de um item de trabalho, confira a entrega (informe `item`).",
            stories.Count > 0 ? new Dictionary<string, string> { ["story"] = cited } : null), false);

        Add(new(KnowledgeStepId, KnowledgeProposeTool.Name, TaskBriefWhen.BeforeDone, KnowledgeReminder(kind, pendingProposals)), false);

        return new TaskBriefPlan(steps, required, optional);
    }

    public const string KnowledgeStepId = "knowledge";

    // O lembrete sai do tipo da tarefa (correção acha causa raiz; mudança e refatoração tomam decisões) e da fila de candidatos que existe de verdade.
    // Nunca é obrigatório: o agente só propõe o que aprendeu, e quem aprova é a pessoa, na tela Conhecimento.
    private static string KnowledgeReminder(string kind, int? pending)
    {
        var what = kind is TaskKinds.Bugfix or TaskKinds.Security
            ? "Se achou a causa raiz do defeito, proponha-a como problema conhecido, ancorada nos arquivos onde ela mora."
            : "Se tomou uma decisão que a próxima tarefa precisa saber (padrão, regra ou convenção do projeto), proponha-a, ancorada nos arquivos a que vale.";
        var rest = " Só vira candidato: a pessoa aprova ou recusa na tela Conhecimento. Não proponha o que o código já diz.";
        if (pending is { } waiting && waiting >= KnowledgeProposeTool.MaxPendingFromIde)
            return $"A fila de candidatos de agentes está cheia ({waiting} de {KnowledgeProposeTool.MaxPendingFromIde}): a ferramenta recusa até a pessoa revisar na tela Conhecimento. " +
                   "Se aprendeu algo que vale guardar, diga isso na resposta final em vez de insistir.";
        return what + rest + (pending is { } open and > 0 ? $" Já esperam a pessoa {open} de {KnowledgeProposeTool.MaxPendingFromIde} candidatos." : "");
    }

    private static IReadOnlyList<string> Approvals(string kind, TaskSignals read)
    {
        var approvals = new List<string> { "O que altera o projeto continua por plano aprovado na tela do Spock; o brief não executa nem grava nada." };
        if (kind == TaskKinds.Security || read.Sensitive && kind != TaskKinds.Investigation)
            approvals.Add("A varredura de segurança roda na tela (/seguranca), por decisão da pessoa; o MCP não a executa.");
        if (kind != TaskKinds.Investigation)
            approvals.Add("Se a mudança precisar do fluxo de engenharia do Spock (pedido com aprovação), é a pessoa quem abre /pedido no aplicativo.");
        return approvals;
    }

    // As regras de revisão que valem para este tipo de tarefa: ids estáveis do motor, não texto escrito por modelo.
    private static IEnumerable<string> RuleConstraints(string kind, TaskSignals read)
    {
        if (kind == TaskKinds.Investigation) yield break;
        yield return "A revisão reprova teste apagado, pulado ou removido (QR-REG-001, QR-REG-002, QR-REG-003): não enfraqueça verificação para passar.";
        if (kind == TaskKinds.Security || read.Sensitive)
            yield return "Segredo no código, SQL por concatenação, execução dinâmica e TLS desligado reprovam a revisão (QR-SEC-001 a QR-SEC-006).";
        if (read.Manifest) yield return "Manifesto alterado sem o arquivo de lock reprova a revisão (QR-CMP-001).";
    }

    // O módulo é a pasta de nível mais alto que não seja só um contêiner (src, runtime...): dois níveis quando o primeiro é um contêiner.
    private static readonly HashSet<string> Containers = new(StringComparer.OrdinalIgnoreCase) { "src", "source", "runtime", "app", "apps", "packages", "libs", "lib", "services", "modules", "tests", "test" };

    private static string ModuleOf(string path)
    {
        var parts = path.Split('/');
        if (parts.Length <= 1) return ".";
        return Containers.Contains(parts[0]) && parts.Length > 2 ? $"{parts[0]}/{parts[1]}" : parts[0];
    }

    private static List<string> Modules(IEnumerable<string> existing, IReadOnlyList<TaskBriefEvidence>? evidence) =>
        [.. existing.Concat(evidence?.Select(item => item.Path) ?? []).Select(ModuleOf).Where(module => module != ".").Distinct(StringComparer.Ordinal)];

    private static IEnumerable<string> Layers(IEnumerable<string> paths)
    {
        var found = new List<string>();
        foreach (var path in paths)
            foreach (var part in path.ToLowerInvariant().Split('/', '.'))
            {
                var layer = part switch
                {
                    "domain" or "core" => "domain",
                    "application" or "services" => "application",
                    "infrastructure" or "infra" or "data" => "infrastructure",
                    "ui" or "desktop" or "frontend" or "web" or "components" or "pages" => "ui",
                    "tests" or "test" => "tests",
                    _ => null
                };
                if (layer is not null && !found.Contains(layer)) found.Add(layer);
            }
        return found;
    }
}
