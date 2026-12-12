namespace Mariliz.Application.Planning;

internal static class PlanPriority
{
    public static int Rank(string priority) => priority.Trim().ToLowerInvariant() switch
    {
        "highest" or "critical" or "blocker" or "urgent" or "p0" or "altíssima" or "altissima" or "crítica" or "critica" => 0,
        "high" or "major" or "p1" or "alta" => 1,
        "low" or "minor" or "p3" or "baixa" => 3,
        "lowest" or "trivial" or "p4" or "baixíssima" or "baixissima" => 4,
        _ => 2
    };
}

/// <summary>
/// Fases e paralelismo. As fases são as camadas do grafo de dependências (a camada de um item é uma a mais que a maior camada dos seus
/// pré-requisitos), agrupadas por área; não há lista fixa. Dentro de uma fase, só vai junto o que não tem aresta nenhuma entre si, tem arquivo
/// identificado, e cabe no limite; o resto vira sequência, por prioridade e chave. Sem worktree por tarefa nada anda junto.
/// </summary>
internal static class PlanScheduler
{
    public sealed record Result(IReadOnlyList<PlanPhase> Phases, PlanSchedule Schedule, IReadOnlyDictionary<string, PlanParallel> Parallel);

    public static Result Build(
        IReadOnlyList<ItemFacts> pending, PlanGraph graph, PlanIsolation isolation, int maxParallel, IReadOnlyDictionary<string, string> areas)
    {
        var byKey = pending.ToDictionary(item => item.Key, StringComparer.Ordinal);
        var layers = Layers(byKey, graph);
        var effective = isolation.Available ? maxParallel : 1;
        var phases = new List<PlanPhase>();
        var steps = new List<PlanStep>();
        var parallel = new Dictionary<string, PlanParallel>(StringComparer.Ordinal);

        foreach (var layer in layers.Values.Distinct().Order())
        {
            var inLayer = pending.Where(item => layers[item.Key] == layer)
                .OrderBy(item => PlanPriority.Rank(item.Item.Priority)).ThenBy(item => item.Key, StringComparer.Ordinal).ToList();
            phases.Add(Phase(layer, inLayer, graph, areas));
            foreach (var step in Steps(layer, inLayer, graph, isolation, maxParallel, effective, steps.Count))
            {
                steps.Add(step);
                foreach (var key in step.Items) parallel[key] = new PlanParallel(step.Mode == StepModes.Parallel, step.Reason);
            }
        }
        return new Result(phases, new PlanSchedule(maxParallel, isolation, steps), parallel);
    }

    private static Dictionary<string, int> Layers(IReadOnlyDictionary<string, ItemFacts> pending, PlanGraph graph)
    {
        var layers = new Dictionary<string, int>(StringComparer.Ordinal);
        int Of(string key)
        {
            if (layers.TryGetValue(key, out var known)) return known;
            var before = graph.Predecessors(key).Where(pending.ContainsKey).Select(Of).DefaultIfEmpty(0).Max();
            return layers[key] = before + 1;
        }
        foreach (var key in pending.Keys.Order(StringComparer.Ordinal)) Of(key);
        return layers;
    }

    private static PlanPhase Phase(int layer, IReadOnlyList<ItemFacts> items, PlanGraph graph, IReadOnlyDictionary<string, string> areas)
    {
        var groups = items.GroupBy(item => areas[item.Key], StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => new PlanPhaseGroup(group.Key, [.. group.Select(item => item.Key)])).ToList();
        var named = groups.Select(group => group.Area).Take(3).ToList();
        var title = $"Fase {layer} · {string.Join(", ", named)}" + (groups.Count > 3 ? $" e mais {groups.Count - 3}" : "");
        string reason;
        if (layer == 1)
            reason = "Itens que não dependem de nenhum outro item pendente da seleção.";
        else
        {
            var example = items.SelectMany(item => graph.Predecessors(item.Key).Where(pred => pred != item.Key).Select(pred => (item.Key, Pred: pred))).FirstOrDefault();
            reason = $"Cada item depende de pelo menos um item de uma fase anterior (por exemplo, {example.Key} depende de {example.Pred}).";
        }
        return new PlanPhase(layer, title, reason, [.. items.Select(item => item.Key)], groups);
    }

    private static IEnumerable<PlanStep> Steps(
        int layer, IReadOnlyList<ItemFacts> inLayer, PlanGraph graph, PlanIsolation isolation, int maxParallel, int effective, int already)
    {
        var remaining = inLayer.ToList();
        var index = already;
        while (remaining.Count > 0)
        {
            var first = remaining[0];
            var wave = new List<ItemFacts> { first };
            if (effective > 1 && first.HasFileSignal)
            {
                foreach (var candidate in remaining.Skip(1))
                {
                    if (wave.Count == effective) break;
                    if (candidate.HasFileSignal && wave.All(member => !graph.EdgesBetween(member.Key, candidate.Key).Any())) wave.Add(candidate);
                }
            }
            remaining.RemoveAll(wave.Contains);
            index++;
            yield return wave.Count > 1
                ? ParallelStep(index, layer, wave, maxParallel, isolation)
                : SequenceStep(index, layer, first, inLayer, graph, isolation, maxParallel, effective);
        }
    }

    private static PlanStep ParallelStep(int index, int layer, IReadOnlyList<ItemFacts> wave, int maxParallel, PlanIsolation isolation)
    {
        var checks = new List<string> { isolation.Reason };
        for (var i = 0; i < wave.Count; i++)
            for (var j = i + 1; j < wave.Count; j++)
                checks.Add($"{wave[i].Key} × {wave[j].Key}: nenhuma aresta no grafo (ligação, arquivo, módulo ou contrato em comum); arquivos identificados: {wave[i].AllFiles.Distinct().Count()} × {wave[j].AllFiles.Distinct().Count()}.");
        return new PlanStep(index, layer, StepModes.Parallel, [.. wave.Select(item => item.Key)],
            $"Podem andar juntas: sem ligação, arquivo, módulo nem contrato em comum, cada uma na própria worktree (limite de {maxParallel} simultâneas).",
            checks, []);
    }

    private static PlanStep SequenceStep(
        int index, int layer, ItemFacts item, IReadOnlyList<ItemFacts> inLayer, PlanGraph graph, PlanIsolation isolation, int maxParallel, int effective)
    {
        var partners = inLayer.Where(other => other.Key != item.Key && graph.EdgesBetween(item.Key, other.Key).Any()).ToList();
        var evidence = partners.SelectMany(other => graph.EdgesBetween(item.Key, other.Key)).SelectMany(edge => edge.Evidence).DistinctBy(entry => entry.Detail, StringComparer.Ordinal).Take(6).ToList();
        var checks = new List<string>();
        string reason;
        if (!isolation.Available)
            reason = $"Em sequência: {isolation.Reason}";
        else if (maxParallel == 1)
            reason = "Em sequência: o limite de simultâneas configurado é 1.";
        else if (!item.HasFileSignal)
            reason = "Em sequência: nenhum arquivo identificado (nem citado no texto, nem devolvido pelo índice); sem isso não há como provar que a tarefa não mexe no mesmo arquivo de outra.";
        else if (partners.Count > 0)
        {
            var conflict = partners.Where(other => graph.EdgesBetween(item.Key, other.Key).Any(edge => edge.Conflict)).Select(other => other.Key).ToList();
            reason = conflict.Count > 0
                ? $"Em sequência: conflita com {string.Join(", ", conflict)} (arquivo ou contrato em comum); conflitantes nunca andam juntas, a ordem é por prioridade e chave."
                : $"Em sequência: tem relação com {string.Join(", ", partners.Select(other => other.Key))} (ligação ou módulo em comum); por cautela não andam juntas, a ordem é por prioridade e chave.";
        }
        else if (inLayer.Count == 1)
            reason = "Em sequência: é a única tarefa desta fase.";
        else if (inLayer.Where(other => other.Key != item.Key && !other.HasFileSignal).Select(other => other.Key).ToList() is { Count: > 0 } unknown)
            reason = $"Em sequência: {string.Join(", ", unknown)} não tem(têm) arquivo identificado, então não há como provar que podem andar junto com esta.";
        else
        {
            reason = $"Em sequência: o limite de {effective} simultâneas já foi preenchido por outras tarefas da fase.";
            checks.Add("Nenhuma aresta com as outras tarefas da fase: só o limite a segurou.");
        }
        return new PlanStep(index, layer, StepModes.Sequence, [item.Key], reason, checks, evidence);
    }
}
