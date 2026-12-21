using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Tests.Support;

/// <summary>
/// O impacto de um salto como era antes da travessia (a pergunta <c>graph.dependents</c> do mapa, uma lista por arquivo), copiado do código de
/// antes da entrega 4.6, sem usar nada que ela tenha mexido além do cliente do mapa. É a régua do teste de equivalência: o caminho padrão novo, que
/// passa pelo <c>reach</c>, tem de devolver o mesmo que este, dependente a dependente, linha a linha e na mesma ordem.
/// </summary>
internal static partial class LegacyImpact
{
    private const int MaxDefinitions = 5;
    private const int MaxLinesPerFile = 3;
    private const int MaxLineChars = 160;
    private const int MentionsAsked = 10;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly HashSet<string> GenericStems = new(StringComparer.OrdinalIgnoreCase) { "index", "main", "mod", "__init__", "lib" };
    private static readonly HashSet<string> UnmappedExtensions = new(StringComparer.OrdinalIgnoreCase) { "go", "rb", "php", "rs", "sql" };

    public static async Task<ImpactReport> AnalyzeAsync(
        IProjectFilesFactory files, IKnowledgeSearchRuntime runtime, string indexRoot, ProjectIndexSearch? mentions, WorkspaceAuthorizer workspace, string projectId,
        string target, int limit, CancellationToken ct)
    {
        var disk = files.Open(workspace.RequireRoot(projectId));
        var wanted = target.Trim().Replace('\\', '/');
        while (wanted.StartsWith("./", StringComparison.Ordinal)) wanted = wanted[2..];
        var map = new ProjectStructureMap(runtime, indexRoot);
        var limitations = new List<string>();
        var withheld = 0;
        string mode, name;
        IReadOnlyList<ImpactDefinition> definitions;

        if (wanted.Contains('/') || FileExtension().IsMatch(wanted))
        {
            if (KnowledgeSources.EvaluatePaths(disk, [wanted])[0].Reason != KnowledgeSources.Exclusion.None)
                return await map.SummaryAsync(projectId, ct) is null
                    ? NotIndexed()
                    : Nothing(true, $"O arquivo '{wanted}' não existe no projeto ou saiu das regras de conhecimento dele.");
            mode = ImpactModes.File;
            name = Path.GetFileNameWithoutExtension(wanted);
            definitions = [new ImpactDefinition(wanted, 1, null)];
        }
        else
        {
            if (await map.DefinitionsAsync(projectId, [wanted], ct) is not { } declared) return NotIndexed();
            var allowed = KnowledgeSources.EvaluatePaths(disk, declared.Select(item => item.Path)).Where(item => item.Reason == KnowledgeSources.Exclusion.None)
                .Select(item => item.Path).ToHashSet(StringComparer.Ordinal);
            var kept = declared.Where(item => allowed.Contains(item.Path)).ToList();
            withheld += declared.Count - kept.Count;
            if (kept.Count == 0)
                return Nothing(true, $"Nenhum arquivo do projeto declara '{wanted}' no índice. Procure o nome por texto com spock_search_project; se ele existe, o índice pode estar defasado.", withheld);
            mode = ImpactModes.Symbol;
            name = wanted[(wanted.LastIndexOf('.') + 1)..];
            definitions = [.. kept.Select(item => new ImpactDefinition(item.Path, item.Line, item.Heading.Length > 0 ? item.Heading : null))];
        }

        var defPaths = definitions.Select(item => item.Path).Distinct(StringComparer.Ordinal).Take(MaxDefinitions).ToList();
        var defSet = defPaths.ToHashSet(StringComparer.Ordinal);
        var distinctDefinitions = definitions.Select(item => item.Path).Distinct(StringComparer.Ordinal).Count();
        if (distinctDefinitions > MaxDefinitions) limitations.Add($"Só os {MaxDefinitions} primeiros dos {distinctDefinitions} arquivos que declaram o nome entram na análise.");
        if (defPaths.Count > 1) limitations.Add($"'{name}' é declarado em {defPaths.Count} arquivos; nomes iguais não são distinguidos, então os dependentes somam todos.");
        if (defPaths.Select(Extension).Where(UnmappedExtensions.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } unmapped)
            limitations.Add($"O mapa não lê {string.Join(", ", unmapped.Select(ext => "." + ext))}: as relações dessa linguagem não existem no índice, e só aparecem as menções por texto.");

        var kinds = new Dictionary<string, string>(StringComparer.Ordinal);
        if (await map.DependentsAsync(projectId, defPaths, ct) is { } byFile)
        {
            foreach (var entry in byFile.Values)
            {
                if (entry.Cut) limitations.Add($"O índice guarda só os primeiros {ProjectStructureMap.MaxDependents} dependentes de um arquivo: há mais do que a lista mostra.");
                foreach (var item in entry.Items.Where(item => !defSet.Contains(item.Path)))
                    kinds[item.Path] = kinds.TryGetValue(item.Path, out var seen) && Rank(seen) <= Rank(item.Kind) ? seen : item.Kind;
            }
        }
        else
            limitations.Add("O mapa estrutural não respondeu: só há menções por texto.");

        var evaluated = KnowledgeSources.EvaluatePaths(disk, kinds.Keys).Where(item => item.Reason == KnowledgeSources.Exclusion.None)
            .ToDictionary(item => item.Path, StringComparer.Ordinal);
        withheld += kinds.Count - evaluated.Count;
        var ordered = evaluated.Keys.OrderBy(path => Rank(kinds[path])).ThenBy(path => path, StringComparer.Ordinal).ToList();
        var shown = new List<ImpactDependent>();
        var scan = GenericStems.Contains(name) && mode == ImpactModes.File ? null : Word(name);
        if (scan is null) limitations.Add($"O nome do arquivo ('{name}') é genérico demais para procurar linhas: os dependentes saem sem linha.");
        foreach (var path in ordered.Take(limit))
            shown.Add(new ImpactDependent(path, kinds[path], scan is null ? [] : Lines(evaluated[path].Text, scan)));

        var total = ordered.Count;
        var hasMentions = false;
        if (mentions is not null && shown.Count < limit && scan is not null && name.Length >= 3)
        {
            var result = await mentions.ProbeAsync(workspace, projectId, name, MentionsAsked, [], ct);
            var found = new List<ImpactDependent>();
            var seenPaths = new HashSet<string>(StringComparer.Ordinal);
            var stale = 0;
            var related = kinds.Keys.ToHashSet(StringComparer.Ordinal);
            foreach (var hit in result.Delivered.Where(hit => hit.Kind == IndexedHitKind.File && !defSet.Contains(hit.Path) && !related.Contains(hit.Path)))
            {
                if (!seenPaths.Add(hit.Path)) continue;
                if (hit.Stale)
                {
                    stale++;
                    continue;
                }
                if (Lines(hit.Body, scan, hit.StartLine) is { Count: > 0 } lines) found.Add(new ImpactDependent(hit.Path, ImpactKinds.Mention, lines));
            }
            hasMentions = found.Count > 0;
            total += found.Count;
            shown.AddRange(found.Take(limit - shown.Count));
            if (stale > 0) limitations.Add($"{stale} arquivo(s) com menção ficaram de fora porque mudaram depois da indexação: a linha do índice podia estar errada.");
        }

        limitations.Insert(0, FakeMap.Approximation);
        if (scan is not null)
            limitations.Insert(1, mode == ImpactModes.File
                ? $"Como o alvo é um arquivo, as linhas são onde o nome dele ('{name}') aparece como palavra inteira; quem o usa por outro nome declarado nele sai sem linha."
                : $"As linhas são do arquivo no disco agora, onde '{name}' aparece como palavra inteira (até {MaxLinesPerFile} por arquivo). Arquivo sem linha: o mapa o liga por outro nome declarado nele, ou ele mudou depois da indexação.");
        if (hasMentions) limitations.Add("Itens 'mention' vêm da busca por texto, só pela palavra inteira: mostram que o nome aparece no arquivo, não que o código o usa.");
        if (ordered.Count == 0)
            limitations.Add($"Nenhum arquivo do mapa depende de '{name}'. Isso não prova que ninguém usa: confirme com spock_search_project e lendo o código.");
        if (withheld > 0) limitations.Add($"{withheld} arquivo(s) ligados pelo mapa ficaram de fora: saíram das regras de conhecimento do projeto ou não existem mais.");
        return new ImpactReport(mode, true, definitions, shown, total, withheld, [.. limitations.Distinct(StringComparer.Ordinal)], ImpactReach.NothingSearched("oráculo"));
    }

    private static ImpactReport Nothing(bool indexed, string reason, int withheld = 0) =>
        new(ImpactModes.None, indexed, [], [], 0, withheld, [reason], ImpactReach.NothingSearched("oráculo"));

    private static ImpactReport NotIndexed() => Nothing(false,
        "O índice do projeto ainda não foi montado (ou o motor de busca não respondeu): sem ele não há mapa. No aplicativo, em Conhecimento, 'Atualizar agora' monta o índice.");

    private static IReadOnlyList<ImpactLine> Lines(string? text, Regex word, int offset = 1)
    {
        if (string.IsNullOrEmpty(text)) return [];
        var found = new List<ImpactLine>();
        var number = 0;
        foreach (var raw in text.Split('\n'))
        {
            number++;
            bool hit;
            try
            {
                hit = word.IsMatch(raw);
            }
            catch (RegexMatchTimeoutException)
            {
                continue;
            }
            if (!hit) continue;
            var line = raw.Trim();
            found.Add(new ImpactLine(offset + number - 1, line.Length <= MaxLineChars ? line : line[..MaxLineChars] + "..."));
            if (found.Count == MaxLinesPerFile) break;
        }
        return found;
    }

    private static Regex Word(string name) => new($@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}_])", RegexOptions.CultureInvariant, MatchTimeout);

    private static int Rank(string kind) => kind switch { MapKinds.Uses => 0, MapKinds.Imports => 1, MapKinds.Tests => 2, _ => 3 };

    private static string Extension(string path) => path.Contains('.') ? path[(path.LastIndexOf('.') + 1)..] : "";

    [GeneratedRegex(@"\.(cs|ts|tsx|js|jsx|mjs|cjs|py|java|kt|go|rb|php|rs|swift|c|h|cpp|hpp|vue|sql|md|json|ya?ml|tf|sh|ps1)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileExtension();
}
