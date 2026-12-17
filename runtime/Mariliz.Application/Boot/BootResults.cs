namespace Mariliz.Application.Boot;

/// <summary>
/// O fim de um Boot, escrito pelo motor a partir do que os passos fizeram: o que foi feito, o que foi consultado, o que mudou, o
/// que foi conferido, o que deu problema e o que falta. Sucesso só é dito quando um passo concluiu; o que não rodou aparece como
/// pendência ou limitação.
/// </summary>
public static class BootResults
{
    private static readonly Dictionary<string, string> Unknowns = new(StringComparer.Ordinal)
    {
        ["model"] = "os provedores de IA",
        ["integrations"] = "as integrações",
        ["cloud"] = "as conexões cloud",
        ["harness"] = "o Harness",
        ["profile"] = "o perfil tecnológico"
    };

    // Só o fato de o modelo ter ajudado; o que ele escreveu como motivo não é usado em lugar nenhum.
    public const string ModelNote = "Entendido com ajuda do modelo; o motor conferiu que a capacidade existe no catálogo e decidiu o resto.";

    // Perguntar "qual delas?" é inútil quando todas as opções esbarram na mesma falta: o que a pessoa precisa saber é a falta.
    private static CapabilityStatus? SharedBlock(IntentResult intent, IReadOnlyList<CapabilityStatus> statuses)
    {
        var candidates = intent.Candidates.Select(candidate => statuses.First(status => status.Capability.Id == candidate.CapabilityId)).ToList();
        if (candidates.Count < 2) return null;
        var blocked = candidates.All(status => status.Availability is not (CapabilityAvailability.Available or CapabilityAvailability.Partial));
        return blocked && candidates.Select(status => (status.Availability, status.Reason)).Distinct().Count() == 1 ? candidates[0] : null;
    }

    public static BootResult Unresolved(IntentResult intent, CapabilityRegistry registry, BootFacts facts, IReadOnlyList<CapabilityStatus> statuses)
    {
        if (intent.Resolution == IntentResolution.NeedsClarification && SharedBlock(intent, statuses) is { } shared)
        {
            var blocked = Blocked(shared.Capability, shared, intent, registry, facts);
            var names = string.Join(" e ", intent.Candidates.Select(candidate => registry.Find(candidate.CapabilityId)!.Name));
            blocked.Headline = $"O pedido cabe em {names}, mas nenhuma delas pode continuar ainda.";
            return blocked;
        }

        if (intent.Resolution == IntentResolution.OutOfScope)
        {
            var outOfScope = new BootResult
            {
                Outcome = BootOutcomes.Unsupported,
                Headline = intent.Question ?? ProjectScope.OutOfScopeQuestion,
                Done = ["Li o pedido e confirei se ele é sobre o projeto."],
                Changes = [],
                Validations = ["O Spock não é um chat genérico: só atende o que explica ou melhora este projeto."],
                NextStep = ProjectScope.OutOfScopeNextStep,
                Alternatives = []
            };
            AttachObservability(outOfScope, null, facts, intent);
            return outOfScope;
        }

        var result = new BootResult
        {
            Headline = intent.Question ?? "Não entendi o pedido.",
            Done = ["Li o pedido e comparei com as capacidades do Spock."],
            Changes = [],
            Validations = ["Nada foi executado: o Spock prefere perguntar a escolher errado."]
        };
        if (intent.Source == "model") result.Done.Add(ModelNote);
        result.Alternatives = [.. intent.Candidates.Select(candidate => Alternative(registry, candidate, statuses))];
        if (intent.Resolution == IntentResolution.NeedsClarification)
        {
            result.Outcome = BootOutcomes.NeedsClarification;
            result.NextStep = "Escolha uma das opções para eu continuar.";
        }
        else
        {
            result.Outcome = BootOutcomes.Unsupported;
            result.NextStep = "Descreva o resultado que você quer, ou comece por uma das atividades da tela inicial.";
        }
        AttachObservability(result, null, facts, intent);
        return result;
    }

    public static BootResult Blocked(Capability capability, CapabilityStatus status, IntentResult intent, CapabilityRegistry registry, BootFacts facts)
    {
        var result = new BootResult
        {
            Outcome = status.Availability == CapabilityAvailability.Unavailable ? BootOutcomes.Unsupported : BootOutcomes.NeedsInput,
            Headline = $"Entendi: {capability.Name}. Mas não dá para continuar ainda.",
            Done = ["Reconheci o pedido.", "Conferi o que a capacidade precisa."],
            Problems = [status.Reason ?? "A capacidade não está disponível."],
            Changes = [],
            Validations = [$"Disponibilidade: {BootPlanner.Describe(status.Availability).ToLowerInvariant()}."]
        };
        if (intent.Source == "model") result.Done.Insert(1, ModelNote);
        (result.NextStep, result.Route, result.RouteLabel) = status.Availability switch
        {
            CapabilityAvailability.BlockedByPermission => ("Escolha ou abra um projeto e peça de novo.", null, null),
            CapabilityAvailability.NotConfigured => ("Configure um provedor de IA e peça de novo.", "/configuracoes/ia", "Abrir Modelos de IA"),
            CapabilityAvailability.DependsOnIntegration when facts.ConnectedIntegrations > 0 =>
                ("Vincule a conexão que já existe a este projeto e peça de novo: não é preciso conectar outra vez.", "/integracoes", "Vincular ao projeto"),
            CapabilityAvailability.DependsOnIntegration => ("Conecte e vincule o GitHub ou o Jira ao projeto e peça de novo.", "/integracoes", "Abrir Serviços"),
            _ => ("Esta capacidade não está disponível nesta versão do motor.", null, null)
        };
        var statuses = registry.Resolve(facts);
        result.Alternatives = [.. intent.Candidates.Where(candidate => candidate.CapabilityId != capability.Id)
            .Select(candidate => Alternative(registry, candidate, statuses))
            .Where(alternative => statuses.First(s => s.Capability.Id == alternative.CapabilityId).Availability is CapabilityAvailability.Available or CapabilityAvailability.Partial)];
        AttachObservability(result, null, facts, intent);
        return result;
    }

    public static BootResult Build(BootRecord record, BootFacts facts, CapabilityRegistry registry, Capability? capability, PermissionDecision? decision,
        string? previousContextVersion)
    {
        // Sem intenção reconhecida é o Project Boot, também quando é a recuperação dele.
        var result = record.Intent is null ? Project(record, facts, registry) : Request(record, facts, registry, capability, decision);

        if (previousContextVersion is not null && record.ContextVersion is not null)
            result.Validations.Add(previousContextVersion == record.ContextVersion
                ? "O contexto do projeto não mudou desde a interrupção."
                : "O contexto do projeto mudou desde a interrupção (vínculos, políticas ou Harness): o que já estava feito foi mantido e o resto foi refeito sobre o contexto novo.");
        foreach (var step in record.Steps.Where(step => step.Status == StepStatuses.Failed))
            result.Problems.Add($"{step.Title}: {step.Summary}");
        foreach (var step in record.Steps.Where(step => step.Kind is StepKinds.Context or StepKinds.Index && step.Status == StepStatuses.Completed))
            result.Problems.AddRange(step.Evidence);
        if (record.ContextPieceSelection is { Count: > 0 } selection)
            result.Selection = [.. selection];
        ApplyRequestAttachments(result, record);
        AttachObservability(result, record, facts, record.Intent);
        AttachHarnessObservability(result, facts);
        return result;
    }

    private static void ApplyRequestAttachments(BootResult result, BootRecord record)
    {
        if (record.RequestAttachments.Count == 0) return;
        result.AttachmentRefs = [.. record.RequestAttachments];
        var names = string.Join(", ", record.RequestAttachments.Select(attachment => attachment.Name));
        result.Validations.Add(
            $"Anexos indicados ({record.RequestAttachments.Count}): {names}. O Spock ainda não lê o conteúdo dos arquivos.");
    }

    private static void AttachHarnessObservability(BootResult result, BootFacts facts)
    {
        if (facts.Unknown.Contains("harness"))
        {
            result.Harness = new BootHarnessObservability { State = BootHarnessStates.Unknown };
            return;
        }

        if (!facts.ProjectAuthorized)
            return;

        var drift = facts.HarnessModified + facts.HarnessMissing;
        if (!facts.HarnessApplied)
        {
            result.Harness = new BootHarnessObservability
            {
                State = BootHarnessStates.Absent,
                Summary = "O Harness de Engenharia ainda não foi aplicado neste projeto."
            };
            return;
        }

        if (drift > 0)
        {
            result.Harness = new BootHarnessObservability
            {
                State = BootHarnessStates.Drift,
                Modified = facts.HarnessModified,
                Missing = facts.HarnessMissing,
                Summary =
                    $"O Harness está aplicado, mas {drift} arquivo(s) gerenciado(s) estão alterados ou ausentes. Atualize pelo fluxo Configurar."
            };
            return;
        }

        result.Harness = new BootHarnessObservability
        {
            State = BootHarnessStates.Applied,
            Summary = "O Harness de Engenharia está aplicado e os arquivos gerenciados conferem."
        };
    }

    // Tools = métodos/passos que rodaram; modelo = estágio + provedor conhecido + id só se a chamada gravou;
    // juízes = só se quality.review_* concluiu neste Boot. Sem inventar.
    private static void AttachObservability(BootResult result, BootRecord? record, BootFacts facts, IntentResult? intent)
    {
        result.ToolsConsulted = record is null ? [] : ToolsConsulted(record);
        result.Model = new BootModelObservability
        {
            Stage = intent?.ModelStage,
            Provider = facts.Unknown.Contains("model") ? null : facts.ModelProvider,
            ModelId = record?.ModelUsage?.Model
        };
        result.Judges = JudgesOf(record);
    }

    private static List<string> ToolsConsulted(BootRecord record)
    {
        var tools = new List<string>();
        foreach (var step in record.Steps.Where(step => step.Status == StepStatuses.Completed))
        {
            // Um passo que só abre a tela carrega o método da ficha, mas o motor não o chamou: não é ferramenta consultada.
            if (step.Kind == StepKinds.Handoff) continue;
            if (!string.IsNullOrEmpty(step.Method)) tools.Add(step.Method);
            else if (step.Kind == StepKinds.Context) tools.Add("boot.context");
            else if (step.Kind == StepKinds.Index) tools.Add("boot.index");
        }
        return [.. tools.Distinct(StringComparer.Ordinal)];
    }

    // Só o passo de capacidade quality.review_* concluído; handoff sem execução não conta como parecer.
    private static BootJudgesObservability JudgesOf(BootRecord? record)
    {
        var step = record?.Steps.LastOrDefault(s =>
            s.Status == StepStatuses.Completed
            && s.Kind == StepKinds.Capability
            && s.CapabilityId is { } id
            && id.StartsWith("quality.review_", StringComparison.Ordinal));
        if (step is null) return new BootJudgesObservability();

        var notes = step.Evidence
            .Where(line => line.StartsWith("Não rodaram:", StringComparison.Ordinal)
                || line.Contains("juiz", StringComparison.OrdinalIgnoreCase))
            .ToList();
        return new BootJudgesObservability
        {
            CapabilityId = step.CapabilityId,
            Summary = string.IsNullOrWhiteSpace(step.Summary) ? null : step.Summary,
            Notes = notes,
            Verdicts = step.Judges is { Count: > 0 } ? [.. step.Judges] : null
        };
    }

    // "Abrir" só serve a nome de tela; nome que já é um verbo ("Configurar o ambiente...") vale sozinho no botão.
    private static string RouteLabel(string name) =>
        name.Split(' ')[0] is { Length: > 2 } first && first[^2..] is "ar" or "er" or "ir" ? name : $"Abrir {name}";

    // A escolha da tarefa é feita no cartão do Início, que lê a lista pelo motor; por isso estas etapas não abrem uma tela por si.
    public const string OpenItemsId = "management.open_items";

    // O que o Spock já deixou pronto no projeto não vira etapa de novo: configurar o ambiente de um projeto que já tem o Harness aplicado
    // só faria a pessoa passar por uma tela sem nada a mudar.
    public const string RequestId = "engineering.request";

    // O pedido de engenharia não exige provedor: sem ele segue pelas regras do motor. Dizer isso (e o que há instalado) evita a pessoa
    // achar que precisa de uma chave para começar, e mostra o outro caminho: o agente que ela já usa.
    private static string WithoutModel(BootFacts facts) => facts.Agents.Count > 0
        ? $"Nenhum provedor de IA configurado: o pedido segue pelas regras do motor, sem planejamento nem análise por modelo. Agentes instalados neste computador: {string.Join(", ", facts.Agents)}; o Spock trabalha com eles pela tela Agentes de IA e pelo MCP do projeto, sem chave."
        : "Nenhum provedor de IA configurado: o pedido segue pelas regras do motor, sem planejamento nem análise por modelo. Para ter modelo, configure a chave de um provedor em Modelos de IA, ou instale um agente (Claude Code, Cursor ou Codex) para o Spock trabalhar com ele pelo MCP do projeto.";

    private static bool ReadsProjectSources(Capability capability, CapabilityRegistry registry) =>
        capability.Needs.HasFlag(CapabilityNeeds.ProjectIntegration)
        || capability.IsComposite && capability.Composes.Any(id => registry.Find(id)?.Needs.HasFlag(CapabilityNeeds.ProjectIntegration) == true);

    private static string? AlreadyReady(Capability member, BootFacts facts) =>
        member.Id == "engineering.configure" && facts.HarnessApplied ? "o Harness do Spock já está aplicado neste projeto" : null;

    private static BootResult Request(BootRecord record, BootFacts facts, CapabilityRegistry registry, Capability? capability, PermissionDecision? decision)
    {
        capability ??= registry.Find(record.Intent!.CapabilityId!)!;
        var result = new BootResult { Changes = [], Route = capability.Route, RouteLabel = capability.Route is null ? null : RouteLabel(capability.Name) };
        result.Done.Add($"Reconheci o pedido como \"{capability.Name}\".");
        if (record.Intent!.Source == "model") result.Done.Add(ModelNote);
        result.Done.Add("Conferi o projeto, a disponibilidade e a permissão.");
        if (!facts.ModelConfigured && (capability.Id == RequestId || capability.IsComposite && capability.Composes.Contains(RequestId)))
            result.Problems.Add(WithoutModel(facts));
        // A leitura segue com o que já foi sincronizado: a pessoa precisa saber que pode estar velho, e por quê.
        if (ReadsProjectSources(capability, registry))
            foreach (var issue in facts.SourceIssues) result.Problems.Add($"{issue.Describe()} Mostro o que já foi sincronizado.");

        if (capability.IsComposite)
        {
            var all = capability.Composes.Select(id => registry.Find(id)!).ToList();
            var members = all.Where(member => AlreadyReady(member, facts) is null).ToList();
            foreach (var ready in all.Except(members)) result.Done.Add($"Pulei \"{ready.Name}\": {AlreadyReady(ready, facts)}.");
            result.Outcome = BootOutcomes.Handoff;
            result.Headline = $"\"{capability.Name}\" tem {members.Count} etapas, uma de cada vez: {string.Join(", ", members.Select(member => member.Name))}.";
            var first = members[0];
            // Tarefa aberta é a primeira etapa: não há tela a abrir, o cartão mostra a lista.
            (result.Route, result.RouteLabel) = first.Id == OpenItemsId ? (null, null) : (first.Route, $"Começar por {first.Name}");
            result.Pending = [.. members.Skip(1).Select(member => $"Depois: {member.Name}, só quando a etapa anterior terminar e você aprovar.")];
            result.NextStep = first.Id == OpenItemsId
                ? "Escolha a tarefa: o Spock abre o pedido de engenharia já com ela e com o contexto do projeto."
                : $"Comece por \"{first.Name}\": o Spock prepara o ambiente do projeto antes de qualquer tarefa.";
            result.Validations.Add("Cada etapa abre a tela que já existe e pede a própria aprovação.");
            return result;
        }

        var step = record.Steps.FirstOrDefault(s => s.CapabilityId == capability.Id && s.Kind is StepKinds.Capability or StepKinds.Handoff);
        if (step?.Kind == StepKinds.Capability)
        {
            if (step.Status == StepStatuses.Completed)
            {
                result.Outcome = BootOutcomes.Answered;
                result.Headline = step.Summary;
                result.Done.Add($"Consultei \"{capability.Name}\" pelo mesmo caminho da tela.");
                result.Consulted = [.. step.Evidence];
                // Revisão sem todos os juízes não é aprovação: o que faltou vai para o que está pendente, à vista de quem lê.
                if (capability.Id.StartsWith("quality.review_", StringComparison.Ordinal))
                    result.Pending.AddRange(step.Evidence
                        .Where(line => line.StartsWith(QualitySummaries.NotRunPrefix, StringComparison.Ordinal))
                        .Select(line => $"Avaliação incompleta. {line}"));
                result.Validations.Add("O resultado veio do motor; o Spock não escreveu texto sobre ele.");
                result.Validations.Add("Nada no projeto foi alterado.");
                if (capability.Id == OpenItemsId) OpenItemsOutcome(result, step.Summary);
                result.NextStep = capability.Id == OpenItemsId ? result.NextStep
                    : step.Summary == CapabilitySummaries.ProfileMissing
                    ? "Use \"Analisar o projeto\" na tela inicial para o Spock conhecer as tecnologias."
                    : capability.Id == "connections.list"
                        // O estado de cada conexão já está na resposta; a tela serve a quem vai mudar algo, não a quem só queria saber.
                        ? "O estado de cada conexão está acima. Para conectar, trocar ou vincular uma ferramenta, abra \"Serviços\"; para agir sobre as tarefas, faça um pedido de engenharia."
                        : $"Abra \"{capability.Name}\" para ver o detalhe.";
            }
            else
            {
                result.Outcome = BootOutcomes.Failed;
                result.Headline = $"Não consegui consultar \"{capability.Name}\".";
                result.NextStep = "Tente de novo; se repetir, veja o Diagnóstico.";
            }
            return result;
        }

        result.Outcome = BootOutcomes.Handoff;
        result.Headline = $"Pronto para continuar em \"{capability.Name}\".";
        result.Validations.Add("Nada foi alterado: o Spock só preparou o caminho.");
        if (decision?.NeedsApproval == true) result.Pending.Add(decision.Reason);
        ApplyHarnessAwareness(result, capability, facts);
        if (result.NextStep is null)
            result.NextStep = decision?.NeedsApproval == true ? $"Abra \"{capability.Name}\", revise o que muda e aprove." : $"Abra \"{capability.Name}\".";
        return result;
    }

    // Pedidos de engenharia e qualidade sem Harness: explica o risco e oferece configurar pelo fluxo real (sem segundo apply).
    private static bool NeedsHarnessGuidance(Capability capability) =>
        capability.Id is RequestId or "engineering.code_question" or "engineering.modernization"
        || capability.Id.StartsWith("quality.", StringComparison.Ordinal);

    private static void ApplyHarnessAwareness(BootResult result, Capability capability, BootFacts facts)
    {
        if (!NeedsHarnessGuidance(capability)) return;

        var drift = facts.HarnessModified + facts.HarnessMissing;
        if (facts.HarnessApplied && drift == 0) return;

        if (!facts.HarnessApplied)
        {
            result.Problems.Add(
                "Este projeto ainda não tem um Harness de Engenharia configurado. Sem ele, agentes e IDEs podem trabalhar sem as regras arquiteturais, padrões de código e validações específicas do projeto.");
            result.Pending.Add("Recomendado: configurar o Harness antes (descoberta, plano com diff, aprovação e aplicação).");
        }
        else
        {
            result.Problems.Add(
                $"O Harness está aplicado, mas {drift} arquivo(s) gerenciado(s) estão alterados ou ausentes no disco. Sem corrigir, agentes e IDEs podem ignorar regras desatualizadas.");
            result.Pending.Add("Recomendado: revisar e atualizar o Harness pelo mesmo fluxo Configurar.");
        }

        OfferConfigureAlternative(
            result,
            capability,
            facts.HarnessApplied,
            facts.HarnessApplied
                ? "Atualiza o Harness pelo fluxo Configurar; nada é gravado sem a sua aprovação."
                : "Aplica o Harness pelo fluxo Configurar; nada é gravado sem a sua aprovação.");
    }

    private static void OfferConfigureAlternative(BootResult result, Capability capability, bool harnessApplied, string configureReason)
    {
        if (result.Alternatives.All(alternative => alternative.CapabilityId != "engineering.configure"))
            result.Alternatives.Insert(0, new BootAlternative
            {
                CapabilityId = "engineering.configure",
                Name = "Configurar o ambiente de engenharia",
                Reason = configureReason
            });
        result.NextStep = harnessApplied
            ? $"Você pode atualizar o Harness agora ou abrir \"{capability.Name}\" com as limitações acima."
            : $"Você pode configurar o Harness agora ou abrir \"{capability.Name}\" sem ele (com as limitações acima).";
    }

    // A lista é a resposta mesmo vazia: é o quadro do cartão que lê as fontes de novo quando a última leitura passou do prazo ou
    // nunca aconteceu. Mandar para Serviços escondia o quadro e, com ele, a única leitura que traria as tarefas.
    private static void OpenItemsOutcome(BootResult result, string summary)
    {
        var none = summary.StartsWith(ManagementSummaries.NoOpenItems, StringComparison.Ordinal)
            || summary.StartsWith(ManagementSummaries.OpenItemsNotRead, StringComparison.Ordinal);
        (result.Route, result.RouteLabel) = (null, null);
        result.NextStep = none
            ? "A lista abaixo lê as fontes do projeto agora; se continuar vazia, não há tarefa aberta e você pode descrever o pedido de engenharia direto."
            : "Escolha a tarefa: o Spock abre o pedido de engenharia já com ela e com o contexto do projeto.";
    }

    private static BootResult Project(BootRecord record, BootFacts facts, CapabilityRegistry registry)
    {
        var firstTime = facts.ProfileAnalyzedAt is null;
        var result = new BootResult
        {
            Outcome = BootOutcomes.Prepared,
            Changes = [],
            Route = facts.HarnessApplied ? "/projeto" : "/configurar"
        };
        result.RouteLabel = facts.HarnessApplied ? "Abrir o resumo do projeto" : "Configurar o ambiente";
        var capabilitySteps = record.Steps.Where(step => step.Kind == StepKinds.Capability).ToList();

        foreach (var step in record.Steps.Where(step => step.Status == StepStatuses.Completed && step.Kind != StepKinds.Check))
            result.Done.Add(step.Title + ".");
        var overviewDone = capabilitySteps.Any(step => step.CapabilityId == "engineering.project_overview" && step.Status == StepStatuses.Completed);
        // A análise acabou de gravar o perfil que a leitura do resumo já mostra: citar os dois repete a contagem.
        foreach (var step in capabilitySteps.Where(step => step.Status == StepStatuses.Completed && !(overviewDone && step.CapabilityId == "engineering.analyze_project")))
        {
            result.Consulted.Add(step.Summary);
            result.Consulted.AddRange(step.Evidence);
        }
        // A análise do projeto e a leitura do perfil dizem as mesmas coisas, uma depois da outra.
        result.Consulted = [.. result.Consulted.Distinct(StringComparer.Ordinal)];
        foreach (var step in capabilitySteps.Where(step => step.Status == StepStatuses.Skipped))
            result.Problems.Add($"{registry.Find(step.CapabilityId ?? "")?.Name ?? step.Title}: {step.Summary}");
        if (capabilitySteps.Any(step => step.CapabilityId == "engineering.analyze_project" && step.Status == StepStatuses.Completed))
            result.Changes.Add("O perfil tecnológico foi gravado na pasta de dados do Spock (fora do projeto).");

        result.Problems.Add("O Spock ainda não tem usuário nem organização: ele trabalha por projeto autorizado neste computador.");
        foreach (var unknown in facts.Unknown) result.Problems.Add($"Não consegui conferir {Unknowns.GetValueOrDefault(unknown, unknown)} agora.");

        if (!facts.HarnessApplied) result.Pending.Add("O Harness ainda não foi aplicado: o projeto não tem as regras gerenciadas pelo Spock.");
        if (firstTime && record.Autonomy < AutonomyLevel.Preparation) result.Pending.Add("O projeto ainda não foi analisado; no nível de observação o Spock não grava o perfil.");
        if (facts.IntegrationLinks == 0) result.Pending.Add("Nenhum GitHub ou Jira vinculado: a gestão não terá dados.");
        if (!facts.ModelConfigured)
            result.Pending.Add(facts.Agents.Count > 0
                ? $"Nenhum provedor de IA configurado: os assistentes do Spock ficam indisponíveis, mas o pedido de engenharia segue sem modelo e os agentes instalados ({string.Join(", ", facts.Agents)}) podem trabalhar no projeto pelo MCP."
                : "Nenhum provedor de IA configurado: assistentes e pedidos com IA ficam indisponíveis.");

        var statuses = registry.Resolve(facts);
        var ready = statuses.Count(status => status.Availability is CapabilityAvailability.Available or CapabilityAvailability.Partial);
        result.Validations.Add($"{ready} de {statuses.Count} capacidades estão prontas para este projeto.");
        result.Validations.Add("Cada leitura veio do motor, pelo mesmo caminho da interface.");
        result.Validations.Add("Nenhum arquivo do projeto foi criado nem alterado.");

        result.Headline = firstTime
            ? $"{facts.ProjectName ?? "O projeto"} é novo no Spock: reuni o contexto e o que ele já sabe."
            : $"{facts.ProjectName ?? "O projeto"} já é conhecido: nada foi reinicializado nem apagado.";
        // O próximo passo é uma ação; as pendências dizem o que falta, e a primeira nem sempre é o que fazer agora.
        result.NextStep = !facts.HarnessApplied
            ? "Configure o ambiente para o Spock gerenciar as regras dos agentes."
            : firstTime && record.Autonomy < AutonomyLevel.Preparation ? result.Pending[0]
            : facts.IntegrationLinks == 0 ? "Para ver prazos e riscos, conecte o GitHub ou o Jira em Serviços e vincule ao projeto."
            : !facts.ModelConfigured ? facts.Agents.Count > 0
                ? "Faça um pedido de engenharia; para ter também os assistentes do Spock, escolha um provedor em Modelos de IA."
                : "Para usar assistentes e pedidos com IA, escolha um provedor em Modelos de IA ou instale um agente (Claude Code, Cursor ou Codex)."
            : "O projeto está preparado. Faça um pedido de engenharia ou consulte a gestão.";
        return result;
    }

    private static BootAlternative Alternative(CapabilityRegistry registry, IntentCandidate candidate, IReadOnlyList<CapabilityStatus> statuses)
    {
        var capability = registry.Find(candidate.CapabilityId)!;
        var status = statuses.FirstOrDefault(s => s.Capability.Id == capability.Id);
        var reason = status is { Availability: not (CapabilityAvailability.Available or CapabilityAvailability.Partial) }
            ? status.Reason ?? BootPlanner.Describe(status.Availability)
            : capability.Description;
        return new BootAlternative { CapabilityId = capability.Id, Name = capability.Name, Reason = reason };
    }
}
