namespace Mariliz.Application.Pipeline;

/// <summary>
/// A guarda de transição, pura: lê o contrato que a tarefa carrega e o que foi registrado, e diz o que falta para o passo andar. Um passo só vai a
/// <c>done</c> se a saída exigida foi registrada (tipo e hash), se o critério do catálogo confere nos fatos dela e se as entradas dos passos
/// obrigatórios anteriores existem. Nada aqui lê disco, git nem relógio.
/// </summary>
public static class PipelineGuard
{
    /// <summary>De onde cada estado pode ir por <c>advance</c>. Dispensar e reabrir têm métodos próprios; <c>done</c>, <c>failed</c> e <c>skipped</c> só saem por reabertura.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> Moves = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [StepStates.Pending] = [StepStates.Running, StepStates.Done, StepStates.Blocked, StepStates.Failed],
        [StepStates.Running] = [StepStates.Done, StepStates.Blocked, StepStates.Failed],
        [StepStates.Blocked] = [StepStates.Running, StepStates.Done, StepStates.Failed],
        [StepStates.Failed] = [],
        [StepStates.Done] = [],
        [StepStates.Skipped] = [],
    };

    public static bool CanMove(string from, string to) => Moves.TryGetValue(from, out var allowed) && allowed.Contains(to, StringComparer.Ordinal);

    public static IReadOnlyList<PipelineArtifact> Live(PipelineTask task, string? kind = null) =>
        [.. task.Artifacts.Where(item => !item.Superseded && (kind is null || item.Kind == kind))];

    public static PipelineArtifact? LatestOf(PipelineTask task, string kind) => Live(task, kind).OrderBy(item => item.RegisteredAt).ThenBy(item => item.Id, StringComparer.Ordinal).LastOrDefault();

    public static PipelineStep Step(PipelineTask task, string stepId) => task.Steps.First(item => item.Id == stepId);

    /// <summary>O que impede o passo de começar: um passo obrigatório anterior que não terminou e uma entrada que ainda não existe.</summary>
    public static IReadOnlyList<Gap> StartGaps(PipelineTask task, PipelineStep step)
    {
        var gaps = new List<Gap>();
        foreach (var earlier in task.Steps.Where(item => item.Order < step.Order && item.Applicability == Applicability.Required && item.State != StepStates.Done))
            gaps.Add(new Gap("order", earlier.Id, $"O passo obrigatório '{earlier.Name}' ainda não terminou (está {earlier.State})."));

        foreach (var kind in step.Inputs)
        {
            // Só se cobra a entrada de quem é obrigatório: o passo opcional ou dispensado que a produziria não é pré-requisito de ninguém.
            var producer = task.Steps.FirstOrDefault(item => item.Output == kind);
            if (producer is { Applicability: not Applicability.Required }) continue;
            if (LatestOf(task, kind) is null)
                gaps.Add(new Gap("input", kind, $"Falta o artefato '{kind}', que o passo '{producer?.Name ?? kind}' entrega."));
        }
        return gaps;
    }

    /// <summary>O que impede o passo de terminar: o que impede começar, a saída não registrada e o critério que os fatos dela não cumprem.</summary>
    public static IReadOnlyList<Gap> CompleteGaps(PipelineTask task, PipelineStep step)
    {
        var gaps = new List<Gap>(StartGaps(task, step));
        var output = Live(task, step.Output).Where(item => item.StepId == step.Id).OrderBy(item => item.RegisteredAt).ThenBy(item => item.Id, StringComparer.Ordinal).LastOrDefault();
        if (output is null)
        {
            gaps.Add(new Gap("output", step.Output, $"A saída '{step.Output}' não foi registrada: registre o artefato (tipo e hash) antes de concluir o passo."));
            return gaps;
        }

        foreach (var check in PipelineCatalog.Find(step.Id)?.Checks ?? [])
        {
            var value = output.Facts.GetValueOrDefault(check.Fact);
            if (value is null || !check.Allowed.Contains(value, StringComparer.Ordinal))
                gaps.Add(new Gap("criterion", check.Fact, $"{check.Explanation} Valor registrado: {value ?? "nenhum"}."));
        }
        return gaps;
    }

    public static StepReadiness Readiness(PipelineTask task, PipelineStep step)
    {
        var feed = AgentTaskPolicy.FeedOfStep(step.Id);
        if (step.State is StepStates.Done or StepStates.Skipped) return new(step.Id, false, false, [], feed);
        if (step.State == StepStates.Failed) return new(step.Id, false, false, [new Gap("state", step.Id, "O passo falhou: reabra com um motivo para tentar de novo.")], feed);

        var start = StartGaps(task, step);
        var complete = CompleteGaps(task, step);
        return new(step.Id, step.State != StepStates.Running && start.Count == 0, complete.Count == 0, complete, feed);
    }

    public static string StatusOf(PipelineTask task)
    {
        var required = task.Steps.Where(step => step.Applicability == Applicability.Required).ToList();
        if (required.Any(step => step.State is StepStates.Blocked or StepStates.Failed)) return TaskStatuses.Blocked;
        return required.All(step => step.State == StepStates.Done) ? TaskStatuses.Done : TaskStatuses.Open;
    }

    public static string? CurrentStep(PipelineTask task) =>
        task.Steps.Where(step => step.Applicability == Applicability.Required && step.State != StepStates.Done).OrderBy(step => step.Order).FirstOrDefault()?.Id;

    public static PipelineTaskView ViewOf(PipelineTask task) => new(task, StatusOf(task), CurrentStep(task), [.. task.Steps.Select(step => Readiness(task, step))]);

    /// <summary>Os passos que dependem, direta ou indiretamente, da saída do passo reaberto e já tinham avançado: o que eles fizeram partiu de uma entrada que deixou de valer.</summary>
    public static IReadOnlyList<PipelineStep> Dependents(PipelineTask task, PipelineStep reopened)
    {
        var stale = new HashSet<string>(StringComparer.Ordinal) { reopened.Output };
        var result = new List<PipelineStep>();
        foreach (var step in task.Steps.Where(item => item.Order > reopened.Order).OrderBy(item => item.Order))
        {
            if (!step.Inputs.Any(stale.Contains)) continue;
            if (step.State is not (StepStates.Done or StepStates.Running)) continue;
            stale.Add(step.Output);
            result.Add(step);
        }
        return result;
    }
}
