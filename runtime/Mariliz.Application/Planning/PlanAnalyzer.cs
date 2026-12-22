namespace Mariliz.Application.Planning;

/// <summary>
/// O cálculo do plano: grafo de dependências com a evidência de cada aresta, ciclos, classificação, fases, paralelismo, riscos e estimativa.
/// É função pura da entrada e dos sinais de código: não lê disco, não chama modelo e não olha o relógio, então o mesmo par dá o mesmo conteúdo
/// (e o mesmo hash). O que o tracker declara é fato; o que sai de busca no índice, de módulo em comum ou de palavra no texto é palpite e vem
/// marcado como <see cref="EvidenceBasis.Inferred"/>.
/// </summary>
public static class PlanAnalyzer
{
    private const int MaxEvidence = 8;
    private const int MaxModuleDepth = 3;
    private const string RootModule = "(raiz)";

    public static PlanContent Analyze(PlanInput input, PlanCodeSignals signals, string inputHash)
    {
        var items = input.Items.OrderBy(item => item.Key, StringComparer.Ordinal).ToList();
        var selection = items.Select(item => item.Key).ToHashSet(StringComparer.Ordinal);
        var facts = items.Select(item => Facts(item, signals.ByItem.GetValueOrDefault(item.Key) ?? ItemCodeSignals.Empty)).ToDictionary(fact => fact.Key, StringComparer.Ordinal);
        var done = items.Where(item => item.StatusCategory == StatusCategories.Done).Select(item => item.Key).ToHashSet(StringComparer.Ordinal);

        var graph = new PlanGraph(selection);
        AddDeclared(items, selection, graph);
        AddText(items, selection, graph);
        AddCode([.. facts.Values.OrderBy(fact => fact.Key, StringComparer.Ordinal)], graph);

        var cycles = graph.Cycles();
        var cycleMembers = cycles.SelectMany(cycle => cycle).ToHashSet(StringComparer.Ordinal);
        var blockers = Blockers(items, graph, done, cycleMembers, cycles);

        var pending = facts.Values.Where(fact => !done.Contains(fact.Key) && !blockers.ContainsKey(fact.Key)).OrderBy(fact => fact.Key, StringComparer.Ordinal).ToList();
        var areas = facts.Values.ToDictionary(fact => fact.Key, Area, StringComparer.Ordinal);
        var maxParallel = Math.Clamp(input.Options.MaxParallel, 1, PlanLimits.MaxParallel);
        var schedule = PlanScheduler.Build(pending, graph, signals.Isolation, maxParallel, areas);

        var planItems = items.Select(item => BuildItem(item, facts[item.Key], graph, blockers, done, schedule, areas[item.Key], input.Options.History, selection)).ToList();
        var itemEstimates = planItems.Where(item => !done.Contains(item.Key)).Select(item => item.Estimate).ToList();
        var planRisks = cycles.Select(cycle => CycleRisk(cycle, graph)).ToList();

        return new PlanContent(
            inputHash,
            [.. selection.Order(StringComparer.Ordinal)],
            planItems,
            graph.Edges(),
            [.. cycles.Select(cycle => CycleOf(cycle, graph))],
            schedule.Phases,
            [.. blockers.Keys.Order(StringComparer.Ordinal)],
            [.. done.Order(StringComparer.Ordinal)],
            schedule.Schedule,
            planRisks,
            PlanEstimates.Total(itemEstimates),
            new PlanCodeInfo(signals.IndexAvailable, signals.Limitations),
            Limitations(signals, planItems, facts));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Fatos de cada item
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static ItemFacts Facts(PlanItemInput item, ItemCodeSignals code)
    {
        var files = code.Cited.Where(path => !path.EndsWith('/')).ToList();
        var directories = code.Cited.Where(path => path.EndsWith('/')).ToList();
        var modules = files.Concat(code.Probable).Select(ModuleOfFile).Concat(directories.Select(ModuleOfDirectory))
            .Where(module => module != RootModule).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var components = item.Components.Select(component => component.Trim()).Where(component => component.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var text = PlanningText.Combined(item);
        return new ItemFacts(item, files, directories, code.CitedMissing, [.. code.Probable.Order(StringComparer.Ordinal)], [.. code.Impacted.Order(StringComparer.Ordinal)], modules, components,
            PlanningText.Migration(text), PlanningText.Contract(text), code.Impact);
    }

    private static string ModuleOfFile(string path)
    {
        var parts = path.Split('/');
        return parts.Length == 1 ? RootModule : string.Join('/', parts[..^1].Take(MaxModuleDepth));
    }

    private static string ModuleOfDirectory(string path)
    {
        var parts = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? RootModule : string.Join('/', parts.Take(MaxModuleDepth));
    }

    // A área é o componente declarado; sem ele, o módulo que mais aparece nos arquivos citados e, depois, nos prováveis.
    private static string Area(ItemFacts fact)
    {
        if (fact.Components.Count > 0) return fact.Components[0];
        var cited = fact.CitedFiles.Select(ModuleOfFile).Concat(fact.CitedDirectories.Select(ModuleOfDirectory)).Where(module => module != RootModule).ToList();
        var source = cited.Count > 0 ? cited : [.. fact.Probable.Select(ModuleOfFile).Where(module => module != RootModule)];
        return source.Count == 0
            ? "geral"
            : source.GroupBy(module => module, StringComparer.Ordinal).OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal).First().Key;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Arestas
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static void AddDeclared(IReadOnlyList<PlanItemInput> items, IReadOnlySet<string> selection, PlanGraph graph)
    {
        foreach (var item in items)
        {
            foreach (var link in item.Links)
            {
                var other = link.Key;
                var inside = selection.Contains(other);
                if (link.Type is PlanLinkKinds.Blocks or PlanLinkKinds.Depends)
                {
                    // blocks: o sujeito bloqueia o outro. depends: o sujeito depende do outro. outward: o sujeito é este item.
                    var thisIsPredecessor = (link.Type == PlanLinkKinds.Blocks) == (link.Direction == PlanLinkKinds.Outward);
                    var (pred, succ) = thisIsPredecessor ? (item.Key, other) : (other, item.Key);
                    if (inside)
                        graph.AddOrdered(pred, succ, EdgeKinds.Dependency,
                            new PlanEvidence(EvidenceKinds.TrackerLink, EvidenceBasis.Declared, $"{succ} depende de {pred} (ligação no tracker)."));
                    else if (!thisIsPredecessor)
                        graph.AddOutside(item.Key, new OutsidePrerequisite(other, link.Status ?? "", link.StatusCategory, link.Type));
                }
                else if (inside)
                {
                    var detail = link.Type == PlanLinkKinds.Duplicates
                        ? $"{item.Key} e {other} estão ligadas como duplicata no tracker: provavelmente é o mesmo trabalho."
                        : $"{item.Key} e {other} estão relacionadas no tracker.";
                    graph.AddUnordered(item.Key, other, EdgeKinds.Related, false, new PlanEvidence(EvidenceKinds.TrackerLink, EvidenceBasis.Declared, detail));
                }
            }

            if (item.ParentKey is { } parent && selection.Contains(parent))
                graph.AddOrdered(item.Key, parent, EdgeKinds.Parent, ParentEvidence(item.Key, parent));
            foreach (var sub in item.Subtasks.Where(selection.Contains))
                graph.AddOrdered(sub, item.Key, EdgeKinds.Parent, ParentEvidence(sub, item.Key));
        }
    }

    private static PlanEvidence ParentEvidence(string sub, string parent) =>
        new(EvidenceKinds.Parent, EvidenceBasis.Declared, $"{sub} é subtarefa de {parent}: a subtarefa vem antes do pai (no tracker).");

    private static void AddText(IReadOnlyList<PlanItemInput> items, IReadOnlySet<string> selection, PlanGraph graph)
    {
        foreach (var item in items)
        {
            foreach (var mention in PlanningText.Mentions(item, selection))
            {
                if (mention.Dependency)
                    graph.AddOrdered(mention.Key, item.Key, EdgeKinds.Dependency,
                        new PlanEvidence(EvidenceKinds.TextMention, EvidenceBasis.Inferred, $"{item.Key} diz depender de {mention.Key}: “{mention.Snippet}”."));
                else
                    graph.AddUnordered(item.Key, mention.Key, EdgeKinds.Related, false,
                        new PlanEvidence(EvidenceKinds.TextMention, EvidenceBasis.Inferred, $"{item.Key} menciona {mention.Key}: “{mention.Snippet}”."));
            }
        }
    }

    private static void AddCode(IReadOnlyList<ItemFacts> facts, PlanGraph graph)
    {
        for (var i = 0; i < facts.Count; i++)
        {
            for (var j = i + 1; j < facts.Count; j++)
            {
                var (a, b) = (facts[i], facts[j]);
                SharedFiles(a, b, graph);
                SharedContract(a, b, a.Migration, b.Migration, "migração", graph);
                SharedContract(a, b, a.Contract, b.Contract, "contrato público", graph);
                if (graph.HasUnordered(a.Key, b.Key, EdgeKinds.SharedFile)) continue;
                ImpactedOverlap(a, b, graph);
                SharedModules(a, b, graph);
            }
        }
    }

    private static void SharedFiles(ItemFacts a, ItemFacts b, PlanGraph graph)
    {
        var observed = a.CitedFiles.Intersect(b.CitedFiles, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (observed.Count > 0)
            graph.AddUnordered(a.Key, b.Key, EdgeKinds.SharedFile, true,
                new PlanEvidence(EvidenceKinds.CitedFile, EvidenceBasis.Observed, $"{a.Key} e {b.Key} citam {Listed(observed)}, que existe no projeto."));
        var inferred = a.AllFiles.Intersect(b.AllFiles, StringComparer.Ordinal).Except(observed, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (inferred.Count > 0)
            graph.AddUnordered(a.Key, b.Key, EdgeKinds.SharedFile, true,
                new PlanEvidence(EvidenceKinds.IndexFile, EvidenceBasis.Inferred,
                    $"A busca no índice aponta {Listed(inferred)} para {a.Key} e para {b.Key} (palpite: o arquivo pode ser o mesmo trabalho ou só o mesmo assunto)."));
    }

    private static void SharedContract(ItemFacts a, ItemFacts b, KeywordHit? left, KeywordHit? right, string subject, PlanGraph graph)
    {
        if (left is null || right is null) return;
        graph.AddUnordered(a.Key, b.Key, EdgeKinds.SharedContract, true,
            new PlanEvidence(EvidenceKinds.SharedContract, EvidenceBasis.Inferred,
                $"{a.Key} (“{left.Snippet}”) e {b.Key} (“{right.Snippet}”) falam de {subject}: duas mudanças desse tipo juntas pedem ordem (palpite pelas palavras do texto)."));
    }

    private static void ImpactedOverlap(ItemFacts a, ItemFacts b, PlanGraph graph)
    {
        var shared = a.Impacted.Intersect(b.Impacted.Concat(b.AllFiles), StringComparer.Ordinal)
            .Concat(b.Impacted.Intersect(a.AllFiles, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (shared.Count == 0) return;
        graph.AddUnordered(a.Key, b.Key, EdgeKinds.Related, false,
            new PlanEvidence(EvidenceKinds.ImpactedFile, EvidenceBasis.Inferred,
                $"{a.Key} e {b.Key} chegam a {Reached(a, b, shared)} pelo mapa de dependências do índice (palpite: o mapa não vê o que o código liga por reflexão, configuração ou nome montado em texto)."));
    }

    // Cada arquivo diz de onde cada tarefa chega a ele, porque um dependente direto e um a dois saltos não pesam igual como motivo de ordem.
    private static string Reached(ItemFacts a, ItemFacts b, IReadOnlyList<string> files)
    {
        var shown = files.Take(3).Select(path => $"{path} ({Route(a, path)} em {a.Key}, {Route(b, path)} em {b.Key})");
        return string.Join(", ", shown) + (files.Count > 3 ? $" e mais {files.Count - 3}" : "");
    }

    private static string Route(ItemFacts fact, string path)
    {
        if (fact.AllFiles.Contains(path, StringComparer.Ordinal)) return "arquivo da tarefa";
        var found = fact.Impact?.Reach.Dependents.FirstOrDefault(file => file.Path == path);
        return found is null ? "alcançado pelo mapa" : found.Distance == 1 ? "a 1 salto" : $"a {found.Distance} saltos";
    }

    private static void SharedModules(ItemFacts a, ItemFacts b, PlanGraph graph)
    {
        var components = a.Components.Intersect(b.Components, StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (components.Count > 0)
            graph.AddUnordered(a.Key, b.Key, EdgeKinds.SharedModule, false,
                new PlanEvidence(EvidenceKinds.SharedComponent, EvidenceBasis.Declared, $"{a.Key} e {b.Key} são do mesmo componente no tracker: {Listed(components)}."));

        var shared = new List<string>();
        foreach (var left in a.Modules)
            foreach (var right in b.Modules)
                if (left == right || right.StartsWith(left + "/", StringComparison.Ordinal)) shared.Add(left);
                else if (left.StartsWith(right + "/", StringComparison.Ordinal)) shared.Add(right);
        shared = [.. shared.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        if (shared.Count > 0)
            graph.AddUnordered(a.Key, b.Key, EdgeKinds.SharedModule, false,
                new PlanEvidence(EvidenceKinds.SharedModule, EvidenceBasis.Inferred, $"{a.Key} e {b.Key} tocam o mesmo módulo: {Listed(shared)} (módulo = as primeiras pastas do caminho; palpite)."));
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Bloqueios
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static Dictionary<string, List<PlanBlocker>> Blockers(
        IReadOnlyList<PlanItemInput> items, PlanGraph graph, IReadOnlySet<string> done,
        IReadOnlySet<string> cycleMembers, IReadOnlyList<IReadOnlyList<string>> cycles)
    {
        var blockers = new Dictionary<string, List<PlanBlocker>>(StringComparer.Ordinal);
        void Add(string key, PlanBlocker blocker)
        {
            if (!blockers.TryGetValue(key, out var list)) blockers[key] = list = [];
            list.Add(blocker);
        }

        foreach (var item in items.Where(item => !done.Contains(item.Key)))
        {
            foreach (var outside in graph.Outside.GetValueOrDefault(item.Key) ?? [])
            {
                var category = PlanningText.StatusCategory(outside.Category, outside.Status);
                if (category == StatusCategories.Done) continue;
                var state = category == StatusCategories.Unknown ? "sem status informado" : $"aberta ({(outside.Status.Length > 0 ? outside.Status : category)})";
                Add(item.Key, new PlanBlocker(BlockerKinds.OpenDependencyOutside,
                    $"Depende de {outside.Key}, que está fora da seleção e {state}.",
                    [new PlanEvidence(EvidenceKinds.OutsideSelection, EvidenceBasis.Declared, $"{item.Key} depende de {outside.Key} (ligação no tracker), que não está na seleção e não consta como concluída.")]));
            }
            if (!PlanningText.HasDescription(item))
                Add(item.Key, new PlanBlocker(BlockerKinds.MissingInformation, "Sem descrição: não há do que planejar.",
                    [new PlanEvidence(EvidenceKinds.MissingInfo, EvidenceBasis.Observed, $"{item.Key} chegou com descrição vazia ou de menos de 20 caracteres.")]));
            if (!PlanningText.HasCriteria(item))
                Add(item.Key, new PlanBlocker(BlockerKinds.NoCriteria, "Sem critérios de aceite mínimos: sem eles não dá para dizer quando a tarefa está pronta.",
                    [new PlanEvidence(EvidenceKinds.MissingInfo, EvidenceBasis.Observed, $"{item.Key} não traz critérios de aceite (lista informada, seção \"Critérios de aceite\", Dado/Quando/Então ou checklist).")]));
            if (cycleMembers.Contains(item.Key))
            {
                var cycle = cycles.First(members => members.Contains(item.Key));
                Add(item.Key, new PlanBlocker(BlockerKinds.Cycle, $"Está num ciclo de dependências ({string.Join(" → ", cycle)} → {cycle[0]}): não há ordem possível.",
                    [new PlanEvidence(EvidenceKinds.Cycle, EvidenceBasis.Observed, $"As dependências entre {string.Join(", ", cycle)} se fecham num círculo.")]));
            }
        }

        // Quem depende de uma tarefa bloqueada não pode começar antes dela: o bloqueio se propaga até estabilizar.
        bool changed;
        do
        {
            changed = false;
            foreach (var item in items.Where(item => !done.Contains(item.Key)))
            {
                foreach (var pred in graph.Predecessors(item.Key).Where(pred => blockers.ContainsKey(pred) && !done.Contains(pred)).Order(StringComparer.Ordinal))
                {
                    if (blockers.GetValueOrDefault(item.Key)?.Any(existing => existing.Kind == BlockerKinds.DependencyBlocked && existing.Reason.Contains(pred, StringComparison.Ordinal)) is true) continue;
                    Add(item.Key, new PlanBlocker(BlockerKinds.DependencyBlocked, $"Depende de {pred}, que está bloqueada.",
                        [new PlanEvidence(EvidenceKinds.OutsideSelection, EvidenceBasis.Declared, $"{item.Key} depende de {pred}, e {pred} não pode começar ({blockers[pred][0].Reason}).")]));
                    changed = true;
                }
            }
        } while (changed);
        return blockers;
    }

    private static PlanCycle CycleOf(IReadOnlyList<string> keys, PlanGraph graph)
    {
        var inside = keys.ToHashSet(StringComparer.Ordinal);
        var evidence = graph.Edges().Where(edge => edge.Ordered && inside.Contains(edge.From) && inside.Contains(edge.To))
            .Select(edge => new PlanEvidence(EvidenceKinds.Cycle, edge.Evidence.Count > 0 ? edge.Evidence[0].Basis : EvidenceBasis.Observed,
                $"{edge.From} antes de {edge.To}: {(edge.Evidence.Count > 0 ? edge.Evidence[0].Detail : "")}".Trim())).ToList();
        return new PlanCycle(keys, evidence);
    }

    private static PlanRisk CycleRisk(IReadOnlyList<string> keys, PlanGraph graph) =>
        new(RiskKinds.Cycle, RiskLevels.High, $"As tarefas {string.Join(", ", keys)} dependem umas das outras em círculo; o plano não pode ser aprovado enquanto o ciclo existir.",
            CycleOf(keys, graph).Evidence);

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Item
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static PlanItem BuildItem(
        PlanItemInput item, ItemFacts fact, PlanGraph graph, IReadOnlyDictionary<string, List<PlanBlocker>> blockers, IReadOnlySet<string> done,
        PlanScheduler.Result schedule, string area, IReadOnlyList<EffortSample> history, IReadOnlySet<string> selection)
    {
        var key = item.Key;
        var edges = graph.EdgesOf(key).ToList();
        var activePredecessors = graph.Predecessors(key).Where(pred => !done.Contains(pred)).Order(StringComparer.Ordinal).ToList();
        var activeSuccessors = graph.Successors(key).Where(next => !done.Contains(next)).Order(StringComparer.Ordinal).ToList();
        string Other(PlanEdge edge) => edge.From == key ? edge.To : edge.From;
        var conflicts = edges.Where(edge => edge.Conflict && !done.Contains(Other(edge)) && !graph.Ordered(key, Other(edge))).ToList();
        var related = edges.Where(edge => !edge.Ordered && !edge.Conflict && !done.Contains(Other(edge))).ToList();
        var isDone = done.Contains(key);
        var itemBlockers = blockers.GetValueOrDefault(key) ?? [];

        var classes = new List<string>();
        if (itemBlockers.Count > 0) classes.Add(PlanClasses.Blocked);
        if (activePredecessors.Count > 0) classes.Add(PlanClasses.Dependent);
        if (conflicts.Count > 0) classes.Add(PlanClasses.Conflicting);
        if (related.Count > 0) classes.Add(PlanClasses.Related);
        var primary = classes.Count > 0 ? classes[0] : PlanClasses.Independent;
        var also = classes.Skip(1).ToList();

        var (reason, evidence) = primary switch
        {
            PlanClasses.Blocked => (string.Join(" ", itemBlockers.Select(blocker => blocker.Reason)), itemBlockers.SelectMany(blocker => blocker.Evidence)),
            PlanClasses.Dependent => ($"Depende de {string.Join(", ", activePredecessors)}.", edges.Where(edge => edge.Ordered && edge.To == key).SelectMany(edge => edge.Evidence)),
            PlanClasses.Conflicting => ($"Conflita com {string.Join(", ", conflicts.Select(Other).Distinct(StringComparer.Ordinal))}: mexem no mesmo arquivo ou contrato.", conflicts.SelectMany(edge => edge.Evidence)),
            PlanClasses.Related => ($"Relacionada a {string.Join(", ", related.Select(Other).Distinct(StringComparer.Ordinal))}, sem ordem nem conflito.", related.SelectMany(edge => edge.Evidence)),
            _ => (IndependentReason(fact), Enumerable.Empty<PlanEvidence>())
        };

        var parallel = isDone
            ? new PlanParallel(false, "Já concluída no tracker: fora do cronograma.")
            : itemBlockers.Count > 0
                ? new PlanParallel(false, "Bloqueada: não entra no cronograma até o bloqueio sair.")
                : schedule.Parallel[key];

        return new PlanItem(
            key, item.Title, item.Type, item.Priority, area, primary, also, reason, [.. evidence.DistinctBy(entry => entry.Detail, StringComparer.Ordinal).Take(MaxEvidence)],
            itemBlockers, activePredecessors, activeSuccessors,
            [.. conflicts.Select(Other).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            [.. related.Select(Other).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            new PlanFiles([.. fact.CitedFiles.Concat(fact.CitedDirectories)], fact.Missing, fact.Probable, fact.Impacted, fact.Impact?.Tests, fact.Impact?.BlindSpots, fact.Impact?.Reach),
            fact.Modules, parallel, Risks(item, fact, itemBlockers, conflicts, edges, isDone, selection), PlanEstimates.ForItem(item, history));
    }

    private static string IndependentReason(ItemFacts fact) =>
        fact.HasFileSignal
            ? "Sem ligação, arquivo, módulo nem contrato em comum com as outras tarefas da seleção."
            : "Sem ligação com as outras tarefas da seleção. Nenhum arquivo foi identificado para ela, então \"sem arquivo em comum\" não está provado.";

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Riscos
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static IReadOnlyList<PlanRisk> Risks(
        PlanItemInput item, ItemFacts fact, IReadOnlyList<PlanBlocker> blockers, IReadOnlyList<PlanEdge> conflicts, IReadOnlyList<PlanEdge> edges, bool isDone, IReadOnlySet<string> selection)
    {
        var risks = new List<PlanRisk>();
        if (fact.Migration is { } migration)
            risks.Add(new PlanRisk(RiskKinds.Migration, RiskLevels.Medium, "Fala de migração: a ordem de aplicação e a reversão importam; confira antes de rodar junto de outra tarefa.",
                [new PlanEvidence(EvidenceKinds.Keyword, EvidenceBasis.Inferred, $"“{migration.Snippet}” (palavra: {migration.Term}).")]));
        if (fact.Contract is { } contract)
            risks.Add(new PlanRisk(RiskKinds.PublicContract, RiskLevels.Medium, "Fala de contrato público ou de API: quem consome pode quebrar; confira compatibilidade.",
                [new PlanEvidence(EvidenceKinds.Keyword, EvidenceBasis.Inferred, $"“{contract.Snippet}” (palavra: {contract.Term}).")]));
        var fileConflicts = conflicts.Where(edge => edge.Kind == EdgeKinds.SharedFile).ToList();
        if (fileConflicts.Count > 0)
        {
            var observed = fileConflicts.Any(edge => edge.Evidence.Any(entry => entry.Basis == EvidenceBasis.Observed));
            risks.Add(new PlanRisk(RiskKinds.SharedFile, observed ? RiskLevels.High : RiskLevels.Medium,
                $"Mexe em arquivo que {string.Join(", ", fileConflicts.Select(edge => edge.From == item.Key ? edge.To : edge.From).Distinct(StringComparer.Ordinal))} também toca: o merge pode conflitar.",
                [.. fileConflicts.SelectMany(edge => edge.Evidence).Take(MaxEvidence)]));
        }
        foreach (var blocker in blockers)
        {
            var (kind, level) = blocker.Kind switch
            {
                BlockerKinds.NoCriteria => (RiskKinds.NoCriteria, RiskLevels.High),
                BlockerKinds.MissingInformation => (RiskKinds.MissingInformation, RiskLevels.High),
                BlockerKinds.Cycle => (RiskKinds.Cycle, RiskLevels.High),
                _ => (RiskKinds.Blocked, RiskLevels.High)
            };
            risks.Add(new PlanRisk(kind, level, blocker.Reason, blocker.Evidence));
        }
        foreach (var mention in PlanningText.OutsideDependencyMentions(item, selection))
            risks.Add(new PlanRisk(RiskKinds.DependencyMention, RiskLevels.Medium,
                $"O texto diz depender de {mention.Key}, que não está na seleção nem ligada no tracker: confirme se ela precisa estar pronta antes.",
                [new PlanEvidence(EvidenceKinds.TextMention, EvidenceBasis.Inferred, $"“{mention.Snippet}”.")]));
        foreach (var edge in edges.Where(edge => edge.Kind == EdgeKinds.Related && edge.Evidence.Any(entry => entry.Kind == EvidenceKinds.TrackerLink && entry.Detail.Contains("duplicata", StringComparison.Ordinal))))
            risks.Add(new PlanRisk(RiskKinds.PossibleDuplicate, RiskLevels.Low, $"Ligada como duplicata a {(edge.From == item.Key ? edge.To : edge.From)}: avalie se as duas precisam existir.", edge.Evidence));
        if (isDone)
            risks.Add(new PlanRisk(RiskKinds.AlreadyDone, RiskLevels.Low, "Já consta como concluída no tracker; a seleção inclui trabalho que não precisa ser refeito.",
                [new PlanEvidence(EvidenceKinds.MissingInfo, EvidenceBasis.Declared, $"Status: {(item.Status.Length > 0 ? item.Status : item.StatusCategory)}.")]));
        if (!fact.HasFileSignal)
            risks.Add(new PlanRisk(RiskKinds.NoCodeSignal, RiskLevels.Low, "Nenhum arquivo foi identificado para a tarefa (nem citado, nem devolvido pelo índice): o plano não sabe onde ela mexe.", []));
        if (fact.Missing.Count > 0)
            risks.Add(new PlanRisk(RiskKinds.CitedMissing, RiskLevels.Low, $"O texto cita caminhos que não existem no projeto: {Listed(fact.Missing)}.",
                [new PlanEvidence(EvidenceKinds.CitedFile, EvidenceBasis.Observed, $"Não encontrado no projeto: {Listed(fact.Missing)}.")]));
        return risks;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Limites
    // ---------------------------------------------------------------------------------------------------------------------------------

    private static IReadOnlyList<string> Limitations(PlanCodeSignals signals, IReadOnlyList<PlanItem> items, IReadOnlyDictionary<string, ItemFacts> facts)
    {
        var limits = new List<string>
        {
            "Ligações, pai e subtarefas do tracker são fatos declarados; caminhos citados são conferidos no projeto. O que vem da busca no índice, do mapa de dependências, de módulo em comum e de palavras do texto é palpite e vem marcado como tal.",
            "Fases e paralelismo são cálculo sobre o grafo: o plano não lê o código nem prova que duas tarefas não colidem. Sem arquivo identificado para uma tarefa, ela nunca é posta em paralelo."
        };
        limits.AddRange(signals.Limitations);
        if (!signals.Isolation.Available) limits.Add("Sem worktree por tarefa, nada é posto em paralelo: " + signals.Isolation.Reason);
        limits.AddRange(ImpactLimitations(facts.Values));
        var without = items.Count(item => !facts[item.Key].HasFileSignal && item.Classification != PlanClasses.Blocked);
        if (without > 0) limits.Add($"{without} tarefa(s) sem nenhum arquivo identificado: a ausência de conflito delas não está provada.");
        return [.. limits.Distinct(StringComparer.Ordinal)];
    }

    // O impacto informa e não reprova: o plano diz o que o mapa não viu, em vez de calar quando a lista vem curta ou velha.
    private static IEnumerable<string> ImpactLimitations(IEnumerable<ItemFacts> facts)
    {
        var read = facts.Where(fact => fact.Impact is not null).ToList();
        if (read.Count == 0) yield break;
        yield return "O impacto de cada tarefa vem do mapa estrutural do índice, dos arquivos que ela cita: testes e dependentes saem separados, cada um com a distância e a força do caminho. É aproximação, não análise de chamadas; os pontos cegos de cada tarefa dizem o que o mapa não vê.";
        var cut = read.Count(fact => fact.Impact!.Reach.Omitted > 0);
        if (cut > 0) yield return $"{cut} tarefa(s) com impacto cortado pelos tetos: a lista de dependentes e de testes é só o começo.";
        var stale = read.Count(fact => fact.Impact!.Reach.StaleFiles > 0);
        if (stale > 0) yield return $"{stale} tarefa(s) com arquivo que mudou depois da indexação: o mapa deles pode estar velho.";
        var unread = read.Count(fact => !fact.Impact!.Reach.StaleChecked);
        if (unread > 0) yield return $"{unread} tarefa(s) sem conferência do que mudou depois da indexação: não se sabe se o mapa está velho.";
    }

    private static string Listed(IReadOnlyList<string> values) =>
        values.Count <= 3 ? string.Join(", ", values) : string.Join(", ", values.Take(3)) + $" e mais {values.Count - 3}";
}

internal static class PlanEstimates
{
    private const string ItemMethod = "mediana do esforço (horas) das tarefas concluídas do mesmo tipo";

    public static PlanEstimate ForItem(PlanItemInput item, IReadOnlyList<EffortSample> history)
    {
        if (history.Count == 0)
            return NotEstimated("Nenhum histórico de esforço foi informado: o Spock não estima sem dado.", 0);
        if (item.Type.Length == 0)
            return NotEstimated("O tipo do item não foi informado, então não há histórico comparável.", 0);
        var samples = history.Where(sample => string.Equals(sample.Type, item.Type, StringComparison.OrdinalIgnoreCase)).Select(sample => sample.Hours).Order().ToList();
        if (samples.Count < PlanLimits.MinEffortSamples)
            return NotEstimated($"Histórico insuficiente: {samples.Count} tarefa(s) concluída(s) do tipo \"{item.Type}\" (o mínimo é {PlanLimits.MinEffortSamples}).", samples.Count);
        return new PlanEstimate(EstimateStatus.Estimated, $"{samples.Count} tarefas concluídas do tipo \"{item.Type}\".", ItemMethod, samples.Count,
            Round(Quantile(samples, 0.5)), Round(Quantile(samples, 0.25)), Round(Quantile(samples, 0.75)));
    }

    public static PlanEstimate Total(IReadOnlyList<PlanEstimate> items)
    {
        if (items.Count == 0) return NotEstimated("Não há tarefa pendente para estimar.", 0);
        var missing = items.Count(estimate => estimate.Status != EstimateStatus.Estimated);
        if (missing > 0) return NotEstimated($"{missing} de {items.Count} tarefa(s) sem estimativa: o total não é calculado com parte dos dados.", 0);
        return new PlanEstimate(EstimateStatus.Estimated, $"Soma das {items.Count} estimativas, em horas de esforço (não de prazo: o paralelismo não entra).",
            "soma das medianas por tarefa", items.Sum(estimate => estimate.Samples), Round(items.Sum(estimate => estimate.Hours!.Value)),
            Round(items.Sum(estimate => estimate.Low!.Value)), Round(items.Sum(estimate => estimate.High!.Value)));
    }

    private static PlanEstimate NotEstimated(string reason, int samples) => new(EstimateStatus.NotEstimated, reason, null, samples, null, null, null);

    private static double Quantile(IReadOnlyList<double> sorted, double q)
    {
        var position = (sorted.Count - 1) * q;
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        return sorted[lower] + (sorted[upper] - sorted[lower]) * (position - lower);
    }

    private static double Round(double value) => Math.Round(value, 2, MidpointRounding.ToEven);
}
