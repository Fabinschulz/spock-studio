using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Iteration;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Learning;

/// <summary>
/// O aprendizado governado. Uma lição nasce <c>proposed</c> (de uma rejeição, de uma tarefa ou da pessoa), é avaliada (impacto por regra e eval de
/// regressão existente), ganha uma versão e só então pode ser promovida, por uma pessoa e com a evidência de não regressão. Nada aqui altera instrução
/// global, política nem comportamento de agente por conta própria: promover conhecimento de projeto passa pelo registro de conhecimento (proposta e
/// aprovação de sempre); nas outras camadas a promoção registra a decisão, e aplicá-la é do fluxo do Harness.
/// O agente propõe e mais nada: avaliar, versionar, promover e rejeitar exigem a pessoa (ou o motor, nas duas primeiras), e nenhum destes métodos está
/// exposto como ferramenta MCP.
/// </summary>
public sealed class LessonService(
    WorkspaceAuthorizer workspace, ILessonStore store, IClock clock, IReadOnlyList<ILessonEvalRunner> runners, KnowledgeRegistryService? registry = null)
    : IIterationLessonSink
{
    // ------------------------------------------------------------------------------------------------------------------------------
    // Propor
    // ------------------------------------------------------------------------------------------------------------------------------

    public LessonOutcome Propose(LessonProposal proposal)
    {
        workspace.RequireRoot(proposal.ProjectId);
        var layer = LessonLayers.Find(proposal.Layer) ?? throw Invalid($"'layer' precisa ser um destes: {string.Join(", ", LessonLayers.All.Select(item => item.Id))}.");
        var actor = Actor(proposal.Actor);
        if (!LessonOriginKinds.All.Contains(proposal.OriginKind, StringComparer.Ordinal)) throw Invalid($"'origin' precisa ser um destes: {string.Join(", ", LessonOriginKinds.All)}.");
        if (proposal.TaskId is { } taskId && !PipelineIds.IsValid(taskId)) throw Invalid("'taskId' fora do formato esperado.");
        if (proposal.DecisionId is { } decisionId && !System.Text.RegularExpressions.Regex.IsMatch(decisionId, @"\Adec-[0-9a-f]{12}\z")) throw Invalid("'decisionId' fora do formato esperado.");
        if (proposal.OriginKind == LessonOriginKinds.Rejection && (proposal.TaskId is null || proposal.DecisionId is null)) throw Invalid("Uma lição de rejeição precisa de 'taskId' e 'decisionId'.");

        var content = new LessonContent(
            Text(proposal.Title, "title", LearningLimits.MaxTitle), Text(proposal.Problem, "problem", LearningLimits.MaxText), Text(proposal.Improvement, "improvement", LearningLimits.MaxText),
            Targets(proposal.Targets), Knowledge(layer, proposal.Knowledge));
        var origin = new LessonOrigin(proposal.OriginKind, proposal.TaskId, proposal.DecisionId, proposal.Iteration, Evidence(proposal.Evidence));
        var contentHash = Hashing.Sha256(JsonSerializer.Serialize(content, IntegrationJson.Options));
        var key = Hashing.Sha256($"{proposal.ProjectId}|{layer.Id}|{origin.TaskId}|{origin.DecisionId}|{contentHash}");
        var id = LessonIds.Prefix + key[..12];

        return store.Locked(proposal.ProjectId, () =>
        {
            var existing = store.Find(proposal.ProjectId, id);
            if (existing is not null) return new LessonOutcome(ViewOf(existing), false);
            var all = store.List(proposal.ProjectId);
            if (all.Count >= LearningLimits.MaxLessonsPerProject) throw new EngineException(LearningErrors.TooMany, $"O projeto guarda até {LearningLimits.MaxLessonsPerProject} lições.");
            if (actor == LessonActors.Agent && all.Count(item => item.CreatedBy == LessonActors.Agent && item.State is LessonStates.Proposed or LessonStates.Evaluated) >= LearningLimits.MaxPendingFromAgent)
                throw new EngineException(LearningErrors.TooMany, $"Já há {LearningLimits.MaxPendingFromAgent} lições propostas por agentes esperando a pessoa: peça a ela que decida algumas antes.");

            var now = clock.UtcNow;
            var lesson = new LessonRecord(LearningContract.Version, id, proposal.ProjectId, layer.Id, LessonStates.Proposed, actor, now, now, origin, content, contentHash, null, [], [], null, null,
                [new LessonEvent(now, actor, null, LessonStates.Proposed, $"Lição proposta na camada {layer.Id} ({origin.Kind}).")]);
            store.Save(lesson);
            return new LessonOutcome(ViewOf(lesson), true);
        });
    }

    /// <summary>A rejeição de uma iteração gera uma lição proposta na camada da tarefa: o menor alcance. Subir de camada é uma proposta à parte, da pessoa.</summary>
    public void OnDecisionClosed(string projectId, string taskId, DecisionRecord decision)
    {
        var improvement = decision.Guidance ?? decision.Expected ?? decision.Reason;
        Propose(new LessonProposal(projectId, LessonLayers.TaskMemory, $"Iteração {decision.Iteration}: {Clip(decision.Problem ?? decision.Reason, 90)}", decision.Problem ?? decision.Reason, improvement,
            [], null, LessonOriginKinds.Rejection, taskId, decision.Id, decision.Iteration, decision.Evidence, LessonActors.Engine));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Avaliar, versionar, promover, rejeitar
    // ------------------------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Calcula o impacto (por regra) e lê o eval da camada. A primeira leitura é a referência; as seguintes são o "depois" e se comparam com ela.
    /// Camada sem eval deixa a lição avaliada com <c>no_eval_available</c>, e ela não passa disso.
    /// </summary>
    public async Task<LessonView> EvaluateAsync(string projectId, string lessonId, string? actorName, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        var actor = Actor(actorName);
        if (actor == LessonActors.Agent) throw new EngineException(LearningErrors.PersonRequired, "Avaliar uma lição é da pessoa ou do motor: o agente só propõe.");
        var lesson = Require(projectId, lessonId);
        if (lesson.State is not (LessonStates.Proposed or LessonStates.Evaluated)) throw StateInvalid(lesson, "avaliar");
        var info = LessonLayers.Find(lesson.Layer)!;

        var now = clock.UtcNow;
        EvalReading? reading = null;
        string? unavailable = null;
        if (!info.EvalNotRequired)
        {
            var runner = info.EvalRunner is null ? null : runners.FirstOrDefault(item => item.Id == info.EvalRunner);
            if (runner is null)
                unavailable = info.EvalRunner is null ? "Nenhum eval cobre esta camada: a lição não pode ser promovida até existir um." : $"O eval '{info.EvalRunner}' não está ligado neste motor.";
            else
            {
                try { reading = await runner.ReadAsync(projectId, now, ct); }
                catch (EngineException ex) { unavailable = ex.Message; }
            }
        }

        return store.Locked(projectId, () =>
        {
            var current = Require(projectId, lessonId);
            if (current.State is not (LessonStates.Proposed or LessonStates.Evaluated)) throw StateInvalid(current, "avaliar");
            var baseline = current.Evidences.FirstOrDefault(item => item.Phase == EvalPhases.Baseline && item.Reading is not null);
            if (reading is not null && current.Evidences.LastOrDefault()?.Reading?.RunId == reading.RunId && current.Evidences.Last().Reading!.RunnerId == reading.RunnerId)
                return ViewOf(current); // A mesma execução já está registrada: repetir não duplica.

            var evidence = Evidence(current, info, reading, unavailable, baseline, now);
            var impact = ImpactOf(current, info);
            var next = current with
            {
                State = LessonStates.Evaluated, UpdatedAt = now, Impact = impact,
                Evidences = Bounded([.. current.Evidences, evidence]),
                History = Trim([.. current.History, new LessonEvent(now, actor, current.State, LessonStates.Evaluated, $"{evidence.Verdict}: {evidence.Note}")])
            };
            store.Save(next);
            return ViewOf(next);
        });
    }

    /// <summary>Registra a versão da lição: o hash do conteúdo ligado à evidência de não regressão. Sem essa evidência, não há versão.</summary>
    public LessonView Version(string projectId, string lessonId, string? actorName)
    {
        workspace.RequireRoot(projectId);
        var actor = Actor(actorName);
        if (actor == LessonActors.Agent) throw new EngineException(LearningErrors.PersonRequired, "Versionar uma lição é da pessoa ou do motor: o agente só propõe.");
        return store.Locked(projectId, () =>
        {
            var lesson = Require(projectId, lessonId);
            if (lesson.State == LessonStates.Versioned) return ViewOf(lesson);
            if (lesson.State != LessonStates.Evaluated) throw StateInvalid(lesson, "versionar");
            var info = LessonLayers.Find(lesson.Layer)!;
            var evidence = lesson.Evidences.Last();
            RequireProof(lesson, info, evidence);

            var now = clock.UtcNow;
            var version = new LessonVersion(lesson.Versions.Count + 1, lesson.ContentHash, evidence.Id, now, actor);
            var next = lesson with
            {
                State = LessonStates.Versioned, UpdatedAt = now, Versions = [.. lesson.Versions, version],
                History = Trim([.. lesson.History, new LessonEvent(now, actor, lesson.State, LessonStates.Versioned, $"Versão {version.Number} registrada com a evidência {evidence.Id} ({evidence.Verdict}).")])
            };
            store.Save(next);
            return ViewOf(next);
        });
    }

    /// <summary>
    /// Promove a lição. Exige a pessoa e a aprovação dela por escrito, a versão registrada e a evidência de não regressão. Conhecimento de projeto vai pelo registro
    /// de conhecimento (propor e aprovar); as outras camadas registram a decisão de adoção e não escrevem nada no projeto.
    /// </summary>
    public LessonView Promote(string projectId, string lessonId, string? actorName, string? approval)
    {
        workspace.RequireRoot(projectId);
        if (Actor(actorName) != LessonActors.Person)
            throw new EngineException(LearningErrors.PersonRequired, "Promover uma lição é decisão de uma pessoa: nem o agente nem o motor promovem, e a promoção não é uma ferramenta do agente.");
        var note = Text(approval, "approval", LearningLimits.MaxText);
        if (note.Length < LearningLimits.MinNote) throw Invalid($"'approval' precisa ter ao menos {LearningLimits.MinNote} caracteres: diga por que aprova.");

        return store.Locked(projectId, () =>
        {
            var lesson = Require(projectId, lessonId);
            if (lesson.State == LessonStates.Promoted) return ViewOf(lesson);
            if (lesson.State != LessonStates.Versioned) throw StateInvalid(lesson, "promover");
            var info = LessonLayers.Find(lesson.Layer)!;
            if (!info.Promotable) throw new EngineException(LearningErrors.NotPromotable, $"A camada {info.Id} não se promove: a lição fica com a tarefa. Proponha uma lição de outra camada se ela deve valer além dela.");
            var version = lesson.Versions.LastOrDefault() ?? throw new EngineException(LearningErrors.NotProven, "A lição não tem versão registrada.");
            var evidence = lesson.Evidences.FirstOrDefault(item => item.Id == version.EvidenceId) ?? throw new EngineException(LearningErrors.NotProven, "A versão não aponta para uma evidência existente.");
            RequireProof(lesson, info, evidence);
            if (version.ContentHash != lesson.ContentHash) throw new EngineException(LearningErrors.NotProven, "A versão registrada não é do conteúdo atual da lição.");

            var now = clock.UtcNow;
            string? targetRef = lesson.Promotion?.TargetRef;
            if (info.PromotionTarget == PromotionTargets.KnowledgeRegistry) targetRef = PromoteKnowledge(lesson, note, targetRef);
            else targetRef = $"{lesson.Id}@v{version.Number}";

            var next = lesson with
            {
                State = LessonStates.Promoted, UpdatedAt = now, Promotion = new LessonPromotion(now, LessonActors.Person, note, info.PromotionTarget, targetRef),
                History = Trim([.. lesson.History, new LessonEvent(now, LessonActors.Person, lesson.State, LessonStates.Promoted, $"Promovida para {info.PromotionTarget} ({targetRef}).")])
            };
            store.Save(next);
            return ViewOf(next);
        });
    }

    public LessonView Reject(string projectId, string lessonId, string? actorName, string? noteText)
    {
        workspace.RequireRoot(projectId);
        if (Actor(actorName) != LessonActors.Person) throw new EngineException(LearningErrors.PersonRequired, "Rejeitar uma lição é decisão de uma pessoa.");
        var note = Text(noteText, "note", LearningLimits.MaxText);
        if (note.Length < LearningLimits.MinNote) throw Invalid($"'note' precisa ter ao menos {LearningLimits.MinNote} caracteres: diga por que rejeita.");
        return store.Locked(projectId, () =>
        {
            var lesson = Require(projectId, lessonId);
            if (lesson.State == LessonStates.Rejected) return ViewOf(lesson);
            if (lesson.State is LessonStates.Promoted) throw StateInvalid(lesson, "rejeitar");
            var now = clock.UtcNow;
            var next = lesson with
            {
                State = LessonStates.Rejected, UpdatedAt = now, RejectionNote = note,
                History = Trim([.. lesson.History, new LessonEvent(now, LessonActors.Person, lesson.State, LessonStates.Rejected, note)])
            };
            store.Save(next);
            return ViewOf(next);
        });
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Ler
    // ------------------------------------------------------------------------------------------------------------------------------

    public LessonView Get(string projectId, string lessonId)
    {
        workspace.RequireRoot(projectId);
        return store.Locked(projectId, () => ViewOf(Require(projectId, lessonId)));
    }

    public IReadOnlyList<LessonSummary> List(string projectId, string? state, string? layer, string? taskId)
    {
        workspace.RequireRoot(projectId);
        if (state is not null && !LessonStates.All.Contains(state, StringComparer.Ordinal)) throw Invalid($"'state' precisa ser um destes: {string.Join(", ", LessonStates.All)}.");
        if (layer is not null && LessonLayers.Find(layer) is null) throw Invalid($"'layer' precisa ser um destes: {string.Join(", ", LessonLayers.All.Select(item => item.Id))}.");
        if (taskId is not null && !PipelineIds.IsValid(taskId)) throw Invalid("'taskId' fora do formato esperado.");
        return store.Locked(projectId, () => (IReadOnlyList<LessonSummary>)[.. store.List(projectId)
            .Where(item => (state is null || item.State == state) && (layer is null || item.Layer == layer) && (taskId is null || item.Origin.TaskId == taskId))
            .Select(item => { var view = ViewOf(item); return new LessonSummary(item.Id, item.Layer, item.State, item.Content.Title, item.Origin.TaskId, view.Verdict, item.Versions.Count, view.Eligible, item.UpdatedAt); })]);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Regras
    // ------------------------------------------------------------------------------------------------------------------------------

    private static EvalEvidence Evidence(LessonRecord lesson, LayerInfo info, EvalReading? reading, string? unavailable, EvalEvidence? baseline, DateTimeOffset now)
    {
        var id = $"e{lesson.Evidences.Count + 1}";
        if (info.EvalNotRequired)
            return new EvalEvidence(id, EvalPhases.Baseline, now, EvalVerdicts.NotApplicable, LearningContract.EvalMethod, null, null, [], "Camada da tarefa: não muda nada fora dela, então não há eval de regressão a rodar.");
        if (reading is null)
            return new EvalEvidence(id, EvalPhases.Baseline, now, EvalVerdicts.NoEvalAvailable, LearningContract.EvalMethod, null, null, [], unavailable ?? "Nenhum eval disponível.");
        if (baseline?.Reading is null)
            return new EvalEvidence(id, EvalPhases.Baseline, now, EvalVerdicts.BaselineRecorded, LearningContract.EvalMethod, reading, null, [], "Primeira leitura registrada como referência: falta uma leitura depois da mudança para provar não regressão.");

        var (verdict, comparisons, note) = LessonEvaluator.Compare(baseline.Reading, reading);
        return new EvalEvidence(id, EvalPhases.After, now, verdict, LearningContract.EvalMethod, reading, baseline.Id, comparisons, note);
    }

    private static LessonImpact ImpactOf(LessonRecord lesson, LayerInfo info)
    {
        var artifacts = lesson.Content.Targets.Select(item => $"{item.Kind}:{item.Ref}").Concat(lesson.Content.Knowledge?.Anchors.Select(anchor => $"anchor:{anchor}") ?? []).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var note = info.Scope switch
        {
            "task" => "Só esta tarefa lê a lição. Nada fora dela muda.",
            "project" => "Vira conhecimento do projeto: entra no contexto de tarefas futuras depois de promovida e aprovada no registro.",
            "agent" => "Muda como um agente trabalha neste projeto. Nenhum arquivo muda ao promover: aplicar é pelo fluxo de plano e aplicação do Harness.",
            "configuration" => "Muda a configuração do projeto ou do Harness. Nenhum arquivo muda ao promover: aplicar é pelo fluxo de plano e aplicação.",
            _ => "Política do Harness: alcança todos os agentes do projeto. Nenhum arquivo muda ao promover: aplicar é pelo fluxo de plano e aplicação do Harness."
        };
        return new LessonImpact(info.Id, info.Scope, artifacts, info.AffectsAllAgents, info.Scope is "agent" or "configuration" or "harness", note);
    }

    private static void RequireProof(LessonRecord lesson, LayerInfo info, EvalEvidence evidence)
    {
        if (info.EvalNotRequired && evidence.Verdict == EvalVerdicts.NotApplicable) return;
        switch (evidence.Verdict)
        {
            case EvalVerdicts.NoRegression: return;
            case EvalVerdicts.NoEvalAvailable:
                throw new EngineException(LearningErrors.NoEval, $"Sem eval de regressão a lição não avança: {evidence.Note}");
            case EvalVerdicts.Regressed:
                throw new EngineException(LearningErrors.Regression, $"O eval mostrou regressão: {evidence.Note}");
            default:
                throw new EngineException(LearningErrors.NotProven, $"A evidência ainda não prova não regressão ({evidence.Verdict}): {evidence.Note}");
        }
    }

    private string PromoteKnowledge(LessonRecord lesson, string note, string? pending)
    {
        if (registry is null) throw new EngineException(LearningErrors.Unavailable, "Este motor não tem o registro de conhecimento ligado: promover conhecimento do projeto passa por ele.");
        var payload = lesson.Content.Knowledge ?? throw new EngineException(LearningErrors.NotProven, "A lição de memória do projeto não traz o conhecimento a registrar.");
        var entryId = pending;
        if (entryId is null)
        {
            var origin = new KnowledgeOrigin("lesson", null, lesson.CreatedBy == LessonActors.Agent ? "agent" : null);
            entryId = registry.Propose(lesson.ProjectId, payload.Kind, lesson.Content.Title, payload.Text, payload.Anchors, origin).Id;
            // O candidato é gravado antes da aprovação: se a aprovação falhar (conflito, âncora que sumiu), repetir a promoção retoma dele, sem propor outro.
            store.Save(lesson with { Promotion = new LessonPromotion(clock.UtcNow, LessonActors.Person, note, PromotionTargets.KnowledgeRegistry, entryId) });
        }

        var current = registry.Get(lesson.ProjectId, entryId).Entry;
        if (current.State == KnowledgeStates.Candidate) registry.Approve(lesson.ProjectId, entryId, null, null, Clip(note, KnowledgeRegistryService.MaxNote));
        return entryId;
    }

    private LessonView ViewOf(LessonRecord lesson)
    {
        var info = LessonLayers.Find(lesson.Layer)!;
        var latest = lesson.Evidences.LastOrDefault();
        var blocker = BlockerOf(lesson, info, latest);
        return new LessonView(lesson, info, latest?.Verdict, blocker is null && lesson.State == LessonStates.Versioned, blocker);
    }

    // O que impede promover agora, em uma frase; nulo quando nada impede (a promoção ainda exige a pessoa).
    private static string? BlockerOf(LessonRecord lesson, LayerInfo info, EvalEvidence? latest)
    {
        if (lesson.State == LessonStates.Promoted) return "Já foi promovida.";
        if (lesson.State == LessonStates.Rejected) return "Foi rejeitada.";
        if (!info.Promotable) return "A camada da tarefa não se promove: a lição fica com a tarefa.";
        if (latest is null) return "Ainda não foi avaliada: falta o eval de regressão.";
        if (latest.Verdict == EvalVerdicts.NoEvalAvailable) return $"Sem eval de regressão: {latest.Note}";
        if (latest.Verdict == EvalVerdicts.Regressed) return $"O eval mostrou regressão: {latest.Note}";
        if (latest.Verdict != EvalVerdicts.NoRegression) return $"Falta a leitura depois da mudança ({latest.Verdict}): {latest.Note}";
        return lesson.State == LessonStates.Versioned ? null : "Falta registrar a versão.";
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Validação
    // ------------------------------------------------------------------------------------------------------------------------------

    private LessonRecord Require(string projectId, string lessonId)
    {
        if (!LessonIds.IsValid(lessonId)) throw Invalid("'lessonId' fora do formato esperado.");
        return store.Find(projectId, lessonId) ?? throw new EngineException(LearningErrors.NotFound, $"A lição '{lessonId}' não existe neste projeto.");
    }

    private static string Actor(string? value) =>
        string.IsNullOrWhiteSpace(value) ? LessonActors.Person
            : LessonActors.All.Contains(value, StringComparer.Ordinal) ? value
            : throw Invalid($"'actor' precisa ser um destes: {string.Join(", ", LessonActors.All)}.");

    private static string Text(string? value, string field, int max)
    {
        var text = System.Text.RegularExpressions.Regex.Replace(value ?? "", @"\s+", " ").Trim();
        if (text.Length == 0 || text.Length > max || text.Any(char.IsControl)) throw Invalid($"'{field}' precisa ser um texto de 1 a {max} caracteres.");
        if (SecretScanner.ContainsSecret(text)) throw Invalid($"'{field}' parece conter um segredo: lições não levam credencial.");
        return text;
    }

    private static IReadOnlyList<LessonTarget> Targets(IReadOnlyList<LessonTarget> targets)
    {
        if (targets.Count > LearningLimits.MaxTargets) throw Invalid($"'targets' passa de {LearningLimits.MaxTargets} itens.");
        return [.. targets.Select(item =>
        {
            if (!LessonTargetKinds.All.Contains(item.Kind, StringComparer.Ordinal)) throw Invalid($"'targets.kind' precisa ser um destes: {string.Join(", ", LessonTargetKinds.All)}.");
            return new LessonTarget(item.Kind, RelativeRef(item.Ref, "targets.ref"));
        }).DistinctBy(item => (item.Kind, item.Ref))];
    }

    private static IReadOnlyList<DivergenceRef> Evidence(IReadOnlyList<DivergenceRef> items)
    {
        if (items.Count > IterationLimits.MaxEvidence) throw Invalid($"'evidence' passa de {IterationLimits.MaxEvidence} itens.");
        return [.. items.Select(item =>
        {
            if (!DivergenceRefKinds.All.Contains(item.Kind, StringComparer.Ordinal)) throw Invalid($"'evidence.kind' precisa ser um destes: {string.Join(", ", DivergenceRefKinds.All)}.");
            return new DivergenceRef(item.Kind, RelativeRef(item.Ref, "evidence.ref"), PipelineInput.OptionalReason(item.Note, "evidence.note") ?? "");
        }).DistinctBy(item => (item.Kind, item.Ref))];
    }

    // Referência relativa: a lição vai para o disco e para a tela, e um caminho absoluto revelaria a máquina de quem a escreveu.
    private static string RelativeRef(string? value, string field)
    {
        var reference = PipelineInput.Ref(value, field);
        if (reference.StartsWith('/') || (reference.Length > 1 && reference[1] == ':')) throw Invalid($"'{field}' não leva caminho absoluto.");
        return reference;
    }

    private static KnowledgePayload? Knowledge(LayerInfo layer, KnowledgePayload? payload)
    {
        if (layer.Id != LessonLayers.ProjectMemory)
        {
            if (payload is not null) throw Invalid("'knowledge' só se informa na camada project_memory.");
            return null;
        }
        if (payload is null) throw Invalid("A camada project_memory precisa de 'knowledge' (tipo, texto e âncoras).");
        if (!KnowledgeKinds.All.Contains(payload.Kind, StringComparer.Ordinal)) throw Invalid($"'knowledge.kind' precisa ser um destes: {string.Join(", ", KnowledgeKinds.All)}.");
        if (payload.Anchors.Count is 0 or > KnowledgeRegistryService.MaxAnchors) throw Invalid($"'knowledge.anchors' precisa de 1 a {KnowledgeRegistryService.MaxAnchors} caminhos.");
        return new KnowledgePayload(payload.Kind, Text(payload.Text, "knowledge.text", KnowledgeRegistryService.MaxText), [.. payload.Anchors.Select(anchor => RelativeRef(anchor, "knowledge.anchors"))]);
    }

    private static IReadOnlyList<EvalEvidence> Bounded(IReadOnlyList<EvalEvidence> evidences) =>
        evidences.Count <= LearningLimits.MaxEvidences ? evidences : [evidences[0], .. evidences.Skip(evidences.Count - LearningLimits.MaxEvidences + 1)];

    private static IReadOnlyList<LessonEvent> Trim(IReadOnlyList<LessonEvent> history) =>
        history.Count <= LearningLimits.MaxHistory ? history : [history[0], .. history.Skip(history.Count - LearningLimits.MaxHistory + 1)];

    private static EngineException StateInvalid(LessonRecord lesson, string action) =>
        new(LearningErrors.StateInvalid, $"A lição está {lesson.State}: não dá para {action} agora.");

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    private static EngineException Invalid(string message) => new(ProtocolErrorCodes.InvalidParams, message);
}
