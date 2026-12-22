using System.Globalization;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

// O mapa da intenção architecture: as fronteiras entre módulos e os ciclos, lidos de ProjectStructureMap.BoundariesAsync, o mesmo caminho da análise de
// arquitetura e do spock_impact. Aqui só se formata: classe de confiança, pontos cegos e corte vêm do motor e saem com as palavras dele, sem nota nem
// número que pareça probabilidade (os números são contagens). O que não deu para ler vira limitação do pacote, nunca uma seção que simplesmente não existe.
public sealed partial class ContextEngine
{
    // Os tetos do texto do pacote, não os do motor: a ligação mais firme de cada par já vem primeiro, e o que passa daqui sai dito (limitação e omissão).
    public const int ArchitectureModules = 25;
    public const int ArchitectureLinks = 20;
    public const int ArchitectureCycles = 5;
    public const int ArchitectureBlindSpots = 8;
    private const int MaxUnitText = 80;
    private const int MaxPathText = 120;
    private const int MaxCandidatesShown = 3;
    private const int MaxCitedFiles = 200;

    // A primeira consulta de um projeto grande acorda o Python: passado este prazo o pacote sai sem o mapa e diz isso, em vez de segurar a IDE.
    // Só a medição e os testes mudam o prazo.
    internal TimeSpan MapTimeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <param name="Items">Em ordem de prioridade: se o orçamento apertar, saem os do fim.</param>
    /// <param name="Limitations">O estado do mapa (sem índice, fora do ar, cortado pelos tetos do texto): vai sempre ao pacote, o orçamento não o corta.</param>
    /// <param name="Complete">Falso quando o mapa não respondeu agora: o pacote sai, mas não é reaproveitado.</param>
    private sealed record ArchitectureMap(
        IReadOnlyList<ContextItem> Items, IReadOnlyList<string> Limitations, IReadOnlyList<ContextOmission> Skipped, bool Complete)
    {
        public static ArchitectureMap Without(string limitation, bool complete = true) => new([], [limitation], [], complete);
    }

    // O pacote de arquitetura com o mapa. A versão e o reaproveitamento saem antes de qualquer pergunta ao motor: com o pacote em memória e o índice como
    // estava, o mapa nem é consultado. O que foi lido com o motor fora do ar não é guardado.
    private async Task<ContextPackage> ComposeArchitectureAsync(string projectId, int? budgetTokens, ContextConsumer consumer, ContextDestination destination,
        ContextRole role, ContextTaskRef? task, CancellationToken ct)
    {
        var (budget, note) = Check(projectId, ContextIntents.Architecture, budgetTokens, destination);
        var reading = Read(new PackageRequest(projectId, ContextIntents.Architecture, budget, consumer, destination, null, null, note, role, task));
        return Reused(reading) ?? Delivered(reading, null, await ReadMapAsync(reading, ct));
    }

    // A composição síncrona (Compose) não espera o motor do índice: diz isso no lugar de calar.
    private ArchitectureMap MapNotConsulted() => ArchitectureMap.Without(sources?.Map is null
        ? "O mapa do projeto não está disponível nesta montagem do motor: o pacote não traz fronteiras entre módulos nem ciclos."
        : "Esta composição não consulta o mapa do projeto: o pacote não traz fronteiras entre módulos nem ciclos. A ferramenta e a CLI usam a composição que o consulta.");

    private async Task<ArchitectureMap> ReadMapAsync(Reading r, CancellationToken ct)
    {
        if (sources?.Map is not { } map) return MapNotConsulted();
        var last = r.Index?.Last;
        // Com o registro da conferência montado e sem nenhuma conferência, o índice não existe: perguntar ao motor só acordaria o Python para ouvir "não".
        if (index is not null && last is null)
            return ArchitectureMap.Without("O índice do projeto ainda não foi montado: sem ele não há mapa, fronteiras nem ciclos. O Spock o monta quando o projeto é aberto no aplicativo.");

        BoundaryMap? answer;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(MapTimeout);
        try
        {
            answer = await map.BoundariesAsync(r.Request.ProjectId, timeout.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return MapDown($"não respondeu em {MapTimeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s");
        }
        catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException or InvalidOperationException)
        {
            return MapDown(ex is EngineException engine ? engine.Code : ex.GetType().Name);
        }

        if (answer is null)
            return MapDown(index is null
                ? "o índice ainda não existe, o motor do índice está fora do ar ou a resposta não é a do contrato"
                : "o motor do índice está fora do ar ou a resposta não é a do contrato");
        if (answer.GraphRevision is null)
            return ArchitectureMap.Without("O índice do projeto ainda não tem o grafo de módulos: o Spock o grava na próxima conferência do índice. O pacote não traz fronteiras entre módulos nem ciclos.");
        return RenderMap(answer, last, r.Now, Visible(r.Request.ProjectId, answer));
    }

    // Todo arquivo que o pacote cita passa, agora, pelas regras de conhecimento (a mesma regra do spock_impact): o índice pode ser mais velho que um .gitignore novo
    // ou um segredo que entrou depois. Sem a pasta do projeto nesta montagem não há como conferir, e vale o que o índice guarda, que só tem arquivo que passou na hora de indexar.
    private Func<string, bool> Visible(string projectId, BoundaryMap map)
    {
        if (sources?.Files is not { } files || !workspace.TryGetRoot(projectId, out var root)) return _ => true;
        var wanted = CitedFiles(map).Distinct(StringComparer.Ordinal).Take(MaxCitedFiles).ToList();
        if (wanted.Count == 0) return _ => true;
        var allowed = KnowledgeSources.EvaluatePaths(files.Open(root), wanted).Where(item => item.Reason == KnowledgeSources.Exclusion.None)
            .Select(item => item.Path).ToHashSet(StringComparer.Ordinal);
        return path => allowed.Contains(path);
    }

    private static IEnumerable<string> CitedFiles(BoundaryMap map)
    {
        foreach (var spot in map.BlindSpots.Where(ImpactVisibility.IsAboutFile)) yield return spot.Where!;
        foreach (var link in map.Links.OrderByDescending(link => link.Total).ThenBy(link => link.Source, StringComparer.Ordinal).ThenBy(link => link.Target, StringComparer.Ordinal).Take(ArchitectureLinks))
            if (link.Edges.FirstOrDefault() is { } edge)
            {
                yield return edge.Source;
                yield return edge.Target;
                foreach (var candidate in edge.Candidates.Take(MaxCandidatesShown)) yield return candidate;
            }
    }

    private static ArchitectureMap MapDown(string reason) => ArchitectureMap.Without(
        $"O mapa do projeto não respondeu agora ({reason}): este pacote não traz fronteiras entre módulos, ciclos nem pontos cegos, e não deve ser lido como ausência deles. " +
        "Peça de novo; spock_impact usa o mesmo mapa.", complete: false);

    private static ArchitectureMap RenderMap(BoundaryMap map, KnowledgeRefresh? last, DateTimeOffset now, Func<string, bool> visible)
    {
        var freshness = last is null ? ContextFreshness.Unknown
            : last.Pending > 0 || now - last.RefreshedAt > IndexFreshFor ? ContextFreshness.Stale : ContextFreshness.Fresh;
        var observed = last?.RefreshedAt;
        ContextItem Entry(string section, string text, string reference) =>
            new(section, text, "spock", reference, ContextClassifications.Calculated, observed, freshness);

        var items = new List<ContextItem> { Entry("map", Summary(map), "boundaries") };
        items.AddRange(BlindSpotItems(map.BlindSpots, visible, Entry));
        items.AddRange(CycleItems(map, Entry));
        var (units, unitsHidden) = UnitItems(map, Entry);
        items.AddRange(units);
        var links = map.Links.OrderByDescending(link => link.Total).ThenBy(link => link.Source, StringComparer.Ordinal).ThenBy(link => link.Target, StringComparer.Ordinal).ToList();
        items.AddRange(links.Take(ArchitectureLinks).Select(link => Entry("boundaries", LinkText(link, visible), $"{Cleaned(link.Source, MaxUnitText)}>{Cleaned(link.Target, MaxUnitText)}")));

        var hiddenCycles = Math.Max(0, map.Cycles.Total - Math.Min(map.Cycles.Components.Count, ArchitectureCycles));
        var hiddenLinks = Math.Max(0, links.Count - ArchitectureLinks);
        var skipped = new List<ContextOmission>();
        if (hiddenLinks > 0) skipped.Add(new ContextOmission("boundaries", "more", $"{hiddenLinks} ligações além das {ArchitectureLinks} listadas.", OmissionCodes.Limit));
        if (hiddenCycles > 0) skipped.Add(new ContextOmission("cycles", "more", $"{hiddenCycles} ciclos além dos {Math.Min(map.Cycles.Components.Count, ArchitectureCycles)} listados.", OmissionCodes.Limit));
        if (unitsHidden > 0) skipped.Add(new ContextOmission("modules", "more", $"{unitsHidden} módulos além dos {ArchitectureModules} listados.", OmissionCodes.Limit));

        var limitations = new List<string>();
        if (skipped.Count > 0)
            limitations.Add($"O pacote lista até {ArchitectureModules} módulos, {ArchitectureLinks} ligações e {ArchitectureCycles} ciclos; ficaram de fora " +
                            $"{string.Join(", ", new[] { Count(unitsHidden, "módulo", "módulos"), Count(hiddenLinks, "ligação", "ligações"), Count(hiddenCycles, "ciclo", "ciclos") }.Where(text => text.Length > 0))}. " +
                            "A análise de arquitetura do Spock e spock_impact leem o mesmo mapa.");
        return new ArchitectureMap(items, limitations, skipped, true);
    }

    private static string Count(int count, string one, string many) => count == 0 ? "" : $"{count} {(count == 1 ? one : many)}";

    private static string Summary(BoundaryMap map)
    {
        var cut = new List<string>();
        if (map.Cut.Units > 0) cut.Add($"{map.Cut.Units} módulos fora da lista pelo teto do índice");
        if (map.Cut.Links > 0) cut.Add($"{map.Cut.Links} ligações fora da resposta do motor (teto de {BoundaryQuery.DefaultLinks})");
        if (map.Cut.FilesNotLoaded > 0) cut.Add($"{map.Cut.FilesNotLoaded} arquivos do índice fora da análise");
        return $"Mapa do índice, revisão {map.GraphRevision}: {map.Units.Count + map.Cut.Units} módulos e {map.Links.Count + map.Cut.Links} ligações entre eles" +
               $"{(cut.Count > 0 ? $" (corte do motor: {string.Join("; ", cut)})" : "")}. " +
               "Cada ligação soma as relações entre arquivos e as conta por classe: extracted (vista no código), inferred (deduzida), declared (declarada), " +
               "ambiguous (a chave leva a mais de um arquivo: nunca afirmada nem usada nos ciclos) e broken (aponta para o que não existe). " +
               "É o que o índice liga, não a prova de que uma dependência não existe.";
    }

    private static IEnumerable<ContextItem> BlindSpotItems(IReadOnlyList<ReachBlindSpot> spots, Func<string, bool> visible, Func<string, string, string, ContextItem> entry)
    {
        var lines = new List<(string Kind, string Text)>();
        foreach (var group in spots.GroupBy(spot => (spot.Kind, spot.Detail)))
        {
            var named = group.Where(ImpactVisibility.IsAboutFile).Select(spot => spot.Where!).ToList();
            if (named.Count == 0)
            {
                lines.AddRange(group.Select(spot => (spot.Kind, spot.Where is { Length: > 0 } where ? $"[{Cleaned(where, 40)}] {Cleaned(spot.Detail, 400)}" : Cleaned(spot.Detail, 400))));
                continue;
            }
            var files = named.Where(visible).Select(file => Cleaned(file, MaxPathText)).ToList();
            var withheld = named.Count - files.Count;
            var text = $"{Cleaned(group.Key.Detail, 400)} Arquivos: {(files.Count == 0 ? "nenhum que as regras de conhecimento deixem citar" : string.Join(", ", files.Take(MaxCandidatesShown)))}";
            if (files.Count > MaxCandidatesShown) text += $" e mais {files.Count - MaxCandidatesShown}";
            if (withheld > 0 && files.Count > 0) text += $" ({withheld} fora das regras de conhecimento, não citados)";
            lines.Add((group.Key.Kind, text + "."));
        }
        var shown = lines.Take(ArchitectureBlindSpots).ToList();
        for (var i = 0; i < shown.Count; i++)
            yield return entry("blindspots", $"Ponto cego: {shown[i].Text}", $"{shown[i].Kind}:{i + 1}");
        if (lines.Count > shown.Count)
            yield return entry("blindspots", $"Ponto cego: mais {lines.Count - shown.Count} não listados aqui.", "blindspots:more");
    }

    private static IEnumerable<ContextItem> CycleItems(BoundaryMap map, Func<string, string, string, ContextItem> entry)
    {
        if (map.Cycles.Total == 0)
        {
            var weak = map.Links.Any(link => link.ByConfidence.GetValueOrDefault(MapConfidence.Ambiguous) > 0 || link.ByConfidence.GetValueOrDefault(MapConfidence.Broken) > 0);
            yield return entry("cycles",
                "Ciclos entre módulos: o mapa não achou nenhum" +
                $"{(weak ? " entre as ligações afirmadas; as ambiguous e broken ficam fora do cálculo" : "")}. Pode haver ciclo que o mapa não vê (veja os pontos cegos).", "cycles");
            yield break;
        }
        var number = 0;
        foreach (var cycle in map.Cycles.Components.Take(ArchitectureCycles))
        {
            number++;
            var nodes = string.Join(", ", cycle.Nodes.Select(node => Cleaned(node, MaxUnitText)));
            var more = cycle.NodesOmitted > 0 ? $" e mais {cycle.NodesOmitted}" : "";
            var route = cycle.Example.Count > 0 ? $" Volta de exemplo: {string.Join(" > ", cycle.Example.Select(node => Cleaned(node, MaxUnitText)))}." : "";
            yield return entry("cycles", $"Ciclo {number} de {map.Cycles.Total}: {cycle.Size} módulos se usam em volta ({nodes}{more}).{route}", $"cycle:{number}");
        }
    }

    private static (IReadOnlyList<ContextItem> Items, int Hidden) UnitItems(BoundaryMap map, Func<string, string, string, ContextItem> entry)
    {
        if (map.Units.Count == 0) return ([], 0);
        var ordered = map.Units.OrderByDescending(unit => unit.Files).ThenBy(unit => unit.Id, StringComparer.Ordinal).ToList();
        var text = string.Join("; ", ordered.Take(ArchitectureModules).Select(unit =>
            $"{Cleaned(unit.Id, MaxUnitText)} ({unit.Files} arquivos{(unit.TestFiles > 0 ? $", {unit.TestFiles} de teste" : "")})"));
        var hidden = Math.Max(0, ordered.Count - ArchitectureModules);
        return ([entry("modules", $"Módulos, do maior para o menor: {text}{(hidden > 0 ? $"; e mais {hidden}" : "")}.", "modules")], hidden);
    }

    private static string LinkText(BoundaryLink link, Func<string, bool> visible)
    {
        var classes = string.Join(", ", link.ByConfidence.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key} {pair.Value}"));
        var text = $"{Cleaned(link.Source, MaxUnitText)} usa {Cleaned(link.Target, MaxUnitText)}: {link.Total} relações ({classes}).";
        if (link.Edges.FirstOrDefault() is not { } edge) return text;
        if (!visible(edge.Source) || !visible(edge.Target)) return text + " Exemplo fora das regras de conhecimento: não citado.";
        var line = edge.Evidence is { } span ? $":{span.StartLine}" : "";
        text += $" Exemplo: {Cleaned(edge.Source, MaxPathText)}{line} usa {Cleaned(edge.Target, MaxPathText)} [{Cleaned(edge.Kind, 20)}, {Cleaned(edge.Confidence, 20)}].";
        var candidates = edge.Candidates.Take(MaxCandidatesShown).Where(visible).ToList();
        if (candidates.Count > 0)
            text += $" Chave ambígua, pode ser: {string.Join(", ", candidates.Select(path => Cleaned(path, MaxPathText)))}" +
                    $"{(edge.CandidatesTotal > candidates.Count ? $" e mais {edge.CandidatesTotal - candidates.Count}" : "")}.";
        return text;
    }
}
