using System.Text;

namespace Mariliz.Application.Context;

/// <summary>
/// O texto que cada consumidor do impacto do motor mostra por arquivo, pelo corte da travessia e pelos pontos cegos. É uma peça só, usada por
/// <c>spock_impact</c> e pela seção do impacto da revisão, para os dois dizerem a força, a distância e o que o mapa não vê com as mesmas palavras.
/// Só formata: o orçamento de caracteres e a ordem em que o corte tira os blocos são de quem monta o texto final.
/// </summary>
internal static class ImpactRendering
{
    // O espaço que os pontos cegos podem ocupar no texto (o JSON leva todos): uma lista longa de arquivos iguais empurraria os dependentes para fora.
    private const int MaxBlindSpotChars = 2400;
    private const int MaxFilesPerBlindSpot = 3;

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
              $"{(cut.ByTotal > 0 ? $"{(cut.ByDepth.Count > 0 ? " e" : "")} pelo teto total ({cut.ByTotal})" : "")}; saem primeiro os de menor força, com vagas guardadas para testes.]";

    // A frase de aproximação já abre os limites: repeti-la aqui gastaria texto à toa.
    public static string BlindSpots(IReadOnlyList<ReachBlindSpot> spots, int maxChars = MaxBlindSpotChars, string whereRest = "só no JSON de saída (blindSpots)")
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
            if (text.Length + 1 + line.Length > maxChars) break;
            text.Append('\n').Append(line);
            shown++;
        }
        if (shown < lines.Count) text.Append($"\n- Mais {lines.Count - shown} ponto(s) cego(s) {whereRest}.");
        return text.ToString();
    }
}
