using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Pipeline;

/// <summary>
/// Artefatos que ficam ligados à tarefa mas não são a saída de um dos 16 passos (<see cref="ArtifactKinds"/> é o vocabulário fechado, com um produtor por
/// tipo). O catálogo <c>pipeline.steps.v1</c> não tem passo de QA: estes tipos entram sem mexer nele, presos ao passo da implementação, e por isso
/// não destravam nem bloqueiam passo nenhum. Quando o catálogo ganhar o passo, estes tipos viram saída dele.
/// </summary>
public static class AuxiliaryArtifactKinds
{
    /// <summary>A passagem da implementação para o QA (<c>quality.handoff.v1</c>): o hash do conteúdo e a branch, nunca o texto.</summary>
    public const string QaHandoff = "qa_handoff";

    /// <summary>O relatório de uma execução do QA, ligado à tarefa por hash e pelo id da avaliação.</summary>
    public const string QaReport = "qa_report";

    /// <summary>A tarefa foi levada ao agente: hash da tarefa, da branch, da worktree e do pacote de contexto; nunca o texto do pedido.</summary>
    public const string AgentHandoff = "agent_handoff";

    /// <summary>O pull request foi mesclado pelo Spock, a pedido da pessoa: hash do commit do merge e o número do PR. Não altera nenhum dos 16 passos.</summary>
    public const string PrMerge = "pr_merge";

    /// <summary>A leitura de um anexo do ticket: o hash e o método, nunca o texto nem a imagem. A de imagem é interpretação de modelo, não fato verificado.</summary>
    public const string AttachmentInsight = "attachment_insight";

    public static readonly IReadOnlyList<string> All = [QaHandoff, QaReport, AgentHandoff, AttachmentInsight, PrMerge];
}

/// <param name="Registered">Falso quando o passo está dispensado para esta tarefa: nada foi gravado e <paramref name="Reason"/> diz por quê.</param>
/// <param name="Changed">Falso quando o mesmo artefato (mesmo hash e referência) já estava registrado: repetir não duplica.</param>
public sealed record AttachOutcome(bool Registered, bool Changed, string? ArtifactId, string? Reason, int? PullRequest);

/// <summary>
/// Liga à tarefa do ciclo uma referência (tipo, hash e onde achar) produzida fora dos 16 passos. Usa o mesmo registro e a mesma trava da
/// <see cref="PipelineService"/>, então conviver com ela é seguro. O conteúdo nunca entra; o que vem de fora passa pela mesma validação de
/// <see cref="PipelineInput"/> (sem segredo em referência nem fato).
/// </summary>
public sealed class PipelineAttachments(IPipelineStore store, IClock clock)
{
    /// <summary>O passo ao qual os artefatos auxiliares ficam presos: o que o QA valida é o que a implementação entregou. Reabri-lo os substitui.</summary>
    public const string AnchorStep = StepIds.Implementation;

    public AttachOutcome Attach(string projectId, string taskId, string kind, string hash, string reference, IReadOnlyDictionary<string, string> facts, string actor)
    {
        if (!AuxiliaryArtifactKinds.All.Contains(kind, StringComparer.Ordinal)) throw new EngineException(ProtocolErrorCodes.InvalidParams, $"Tipo de artefato auxiliar desconhecido: {kind}.");
        if (!PipelineIds.IsValid(taskId)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "'taskId' fora do formato esperado.");
        var cleanHash = PipelineInput.Hash(hash, "hash");
        var cleanRef = PipelineInput.Ref(reference, "ref");
        var cleanFacts = PipelineInput.Facts(facts);
        var who = PipelineInput.Actor(actor);

        return store.Locked(projectId, () =>
        {
            var task = store.Find(projectId, taskId) ?? throw new EngineException(PipelineErrors.NotFound, $"A tarefa '{taskId}' não existe neste projeto.");
            var step = PipelineGuard.Step(task, AnchorStep);
            if (step.Applicability == Applicability.Dismissed)
                return new AttachOutcome(false, false, null, $"O passo '{step.Name}' está dispensado para esta tarefa ({step.ApplicabilityReason}): não há mudança a validar.", task.PullRequest?.Number);

            var current = PipelineGuard.Live(task, kind).FirstOrDefault(item => item.StepId == step.Id);
            if (current is not null && current.Hash == cleanHash && current.Ref == cleanRef && current.Facts.OrderBy(f => f.Key, StringComparer.Ordinal).SequenceEqual(cleanFacts.OrderBy(f => f.Key, StringComparer.Ordinal)))
                return new AttachOutcome(true, false, current.Id, null, task.PullRequest?.Number);

            if (task.Artifacts.Count >= PipelineLimits.MaxArtifacts)
                throw new EngineException(PipelineErrors.TooMany, $"A tarefa já tem {PipelineLimits.MaxArtifacts} artefatos registrados.");

            var now = clock.UtcNow;
            var artifact = new PipelineArtifact($"a{task.Artifacts.Count + 1}", step.Id, kind, cleanHash, cleanRef, ArtifactBasis.Observed, kind,
                cleanFacts.OrderBy(fact => fact.Key, StringComparer.Ordinal).ToDictionary(fact => fact.Key, fact => fact.Value, StringComparer.Ordinal), now, who, false);
            var history = new PipelineTransition(now, who, "artifact", step.Id, null, kind, $"Artefato '{kind}' registrado (observed, {kind}); hash {cleanHash[..12]}.");
            var next = task with
            {
                Artifacts = [.. task.Artifacts.Select(item => item.StepId == step.Id && item.Kind == kind && !item.Superseded ? item with { Superseded = true } : item), artifact],
                History = [.. task.History, history],
                UpdatedAt = now
            };
            if (next.History.Count > PipelineLimits.MaxHistory) next = next with { History = [next.History[0], .. next.History.Skip(next.History.Count - PipelineLimits.MaxHistory + 1)] };
            store.Save(next);
            return new AttachOutcome(true, true, artifact.Id, null, task.PullRequest?.Number);
        });
    }
}
