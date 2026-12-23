using System.Text;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

// O texto que abre uma pergunta sobre uma região do mapa (context.focus): o mesmo resumo de impacto da seção de relações (ContextEngine.Relations.cs),
// com o que a região usa, num texto que a pessoa lê e envia. Leva só caminhos, contagens e o que o mapa não vê: nem trecho de arquivo, nem título ou
// texto de conhecimento, porque ela pode mandá-lo a uma ferramenta externa.
public sealed partial class ContextEngine
{
    /// <summary>O teto do texto: cabe no campo de destino mais curto (o objetivo do pedido, 4.000 caracteres) e sobra lugar para a pergunta.</summary>
    public const int MaxFocusTextChars = 3_200;

    private const int FocusSpotChars = 1_000;

    // O que se guarda para o que não é lista (resumo, limites, títulos e a pergunta), além do cabeçalho.
    private const int FocusFrameChars = 1_100;
    private const int MaxAnchorsShown = 8;
    private const string FocusQuestion = "Minha pergunta: ";

    private static readonly SeedWords ModuleSeeds = new($"O módulo tem mais de {MaxFolderSeeds} arquivos de código", "do módulo");
    private static readonly SeedWords AnchorSeeds = new($"As âncoras têm mais de {MaxFolderSeeds} arquivos de código", "das âncoras");

    /// <param name="KnowsUsers">O mapa em volta também diz quem usa o foco (só o de um arquivo); sem o impacto, isso é o que sobra.</param>
    /// <param name="Complete">Falso quando uma pergunta ao mapa que devia responder não respondeu: tentar de novo pode trazer mais.</param>
    private sealed record RegionFacts(string Label, string Header, IndexRelations Map, FocusImpact? Impact, string? Reason, SeedWords Words,
        IReadOnlyList<string> Notes, bool KnowsUsers = false, bool Complete = true);

    private static readonly IndexRelations NoRelations = new(true, 0, false, [], 0, null);

    public async Task<FocusText> FocusTextAsync(string projectId, FocusRegion region, CancellationToken ct)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var root = workspace.RequireRoot(projectId);
        if (sources is not { Search: { } search, Map: { } structure, Files: { } factory }) return FocusText.Without(KnowledgeMapStates.Unavailable);

        try
        {
            var disk = factory.Open(root);
            var facts = region.Kind switch
            {
                FocusRegionKinds.File => await FileFactsAsync(projectId, region.Target, search, disk, ct),
                FocusRegionKinds.Module => await ModuleFactsAsync(projectId, region.Target, structure, disk, ct),
                _ => await KnowledgeFactsAsync(projectId, region.Target, search, structure, disk, ct)
            };
            return facts is null ? FocusText.Without(KnowledgeMapStates.NotIndexed) : Write(facts);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or UnauthorizedAccessException
                                   || ex is EngineException { Code: not "INVALID_ARGUMENT" })
        {
            return FocusText.Without(KnowledgeMapStates.Unavailable);
        }
    }

    private async Task<RegionFacts?> FileFactsAsync(string projectId, string path, ProjectIndexSearch search, IProjectFiles disk, CancellationToken ct)
    {
        var map = await search.RelationsAsync(workspace, projectId, path, ct);
        if (!map.Indexed) return null;
        var shown = Cleaned(path, 140);
        var header = $"Sobre o arquivo `{shown}`.";
        RegionFacts Without(string note) => new(shown, header, NoRelations, null, null, ModuleSeeds, [note]);

        if (!disk.FileExists(path)) return Without("O arquivo não existe mais no projeto: o mapa pode estar desatualizado.");
        if (map.Members == 0) return Without("O mapa do índice não tem este arquivo: o índice ainda não o leu ou o arquivo é novo.");
        var (impact, reason, complete) = await ImpactAsync(projectId, path, ContextFocusKinds.File, ct);
        return new RegionFacts(shown, header, map, impact, reason, ModuleSeeds, [], KnowsUsers: true, complete);
    }

    private async Task<RegionFacts?> ModuleFactsAsync(string projectId, string module, ProjectStructureMap structure, IProjectFiles disk, CancellationToken ct)
    {
        if (await structure.ModuleAsync(projectId, module, ct) is not { } found) return null;
        var name = Cleaned(module, 140);
        var subject = module == "." ? "a raiz do projeto" : $"o módulo `{name}`";
        var header = $"Sobre {subject} ({found.Members} {(found.Members == 1 ? "arquivo" : "arquivos")} no índice).";
        if (found.Members == 0)
            return new RegionFacts(name, $"Sobre {subject}.", NoRelations, null, null, ModuleSeeds, ["O mapa do índice não tem este módulo."]);

        // Os arquivos vêm do mais ligado ao menos ligado: quando nem todos entram, os que mais pesam entram.
        var listed = found.Files.Select(file => file.Path).Where(ReachRequest.IsSeed).ToList();
        var allowed = Allowed(disk, listed);
        var seeds = listed.Where(allowed.Contains).Take(ProjectStructureMap.MaxPaths).ToList();
        var barred = listed.Count - allowed.Count;
        var dropped = Math.Max(0, found.Members - barred - seeds.Count);
        var inside = found.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);

        var notes = new List<string>();
        if (found.Members > found.Files.Count)
            notes.Add($"O módulo tem {found.Members} arquivos e o mapa listou {found.Files.Count}: um arquivo dele pode aparecer como de fora.");
        var indexedAt = found.Files.Select(file => file.IndexedAt).Where(at => at is not null).Min();
        var (map, used) = await UsesAsync(projectId, structure, disk, seeds, inside.Contains, found.Members, indexedAt, notes, ct);
        var (impact, reason, complete) = await ImpactAsync(projectId, _ => (seeds, dropped), inside.Contains, "não vale: o módulo não tem arquivo que o mapa leia", ct);
        return new RegionFacts(name, header, map with { Withheld = barred + map.Withheld }, impact, reason, ModuleSeeds, notes, Complete: used && complete);
    }

    private async Task<RegionFacts?> KnowledgeFactsAsync(string projectId, string id, ProjectIndexSearch search, ProjectStructureMap structure,
        IProjectFiles disk, CancellationToken ct)
    {
        const string header = "Sobre um conhecimento aprovado deste projeto.";
        if (sources?.Knowledge is not { } registry)
            return new RegionFacts("knowledge", header, NoRelations, null, null, AnchorSeeds, ["O registro de conhecimento não está disponível nesta montagem do motor."]);
        var entry = registry.Get(projectId, id) ?? throw new EngineException("INVALID_ARGUMENT", "O conhecimento pedido não existe neste projeto.");

        var anchors = entry.Anchors.Select(anchor => anchor.Path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var files = anchors.Where(disk.FileExists).ToList();
        var folders = anchors.Where(path => !disk.FileExists(path) && disk.DirectoryExists(path)).ToList();
        var allowed = Allowed(disk, files);
        var barred = files.Count - allowed.Count;
        var cited = anchors.Where(path => allowed.Contains(path) || folders.Contains(path)).ToList();
        var notes = new List<string>();
        if (anchors.Count - cited.Count - barred is > 0 and var gone)
            notes.Add($"{gone} {(gone == 1 ? "âncora não existe" : "âncoras não existem")} mais no projeto.");

        if (cited.Count == 0)
            return new RegionFacts("knowledge", header, NoRelations with { Withheld = barred }, null, null, AnchorSeeds,
                [.. notes, "Nenhum arquivo ancorado pode ser lido hoje: não há o que o mapa dizer."]);

        var probe = await search.RelationsAsync(workspace, projectId, cited[0], ct);
        if (!probe.Indexed) return null;

        var seeds = cited.Where(allowed.Contains).Where(ReachRequest.IsSeed).ToList();
        var dropped = 0;
        foreach (var folder in folders)
        {
            var (found, over) = FolderSeeds(disk, folder);
            seeds.AddRange(found);
            dropped += over;
        }
        seeds = [.. seeds.Distinct(StringComparer.Ordinal)];
        dropped += Math.Max(0, seeds.Count - ProjectStructureMap.MaxPaths);
        seeds = [.. seeds.Take(ProjectStructureMap.MaxPaths)];
        bool Inside(string path) => allowed.Contains(path) || folders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal));

        var listed = string.Join(", ", cited.Take(MaxAnchorsShown).Select(path => $"`{Cleaned(path, 140)}`"));
        var more = cited.Count > MaxAnchorsShown ? $" e mais {cited.Count - MaxAnchorsShown}" : "";
        var (map, used) = await UsesAsync(projectId, structure, disk, seeds, Inside, cited.Count, probe.IndexedAt, notes, ct);
        var (impact, reason, complete) = await ImpactAsync(projectId, _ => (seeds, dropped), Inside, "não vale: as âncoras não têm arquivo de código que o mapa leia", ct);
        return new RegionFacts("knowledge", $"{header}\nEle está ancorado em: {listed}{more}.", map with { Withheld = barred + map.Withheld }, impact, reason,
            AnchorSeeds, notes, Complete: used && complete);
    }

    // O que um conjunto de arquivos usa, do lado de fora dele: cada vizinho uma vez, com quantos arquivos do conjunto falam com ele.
    private async Task<(IndexRelations Map, bool Answered)> UsesAsync(string projectId, ProjectStructureMap structure, IProjectFiles disk, IReadOnlyList<string> seeds,
        Func<string, bool> inside, int members, DateTimeOffset? indexedAt, List<string> notes, CancellationToken ct)
    {
        var empty = new IndexRelations(true, members, false, [], 0, indexedAt);
        if (seeds.Count == 0) return (empty, true);
        if (await structure.DependsAsync(projectId, seeds, ct) is not { } depends)
        {
            notes.Add("O mapa não respondeu o que o foco usa.");
            return (empty, false);
        }

        var grouped = depends.Values.SelectMany(items => items).Where(item => !inside(item.Path))
            .GroupBy(item => (item.Path, item.Kind))
            .Select(group => new IndexedRelation(group.Key.Path, group.Key.Kind, "out", group.Count()))
            .OrderByDescending(item => item.Via).ThenBy(item => item.Path, StringComparer.Ordinal).ToList();
        var allowed = Allowed(disk, grouped.Select(item => item.Path));
        var relations = grouped.Where(item => allowed.Contains(item.Path)).ToList();
        return (empty with { Relations = relations, Withheld = grouped.Count - relations.Count }, true);
    }

    private static HashSet<string> Allowed(IProjectFiles disk, IEnumerable<string> paths) =>
        KnowledgeSources.EvaluatePaths(disk, paths).Where(item => item.Reason == KnowledgeSources.Exclusion.None).Select(item => item.Path)
            .ToHashSet(StringComparer.Ordinal);

    private FocusText Write(RegionFacts facts)
    {
        var map = facts.Map;
        var spots = new List<string>();
        var direct = new List<string>();
        var tests = new List<string>();
        var far = new List<string>();
        var related = new List<string>();
        var notes = new List<string>();
        var usesCount = map.Relations.Count(relation => relation.Direction == "out");
        string? uses = null;

        if (facts.Impact is { } impact)
        {
            var section = Section(facts.Label, map, impact,
                new ImpactRoom(facts.Header.Length + FocusFrameChars, MaxFocusTextChars, text => text.Length + 3, FocusSpotChars, "fora deste texto"));
            spots.AddRange(section.Spots.Select(item => item.Text["Ponto cego: ".Length..]));
            direct.AddRange(section.Direct.Select(item => item.Text));
            tests.AddRange(section.Tests.Select(item => item.Text));
            far.AddRange(section.Far.Select(item => item.Text));
            uses = section.Uses?.Text;
            notes.Add($"O mapa segue quem depende do foco até {impact.Reach.Depth} saltos e o que o foco usa em um: é uma aproximação, não análise de chamadas. " +
                      "A força (strong, probable, possible) é uma faixa, não uma probabilidade.");
        }
        else if (facts.Reason is not null && facts.KnowsUsers)
        {
            var fallback = Direct(facts.Label, map, facts.Reason, false);
            related.AddRange(fallback.Items.Select(item => item.Text));
            notes.AddRange(fallback.Limitations);
        }
        else if (facts.Reason is not null)
        {
            // De um módulo ou de um conhecimento o mapa em volta só diz o que o foco usa: quem depende dele não foi perguntado a mais ninguém.
            notes.Add($"Sem o resumo de impacto, que {facts.Reason}: este texto não diz quem depende do foco. Não conclua que ninguém usa.");
            if (Group(facts.Label, "O que o foco usa", "dependencies", map, map.Relations) is { } used) related.Add(used.Text);
        }
        notes.AddRange(facts.Notes);
        // O caminho das relações diretas já diz o que ficou de fora pelas regras.
        if (!(facts.Impact is null && facts.Reason is not null && facts.KnowsUsers) && Withheld(map, facts.Impact) is { } withheld) notes.Add(withheld);

        int Omitted() => facts.Impact is { } shownImpact
            ? Math.Max(0, shownImpact.Total - direct.Count - far.Count) + Math.Max(0, shownImpact.TestsTotal - tests.Count)
              + (uses is null ? usesCount : Math.Max(0, usesCount - MaxRelationPaths))
            : 0;

        string Render()
        {
            var text = new StringBuilder(facts.Header).Append('\n');
            void Block(string? title, IReadOnlyList<string> lines)
            {
                if (lines.Count == 0) return;
                text.Append('\n');
                if (title is not null) text.Append(title).Append('\n');
                foreach (var line in lines) text.Append("- ").Append(line).Append('\n');
            }

            if (facts.Impact is { } summarized)
                text.Append('\n').Append(Summary(summarized, direct.Count + far.Count, tests.Count, facts.Words)).Append('\n');
            Block("Quem depende direto:", direct);
            Block("Testes a rodar:", tests);
            Block(null, uses is null ? [] : [uses]);
            Block("Quem depende por mais de um salto:", far);
            Block(null, related);
            Block("Pontos cegos:", spots);
            var omitted = Omitted();
            Block("Limites:", omitted == 0 ? notes
                : [.. notes, $"{omitted} {(omitted == 1 ? "arquivo ligado ao foco não coube" : "arquivos ligados ao foco não couberam")} neste texto."]);
            return text.Append('\n').Append(FocusQuestion).ToString();
        }

        // A estimativa do que não é lista pode errar para menos: o teto vale sobre o texto pronto, e sai primeiro o que está mais longe do foco.
        var result = Render();
        while (result.Length > MaxFocusTextChars)
        {
            if (far.Count > 0) far.RemoveAt(far.Count - 1);
            else if (uses is not null) uses = null;
            else if (tests.Count > ReservedOfEach) tests.RemoveAt(tests.Count - 1);
            else if (direct.Count > ReservedOfEach) direct.RemoveAt(direct.Count - 1);
            else if (tests.Count > 0) tests.RemoveAt(tests.Count - 1);
            else if (direct.Count > 0) direct.RemoveAt(direct.Count - 1);
            else if (related.Count > 0) related.RemoveAt(related.Count - 1);
            else if (spots.Count > 0) spots.RemoveAt(spots.Count - 1);
            else
            {
                result = $"{result[..(MaxFocusTextChars - FocusQuestion.Length - 3)].TrimEnd()}…\n\n{FocusQuestion}";
                break;
            }
            result = Render();
        }

        return new FocusText(KnowledgeMapStates.Read, result, result.Length, MaxFocusTextChars, tokenizers.For(null, null).Count(result), Omitted(), spots, notes, facts.Complete);
    }
}
