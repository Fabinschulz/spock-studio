using System.Text;
using Mariliz.Application.Context;

namespace Mariliz.Application.Mcp;

/// <summary>
/// O texto de <c>spock_impact</c>, o que o modelo lê: cabeçalho, um bloco por arquivo, o corte da travessia, os pontos cegos e os limites. Só formata o
/// <see cref="ImpactReport"/>; o orçamento de caracteres e a ordem em que o corte tira os blocos são de <see cref="ImpactTool"/>.
/// </summary>
internal static class ImpactText
{
    // O espaço que os pontos cegos podem ocupar no texto (o JSON leva todos): uma lista longa de arquivos iguais empurraria os dependentes para fora.
    private const int MaxBlindSpotChars = 2400;
    private const int MaxFilesPerBlindSpot = 3;
    public const string TestsHeading = "## Testes a rodar";

    public static string Header(string target, string projectName, ImpactReport report)
    {
        var header = new StringBuilder($"# Impacto de {Quoted(target)} · {projectName}\n");
        if (report.Mode == ImpactModes.None)
            return header.Append(report.Indexed ? "Nada no índice responde a esse alvo." : "O projeto ainda não tem índice.").ToString();
        header.Append("Declarado em: ")
            .Append(string.Join("; ", report.Definitions.Take(5).Select(item => item.Line > 1 || report.Mode == ImpactModes.Symbol ? $"{item.Path}:{item.Line}" : item.Path)))
            .Append('\n');
        var depth = report.Reach.Depth > 1 ? $" em até {report.Reach.Depth} saltos (a força do caminho vai entre parênteses)" : "";
        return header.Append(report.Dependents.Count == 0 && report.Reach.Tests.Count == 0
            ? "Nenhum arquivo dependente achado."
            : $"{report.Total} arquivo(s) dependente(s) achado(s){depth}; linhas lidas do arquivo no disco.").ToString();
    }

    public static string Block(ImpactDependent item)
    {
        var text = new StringBuilder($"- {item.Path} [{item.Kind}]");
        if (item.Way is { } way)
        {
            text.Append(way.Distance > 1 ? $" ({way.Strength}, {way.Distance} saltos)" : $" ({way.Strength})");
            if (way.Route.Count > 2) text.Append(" via ").Append(string.Join(" > ", way.Route.Skip(1).Take(way.Route.Count - 2)));
            if (way.Candidates.Count > 0)
                text.Append($"\n    chave ambígua, não atravessada; pode ser: {string.Join(", ", way.Candidates)}{(way.CandidatesTotal > way.Candidates.Count ? $" (e mais {way.CandidatesTotal - way.Candidates.Count})" : "")}");
        }
        return text.Append(string.Concat(item.Lines.Select(line => $"\n    L{line.Line}: {line.Text}"))).ToString();
    }

    /// <summary>O que os tetos da travessia tiraram, ou vazio quando nada foi cortado.</summary>
    public static string Travel(ReachCut cut) =>
        cut.Omitted == 0
            ? ""
            : $"[A travessia viu {cut.Omitted} arquivo(s) a mais e não os mostrou pelos tetos" +
              $"{(cut.ByDepth.Count > 0 ? $" por salto ({string.Join(", ", cut.ByDepth.Select(step => $"salto {step.Depth}: {step.Omitted}"))})" : "")}" +
              $"{(cut.ByTotal > 0 ? $"{(cut.ByDepth.Count > 0 ? " e" : "")} pelo teto total ({cut.ByTotal})" : "")}; saem primeiro os de menor força.]";

    // A frase de aproximação já abre os limites: repeti-la aqui gastaria texto à toa.
    public static string BlindSpots(IReadOnlyList<ReachBlindSpot> spots)
    {
        var lines = new List<string>();
        foreach (var group in spots.Where(spot => spot.Kind != BlindSpotKinds.Approximation).GroupBy(spot => (spot.Kind, spot.Detail)))
        {
            var files = group.Where(ImpactVisibility.IsAboutFile).Select(spot => spot.Where!).ToList();
            if (files.Count == 0)
                lines.AddRange(group.Select(spot => spot.Where is { Length: > 0 } language ? $"- [{language}] {spot.Detail}" : $"- {spot.Detail}"));
            else
                lines.Add($"- {group.Key.Detail} Arquivos: {string.Join(", ", files.Take(MaxFilesPerBlindSpot))}{(files.Count > MaxFilesPerBlindSpot ? $" e mais {files.Count - MaxFilesPerBlindSpot}" : "")}.");
        }
        var text = new StringBuilder("## Pontos cegos");
        var shown = 0;
        foreach (var line in lines)
        {
            if (text.Length + 1 + line.Length > MaxBlindSpotChars) break;
            text.Append('\n').Append(line);
            shown++;
        }
        if (shown < lines.Count) text.Append($"\n- Mais {lines.Count - shown} ponto(s) cego(s) só no JSON de saída (blindSpots).");
        return text.ToString();
    }

    public static string Limits(IReadOnlyList<string> limitations) => $"## Limites\n{string.Join("\n", limitations.Select(item => $"- {item}"))}";

    private static string Quoted(string target) => target.Length <= 80 ? $"`{target}`" : $"`{target[..80]}...`";
}
