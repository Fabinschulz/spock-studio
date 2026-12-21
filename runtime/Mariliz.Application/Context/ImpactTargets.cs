using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

/// <summary>O alvo do impacto já resolvido: os arquivos que viram sementes da travessia e o que se sabe do nome.</summary>
/// <param name="Seeds">Os arquivos que declaram o alvo (até <see cref="ImpactTargets.MaxDefinitions"/>), cada um uma vez.</param>
/// <param name="Limitations">O que já se sabe dizer antes da travessia (nome declarado em vários arquivos, linguagem que o mapa não lê).</param>
/// <param name="Withheld">Arquivos que declaram o nome e saíram das regras de conhecimento de agora.</param>
internal sealed record ImpactTarget(string Mode, string Name, IReadOnlyList<ImpactDefinition> Definitions, IReadOnlyList<string> Seeds, IReadOnlyList<string> Limitations, int Withheld);

/// <summary>Ou o alvo resolvido, ou o relatório que já responde (sem índice, arquivo que não existe, nome que ninguém declara).</summary>
internal readonly record struct ImpactTargetResolution(ImpactTarget? Target, ImpactReport? Early);

/// <summary>
/// Do que o usuário escreveu ao que a travessia recebe: confere se o alvo serve, normaliza o caminho e, para um nome de código, acha os arquivos
/// que o declaram (o símbolo vira esses arquivos: a travessia é por arquivo). Só lê o índice e o disco.
/// </summary>
internal static partial class ImpactTargets
{
    public const int MaxDefinitions = 5;

    // As linguagens de código que o mapa guarda mas não sabe ligar (knowledge.structure.UNMAPPED_EXTENSIONS).
    private static readonly HashSet<string> UnmappedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        "go", "rb", "php", "rs", "swift", "c", "h", "cpp", "cc", "hpp", "scala", "lua", "sh", "ps1", "sql", "html", "css", "scss", "vue",
        "svelte", "tf", "vb", "fs", "ex", "exs", "clj", "r", "pl"
    };

    /// <summary>O motivo de o alvo não servir, ou nulo quando é um arquivo do projeto ou um nome de código.</summary>
    public static string? Check(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return "Informe 'target': um arquivo do projeto (src/Loja/Frete.cs) ou um nome de código (Frete).";
        var wanted = Normalize(target);
        if (wanted.Length > ProjectImpact.MaxTarget) return $"'target' passa de {ProjectImpact.MaxTarget} caracteres.";
        if (LooksLikeFile(wanted))
            return wanted.Split('/').Any(part => part is ".." or "") || wanted.Contains(':') || wanted.Any(char.IsControl)
                ? "'target' precisa ser um caminho relativo à raiz do projeto, com '/', sem '..'."
                : null;
        return SymbolName().IsMatch(wanted) ? null : "'target' precisa ser um caminho de arquivo do projeto ou um nome de código (letras, números, '_' e '.').";
    }

    public static string Normalize(string target)
    {
        var wanted = target.Trim().Replace('\\', '/');
        while (wanted.StartsWith("./", StringComparison.Ordinal)) wanted = wanted[2..];
        return wanted;
    }

    // Um caminho tem pasta, ou termina numa extensão de arquivo conhecida: "Frete.cs" é o arquivo, não o membro "cs" de "Frete".
    public static bool LooksLikeFile(string wanted) => wanted.Contains('/') || FileExtension().IsMatch(wanted);

    public static async Task<ImpactTargetResolution> ResolveAsync(IProjectFiles disk, ProjectStructureMap map, string projectId, string wanted, CancellationToken ct)
    {
        if (LooksLikeFile(wanted))
        {
            if (KnowledgeSources.EvaluatePaths(disk, [wanted])[0].Reason != KnowledgeSources.Exclusion.None)
                return new(null, await NotFoundAsync(map, projectId, $"O arquivo '{wanted}' não existe no projeto ou saiu das regras de conhecimento dele.", ct));
            return new(Describe(ImpactModes.File, Path.GetFileNameWithoutExtension(wanted), [new ImpactDefinition(wanted, 1, null)], 0), null);
        }

        if (await map.DefinitionsAsync(projectId, [wanted], ct) is not { } declared) return new(null, NotIndexed());
        var allowed = KnowledgeSources.EvaluatePaths(disk, declared.Select(item => item.Path)).Where(item => item.Reason == KnowledgeSources.Exclusion.None)
            .Select(item => item.Path).ToHashSet(StringComparer.Ordinal);
        var kept = declared.Where(item => allowed.Contains(item.Path)).ToList();
        var withheld = declared.Count - kept.Count;
        if (kept.Count == 0)
            return new(null, new ImpactReport(ImpactModes.None, true, [], [], 0, withheld,
                [$"Nenhum arquivo do projeto declara '{wanted}' no índice. Procure o nome por texto com spock_search_project; se ele existe, o índice pode estar defasado."],
                ImpactReach.NothingSearched($"Nenhum arquivo do projeto declara '{wanted}' no índice: nada foi procurado.")));
        var definitions = kept.Select(item => new ImpactDefinition(item.Path, item.Line, item.Heading.Length > 0 ? item.Heading : null)).ToList();
        return new(Describe(ImpactModes.Symbol, wanted[(wanted.LastIndexOf('.') + 1)..], definitions, withheld), null);
    }

    private static ImpactTarget Describe(string mode, string name, IReadOnlyList<ImpactDefinition> definitions, int withheld)
    {
        var seeds = definitions.Select(item => item.Path).Distinct(StringComparer.Ordinal).ToList();
        var limitations = new List<string>();
        if (seeds.Count > MaxDefinitions) limitations.Add($"Só os {MaxDefinitions} primeiros dos {seeds.Count} arquivos que declaram o nome entram na análise.");
        seeds = [.. seeds.Take(MaxDefinitions)];
        if (seeds.Count > 1) limitations.Add($"'{name}' é declarado em {seeds.Count} arquivos; nomes iguais não são distinguidos, então os dependentes somam todos.");
        if (seeds.Select(Extension).Where(UnmappedExtensions.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList() is { Count: > 0 } unmapped)
            limitations.Add($"O mapa não lê {string.Join(", ", unmapped.Select(ext => "." + ext))}: as relações dessa linguagem não existem no índice, e só aparecem as menções por texto.");
        return new ImpactTarget(mode, name, definitions, seeds, limitations, withheld);
    }

    private static async Task<ImpactReport> NotFoundAsync(ProjectStructureMap map, string projectId, string reason, CancellationToken ct) =>
        await map.SummaryAsync(projectId, ct) is null ? NotIndexed() : new ImpactReport(ImpactModes.None, true, [], [], 0, 0, [reason], ImpactReach.NothingSearched(reason));

    private static ImpactReport NotIndexed()
    {
        const string reason = "O índice do projeto ainda não foi montado (ou o motor de busca não respondeu): sem ele não há mapa. No aplicativo, em Conhecimento, 'Atualizar agora' monta o índice.";
        return new ImpactReport(ImpactModes.None, false, [], [], 0, 0, [reason], ImpactReach.NothingSearched(reason));
    }

    private static string Extension(string path) => path.Contains('.') ? path[(path.LastIndexOf('.') + 1)..] : "";

    [GeneratedRegex(@"^[\p{L}_][\p{L}\p{N}_]*(\.[\p{L}_][\p{L}\p{N}_]*)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SymbolName();

    [GeneratedRegex(@"\.(cs|ts|tsx|js|jsx|mjs|cjs|py|java|kt|go|rb|php|rs|swift|c|h|cpp|hpp|vue|sql|md|json|ya?ml|tf|sh|ps1)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FileExtension();
}
