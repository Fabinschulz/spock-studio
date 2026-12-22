using System.Globalization;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

// A seção relations do foco (arquivo ou pasta). Quem depende do foco sai do resumo de impacto: a mesma travessia de spock_impact (ImpactTravel), com a força e a
// distância de cada caminho, os testes a rodar, os pontos cegos e o corte, escritos pela mesma peça (ImpactRendering). O que o foco usa continua sendo o mapa de um
// salto do índice, que é o sentido em que o impacto não anda. Sem resumo (montagem sem ele, mapa fora do ar ou sem resposta), a seção volta às relações diretas e
// diz isso. Aqui só se formata: a travessia é do motor.
public sealed partial class ContextEngine
{
    /// <summary>Quanto do orçamento do pacote, já limitado pelo teto do canal, a seção de relações pode tomar: o resto é de conhecimento, comandos, decisões e avisos.</summary>
    internal const double RelationsShare = 0.25;

    // O cabeçalho da seção é escrito depois de saber o que coube: este é o lugar que se guarda para ele.
    private const int SummaryReserveTokens = 120;
    private const int MaxFolderSeeds = ProjectStructureMap.MaxPaths;
    private const int MaxRelationRoute = 160;
    private const int MaxRelationStale = 5;

    private static readonly ImpactQuery RelationsQuery = new(ProjectImpact.DefaultLimit, TaskImpactReader.Depth, IncludeTests: true);

    // Os arquivos que o mapa sabe ler: de uma pasta, só eles viram semente (o resto só produziria "não está no índice").
    private static readonly HashSet<string> SeedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".cs", ".ts", ".tsx", ".js", ".jsx", ".mjs", ".cjs", ".py", ".java", ".kt", ".dart", ".json" };

    private sealed record RelationsResult(
        IReadOnlyList<ContextItem> Items, IReadOnlyList<string> Limitations, IReadOnlyList<ContextOmission> Skipped, bool Complete)
    {
        public static RelationsResult Without(string limitation, bool complete = true) => new([], [limitation], [], complete);
    }

    /// <summary>O que o resumo de impacto trouxe do foco, ou o motivo de não ter vindo.</summary>
    /// <param name="Total">Quantos dependentes o mapa achou, antes do limite.</param>
    private sealed record FocusImpact(
        IReadOnlyList<ImpactDependent> Dependents, IReadOnlyList<ImpactDependent> Tests, int Total, int TestsTotal, int Withheld, int SeedsDropped,
        ImpactReach Reach);

    private async Task<RelationsResult> RelationsAsync(string projectId, string path, string kind, int budget, CancellationToken ct)
    {
        if (sources?.Search is not { } search)
            return RelationsResult.Without("A busca no índice não está disponível nesta montagem do motor: o mapa de relações do foco não foi consultado.");

        IndexRelations map;
        try
        {
            map = await search.RelationsAsync(workspace, projectId, path, ct);
        }
        catch (Exception ex) when (ex is EngineException or IOException or HttpRequestException)
        {
            return RelationsResult.Without(
                $"Não foi possível consultar o mapa de relações agora ({(ex is EngineException engine ? engine.Code : ex.GetType().Name)}).", complete: false);
        }

        if (!map.Indexed || map.Members == 0)
            return RelationsResult.Without($"O mapa do índice não tem {Quoted(path, 160)}: o índice ainda não foi montado ou o arquivo é novo. Sem relações.");

        var (impact, reason, complete) = await ImpactAsync(projectId, path, kind, ct);
        return impact is null ? Direct(path, map, reason!, complete) : Summarized(path, map, impact, budget);
    }

    private async Task<(FocusImpact? Impact, string? Reason, bool Complete)> ImpactAsync(string projectId, string path, string kind, CancellationToken ct)
    {
        if (sources is not { Map: { } structure, Files: { } factory } || !workspace.TryGetRoot(projectId, out var root))
            return (null, "não está disponível nesta montagem do motor", true);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(MapTimeout);
        try
        {
            var disk = factory.Open(root);
            var (seeds, dropped) = kind == ContextFocusKinds.Folder ? FolderSeeds(disk, path) : ([path], 0);
            if (seeds.Count == 0) return (null, "não vale: a pasta não tem arquivo de código que o mapa leia", true);

            // O pedido traz mais do que se mostra: de uma pasta grande, os dependentes de dentro dela saem depois.
            var query = dropped > 0 ? RelationsQuery with { Limit = ProjectImpact.MaxLimit } : RelationsQuery;
            var travel = await ImpactTravel.ReadAsync(structure, disk, projectId, root, seeds, query, _ => null, timeout.Token);
            if (travel.Result is null) return (null, "não respondeu agora", false);

            var selection = travel.Selection;
            var (dependents, inside) = Outside(selection.Dependents, path, kind);
            var (tests, testsInside) = Outside(selection.Tests, path, kind);
            return (new FocusImpact([.. dependents.Take(RelationsQuery.Limit)], [.. tests.Take(RelationsQuery.Limit)], selection.Total - inside,
                selection.TestsTotal - testsInside, selection.Withheld, dropped, travel.ToReach(query)), null, true);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return (null, $"não respondeu em {MapTimeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s", false);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or HttpRequestException)
        {
            return (null, $"não respondeu agora ({(ex is EngineException engine ? engine.Code : ex.GetType().Name)})", false);
        }
    }

    // O caminho de uma pasta que passa do teto do pedido: o que ficou dentro dela não é "quem usa o foco".
    private static (List<ImpactDependent> Kept, int Inside) Outside(IReadOnlyList<ImpactDependent> items, string path, string kind)
    {
        if (kind != ContextFocusKinds.Folder) return ([.. items], 0);
        var kept = items.Where(item => !item.Path.StartsWith(path + "/", StringComparison.Ordinal)).ToList();
        return (kept, items.Count - kept.Count);
    }

    private static (IReadOnlyList<string> Seeds, int Dropped) FolderSeeds(IProjectFiles disk, string path)
    {
        var code = disk.EnumerateFiles(path)
            .Where(file => SeedExtensions.Contains(System.IO.Path.GetExtension(file)) && ReachRequest.IsSeed(file))
            // O JSON vai por último: só importa se sobrar lugar depois do código.
            .OrderBy(file => file.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ThenBy(file => file, StringComparer.Ordinal).ToList();
        var allowed = KnowledgeSources.EvaluatePaths(disk, code.Take(MaxFolderSeeds)).Where(item => item.Reason == KnowledgeSources.Exclusion.None)
            .Select(item => item.Path).ToList();
        return (allowed, Math.Max(0, code.Count - MaxFolderSeeds));
    }

    // ---------- com o resumo de impacto ----------

    private RelationsResult Summarized(string path, IndexRelations map, FocusImpact impact, int budget)
    {
        var freshness = map.IndexedAt is null ? ContextFreshness.Unknown : ContextFreshness.Fresh;
        var stale = impact.Reach.Stale.Files.ToHashSet(StringComparer.Ordinal);
        var focus = Cleaned(path, 140);
        ContextItem Entry(string reference, string text, string fresh) =>
            Item("relations", text, "index", $"{focus}#{reference}", ContextClassifications.Discovered, map.IndexedAt, fresh);
        ContextItem Affected(string reference, ImpactDependent dependent) =>
            Entry($"{reference}:{Cleaned(dependent.Path, 140)}", Line(dependent), stale.Contains(dependent.Path) ? ContextFreshness.Stale : freshness);

        var counter = tokenizers.For(null, null);
        var share = (int)(budget * RelationsShare);
        // Os pontos cegos saem primeiro e têm um lugar próprio na fatia: uma lista de dependentes sem eles pareceria completa.
        var spots = ImpactRendering.BlindSpots(impact.Reach.BlindSpots.Where(spot => spot.Kind != BlindSpotKinds.Approximation).ToList(),
                Math.Clamp(share * 2, 300, 2400), "em spock_impact")
            .Split('\n').Skip(1).Select((line, at) => Entry($"blindspot:{at + 1}", $"Ponto cego: {line[2..]}", freshness)).ToList();
        var direct = impact.Dependents.Where(item => item.Way is not { Distance: > 1 }).Select(item => Affected("dependent", item)).ToList();
        var tests = impact.Tests.Select(item => Affected("test", item)).ToList();
        var uses = Group(path, "O que o foco usa", "dependencies", map, map.Relations.Where(relation => relation.Direction == "out"));
        var far = impact.Dependents.Where(item => item.Way is { Distance: > 1 }).Select(item => Affected("dependent", item)).ToList();

        var kept = new List<ContextItem>();
        var cut = new List<ContextOmission>();
        var used = SummaryReserveTokens;
        var full = false;
        foreach (var item in spots.Concat(direct).Concat(tests).Concat(uses is null ? [] : [uses]).Concat(far))
        {
            var cost = counter.Count("- " + item.Text + "\n");
            full = full || used + cost > share;
            // O que o mapa não vê não sai por falta de lugar na fatia: se o pacote inteiro não couber, o corte é dito por Fit.
            if (full && !spots.Contains(item))
            {
                cut.Add(new ContextOmission("relations", item.Ref, $"A seção de relações leva até {RelationsShare:P0} do orçamento do pacote.", OmissionCodes.Limit));
                continue;
            }
            used += cost;
            kept.Add(item);
        }

        var summary = Entry("impact", Summary(impact, kept, direct, far, tests), freshness);
        var limitations = new List<string>
        {
            "O impacto segue quem depende do foco pelo mapa do índice até " +
            $"{impact.Reach.Depth} saltos e é uma aproximação, não análise de chamadas; a força (strong, probable, possible) é uma faixa, não uma probabilidade. " +
            "O que o foco usa é de um salto. As linhas de código e o que não coube estão em spock_impact."
        };
        if (map.Withheld > 0 || impact.Withheld > 0)
        {
            var withheld = Math.Max(map.Withheld, impact.Withheld);
            limitations.Add($"{withheld} {(withheld == 1 ? "relação ficou" : "relações ficaram")} de fora: o arquivo saiu das regras de conhecimento ou não existe mais.");
        }
        return new RelationsResult([summary, .. kept], limitations, cut, true);
    }

    private static string Summary(FocusImpact impact, List<ContextItem> kept, List<ContextItem> direct, List<ContextItem> far, List<ContextItem> tests)
    {
        var shown = kept.Count(item => direct.Contains(item) || far.Contains(item));
        var shownTests = kept.Count(tests.Contains);
        var none = impact.SeedsDropped == 0
            ? "nenhum arquivo do mapa depende dele, o que não prova que ninguém usa."
            // Lida só em parte, a pasta não permite dizer nada sobre ela inteira.
            : "nenhum dependente de fora nos arquivos lidos da pasta, o que não diz nada sobre os que não foram lidos.";
        var text = impact.Total + impact.TestsTotal == 0
            ? $"Impacto do foco (até {impact.Reach.Depth} saltos): {none}"
            : $"Impacto do foco (até {impact.Reach.Depth} saltos): {impact.Total} {(impact.Total == 1 ? "arquivo depende" : "arquivos dependem")} dele " +
              $"e {impact.TestsTotal} {(impact.TestsTotal == 1 ? "teste a rodar" : "testes a rodar")}; aqui: {shown} e {shownTests}.";
        if (impact.Reach.Cut.Omitted > 0) text += " " + ImpactRendering.Travel(impact.Reach.Cut);
        if (impact.SeedsDropped > 0)
            text += $" A pasta tem mais de {MaxFolderSeeds} arquivos de código: {impact.SeedsDropped} ficaram fora da travessia.";
        if (!impact.Reach.Stale.Checked) return text;
        var changed = impact.Reach.Stale.Files;
        if (changed.Count == 0) return text;
        return text + $" Mudaram depois da indexação: {string.Join(", ", changed.Take(MaxRelationStale).Select(file => Cleaned(file, 140)))}" +
               $"{(changed.Count > MaxRelationStale ? $" e mais {changed.Count - MaxRelationStale}" : "")}.";
    }

    // O bloco de spock_impact sem as linhas de código (texto do projeto, que aqui iria sem aspas) e com os caminhos limpos; o "- " é do texto do pacote.
    private static string Line(ImpactDependent item) => ImpactRendering.Block(item with
    {
        Path = Cleaned(item.Path, MaxRelationRoute),
        Lines = [],
        Way = item.Way is { } way
            ? way with { Route = [.. way.Route.Select(file => Cleaned(file, MaxRelationRoute))], Candidates = [.. way.Candidates.Select(file => Cleaned(file, MaxRelationRoute))] }
            : null
    })[2..];

    // ---------- só as relações diretas ----------

    private static RelationsResult Direct(string path, IndexRelations map, string reason, bool complete)
    {
        var items = new[]
        {
            Group(path, "Testes do foco", "tests", map, map.Relations.Where(relation => relation.Direction == "in" && relation.Kind == "tests")),
            Group(path, "Quem usa o foco", "dependents", map, map.Relations.Where(relation => relation.Direction == "in" && relation.Kind != "tests")),
            Group(path, "O que o foco usa", "dependencies", map, map.Relations.Where(relation => relation.Direction == "out"))
        }.OfType<ContextItem>().ToList();

        // Um aviso só, e curto: ele gasta orçamento como o resto, e num pacote apertado dois parágrafos passariam do teto sozinhos.
        var missing = $"Sem o resumo de impacto, que {reason}: não conclua que ninguém mais usa o foco.";
        var limitations = new List<string>();
        if (items.Count == 0)
            limitations.Add($"{missing} O mapa do índice também não registra relação direta provada (quem usa e o que usa).");
        else
        {
            var cut = map.Truncated ? $" Só os primeiros {map.Members} arquivos do módulo foram lidos." : "";
            limitations.Add($"{missing} Vão só as relações diretas do índice ({map.Members} {(map.Members == 1 ? "arquivo" : "arquivos")} no foco) que a regra " +
                            $"da linguagem prova, até a última indexação.{cut}");
        }
        if (map.Withheld > 0)
            limitations.Add($"{map.Withheld} {(map.Withheld == 1 ? "relação ficou" : "relações ficaram")} de fora: o arquivo saiu das regras de conhecimento ou não existe mais.");
        return new RelationsResult(items, limitations, [], complete);
    }

    private static ContextItem? Group(string path, string label, string reference, IndexRelations map, IEnumerable<IndexedRelation> group)
    {
        var list = group.ToList();
        if (list.Count == 0) return null;
        var shown = string.Join("; ", list.Take(MaxRelationPaths).Select(relation =>
            $"{Cleaned(relation.Path, 140)} ({relation.Kind}{(relation.Via > 1 ? $", {relation.Via} arquivos" : "")})"));
        var more = list.Count > MaxRelationPaths ? $" e mais {list.Count - MaxRelationPaths}" : "";
        return Item("relations", $"{label} ({list.Count}): {shown}{more}.", "index", $"{Cleaned(path, 140)}#{reference}",
            ContextClassifications.Discovered, map.IndexedAt, map.IndexedAt is null ? ContextFreshness.Unknown : ContextFreshness.Fresh);
    }
}
