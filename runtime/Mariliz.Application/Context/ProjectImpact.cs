using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

public static class ImpactModes
{
    /// <summary>O alvo é um nome de código (classe, função, membro): o motor achou onde ele é declarado.</summary>
    public const string Symbol = "symbol";

    /// <summary>O alvo é um arquivo do projeto.</summary>
    public const string File = "file";

    /// <summary>Nada no índice responde ao alvo.</summary>
    public const string None = "none";
}

public static class ImpactKinds
{
    /// <summary>Não vem do mapa: é um arquivo em que a busca por texto achou o nome inteiro.</summary>
    public const string Mention = "mention";
}

/// <param name="Line">Linha do arquivo no disco, de 1 em diante.</param>
public sealed record ImpactLine(int Line, string Text);

/// <param name="Kind"><c>uses</c>, <c>imports</c>, <c>tests</c> (do mapa) ou <c>mention</c> (da busca por texto).</param>
/// <param name="Lines">Onde o nome aparece no arquivo; vazio quando o mapa liga o arquivo por outro nome ou ele mudou depois da indexação.</param>
public sealed record ImpactDependent(string Path, string Kind, IReadOnlyList<ImpactLine> Lines);

public sealed record ImpactDefinition(string Path, int Line, string? Heading);

/// <param name="Mode">Um de <see cref="ImpactModes"/>.</param>
/// <param name="Indexed">O projeto tem índice (e o motor respondeu).</param>
/// <param name="Total">Quantos dependentes distintos a análise achou, antes do limite.</param>
/// <param name="Withheld">Arquivos que o mapa liga e que saíram das regras de conhecimento de agora ou não existem mais.</param>
public sealed record ImpactReport(
    string Mode, bool Indexed, IReadOnlyList<ImpactDefinition> Definitions, IReadOnlyList<ImpactDependent> Dependents, int Total, int Withheld,
    IReadOnlyList<string> Limitations);

/// <summary>
/// Quem é afetado se um arquivo ou um nome de código mudar: os arquivos que dependem dele pelo mapa estrutural do índice, com a linha em
/// que o nome aparece (lida do arquivo no disco, pelas mesmas regras de conhecimento da busca) e, como complemento, os arquivos em que a
/// busca por texto acha o nome inteiro. Só lê. Não é análise de chamadas: o relatório diz o que o mapa não vê.
/// </summary>
public sealed partial class ProjectImpact(IProjectFilesFactory files, IKnowledgeSearchRuntime runtime, string indexRoot, ProjectIndexSearch? mentions = null)
{
    public const int DefaultLimit = 15;
    public const int MaxLimit = 30;
    public const int MaxTarget = 200;
    public const int MaxLinesPerFile = 3;
    public const int MaxLineChars = 160;
    private const int MaxDefinitions = 5;
    private const int MentionsAsked = 10;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    // Um arquivo com este nome não diz nada ao procurar linhas: "index" aparece em todo lugar.
    private static readonly HashSet<string> GenericStems = new(StringComparer.OrdinalIgnoreCase) { "index", "main", "mod", "__init__", "lib" };

    // As linguagens de código que o mapa guarda mas não sabe ligar (knowledge.structure.UNMAPPED_EXTENSIONS).
    private static readonly HashSet<string> UnmappedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "go", "rb", "php", "rs", "swift", "c", "h", "cpp", "cc", "hpp", "scala", "dart", "lua", "sh", "ps1", "sql", "html", "css", "scss", "vue",
        "svelte", "tf", "vb", "fs", "ex", "exs", "clj", "r", "pl"
    };

    /// <summary>O motivo de o alvo não servir, ou nulo quando é um arquivo do projeto ou um nome de código.</summary>
    public static string? Check(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return "Informe 'target': um arquivo do projeto (src/Loja/Frete.cs) ou um nome de código (Frete).";
        var wanted = Normalize(target);
        if (wanted.Length > MaxTarget) return $"'target' passa de {MaxTarget} caracteres.";
        if (LooksLikeFile(wanted))
            return wanted.Split('/').Any(part => part is ".." or "") || wanted.Contains(':') || wanted.Any(char.IsControl)
                ? "'target' precisa ser um caminho relativo à raiz do projeto, com '/', sem '..'."
                : null;
        return SymbolName().IsMatch(wanted) ? null : "'target' precisa ser um caminho de arquivo do projeto ou um nome de código (letras, números, '_' e '.').";
    }

    public async Task<ImpactReport> AnalyzeAsync(WorkspaceAuthorizer workspace, string projectId, string target, int limit, CancellationToken ct)
    {
        var disk = files.Open(workspace.RequireRoot(projectId));
        var wanted = Normalize(target);
        var map = new ProjectStructureMap(runtime, indexRoot);
        var limitations = new List<string>();
        var withheld = 0;
        string mode, name;
        IReadOnlyList<ImpactDefinition> definitions;

        if (LooksLikeFile(wanted))
        {
            if (KnowledgeSources.EvaluatePaths(disk, [wanted])[0].Reason != KnowledgeSources.Exclusion.None)
                return await NotFoundAsync(map, projectId, $"O arquivo '{wanted}' não existe no projeto ou saiu das regras de conhecimento dele.", ct);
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
                return new ImpactReport(ImpactModes.None, true, [], [], 0, withheld,
                    [$"Nenhum arquivo do projeto declara '{wanted}' no índice. Procure o nome por texto com spock_search_project; se ele existe, o índice pode estar defasado."]);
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
            var (found, stale) = await MentionsAsync(workspace, projectId, name, scan, defSet, kinds.Keys.ToHashSet(StringComparer.Ordinal), ct);
            hasMentions = found.Count > 0;
            total += found.Count;
            shown.AddRange(found.Take(limit - shown.Count));
            if (stale > 0) limitations.Add($"{stale} arquivo(s) com menção ficaram de fora porque mudaram depois da indexação: a linha do índice podia estar errada.");
        }

        limitations.Insert(0, "O mapa liga arquivos por importação, uso do nome (using, namespace, módulo) e convenção de nome de teste, lido do índice: é uma aproximação, não " +
                              "análise de chamadas. Não vê chamada por reflexão, injeção configurada fora do código, nome montado em texto nem uso entre projetos ou serviços diferentes.");
        if (scan is not null)
            limitations.Insert(1, mode == ImpactModes.File
                ? $"Como o alvo é um arquivo, as linhas são onde o nome dele ('{name}') aparece como palavra inteira; quem o usa por outro nome declarado nele sai sem linha."
                : $"As linhas são do arquivo no disco agora, onde '{name}' aparece como palavra inteira (até {MaxLinesPerFile} por arquivo). Arquivo sem linha: o mapa o liga por outro nome declarado nele, ou ele mudou depois da indexação.");
        if (hasMentions) limitations.Add("Itens 'mention' vêm da busca por texto, só pela palavra inteira: mostram que o nome aparece no arquivo, não que o código o usa.");
        if (ordered.Count == 0)
            limitations.Add($"Nenhum arquivo do mapa depende de '{name}'. Isso não prova que ninguém usa: confirme com spock_search_project e lendo o código.");
        if (withheld > 0) limitations.Add($"{withheld} arquivo(s) ligados pelo mapa ficaram de fora: saíram das regras de conhecimento do projeto ou não existem mais.");
        return new ImpactReport(mode, true, definitions, shown, total, withheld, [.. limitations.Distinct(StringComparer.Ordinal)]);
    }

    private async Task<(IReadOnlyList<ImpactDependent> Found, int Stale)> MentionsAsync(WorkspaceAuthorizer workspace, string projectId, string name, Regex scan,
        IReadOnlySet<string> definitions, IReadOnlySet<string> related, CancellationToken ct)
    {
        var result = await mentions!.ProbeAsync(workspace, projectId, name, MentionsAsked, [], ct);
        var found = new List<ImpactDependent>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var stale = 0;
        foreach (var hit in result.Delivered.Where(hit => hit.Kind == IndexedHitKind.File && !definitions.Contains(hit.Path) && !related.Contains(hit.Path)))
        {
            if (!seen.Add(hit.Path)) continue;
            if (hit.Stale)
            {
                stale++;
                continue;
            }
            if (Lines(hit.Body, scan, hit.StartLine) is { Count: > 0 } lines) found.Add(new ImpactDependent(hit.Path, ImpactKinds.Mention, lines));
        }
        return (found, stale);
    }

    private async Task<ImpactReport> NotFoundAsync(ProjectStructureMap map, string projectId, string reason, CancellationToken ct) =>
        await map.SummaryAsync(projectId, ct) is null ? NotIndexed() : new ImpactReport(ImpactModes.None, true, [], [], 0, 0, [reason]);

    private static ImpactReport NotIndexed() => new(ImpactModes.None, false, [], [], 0, 0,
        ["O índice do projeto ainda não foi montado (ou o motor de busca não respondeu): sem ele não há mapa. No aplicativo, em Conhecimento, 'Atualizar agora' monta o índice."]);

    // Até MaxLinesPerFile linhas em que o nome aparece: um arquivo que o repete dez vezes não precisa de dez linhas. ``offset`` é a linha do texto no arquivo.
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

    private static Regex Word(string name) =>
        new($@"(?<![\p{{L}}\p{{N}}_]){Regex.Escape(name)}(?![\p{{L}}\p{{N}}_])", RegexOptions.CultureInvariant, MatchTimeout);

    private static int Rank(string kind) => kind switch { MapKinds.Uses => 0, MapKinds.Imports => 1, MapKinds.Tests => 2, _ => 3 };

    private static string Normalize(string target)
    {
        var wanted = target.Trim().Replace('\\', '/');
        while (wanted.StartsWith("./", StringComparison.Ordinal)) wanted = wanted[2..];
        return wanted;
    }

    private static string Extension(string path) => path.Contains('.') ? path[(path.LastIndexOf('.') + 1)..] : "";

    // Um caminho tem pasta, ou termina numa extensão de arquivo conhecida: "Frete.cs" é o arquivo, não o membro "cs" de "Frete".
    private static bool LooksLikeFile(string wanted) => wanted.Contains('/') || FileExtension().IsMatch(wanted);

    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{N}_]*(\.[\p{L}_][\p{L}\p{N}_]*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SymbolName();

    [GeneratedRegex(@"\.(cs|ts|tsx|js|jsx|mjs|cjs|py|java|kt|go|rb|php|rs|swift|c|h|cpp|hpp|vue|sql|md|json|ya?ml|tf|sh|ps1)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileExtension();
}
