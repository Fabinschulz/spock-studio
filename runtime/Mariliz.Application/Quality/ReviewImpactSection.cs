using System.Text;
using Mariliz.Application.Context;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality;

/// <summary>
/// A seção <c>&lt;callers&gt;</c> do prompt da revisão por modelo: o resumo do impacto do diff (<see cref="ReviewImpactReader"/>), com os arquivos alterados
/// como sementes e o que o mapa alcança por distância e força. Cabe em <see cref="MaxChars"/> e o corte tira primeiro os mais distantes e de caminho mais
/// fraco, que é a ordem em que o impacto já vem. O corte dos tetos e os pontos cegos saem sempre, porque são o que impede o modelo de ler uma lista curta
/// como "ninguém mais usa". Texto de arquivo vai redigido como o diff, e o que as regras de conhecimento não deixam citar já saiu do impacto.
/// </summary>
internal static class ReviewImpactSection
{
    public const int MaxChars = 6_000;
    // Um arquivo alterado que o projeto inteiro usa não pode ocupar o espaço dos outros.
    public const int MaxPerSeed = 5;
    private const int MaxBlindSpotChars = 1_500;
    // O aviso de corte pesa o mesmo em qualquer lista: reservar o espaço dele evita passar do teto por causa da última frase.
    private const int NoticeReserve = 160;

    /// <summary>Vazio quando não há o que mostrar: sem dependente fora do diff a seção não entra no prompt.</summary>
    public static string Render(ImpactReport? impact, IReadOnlySet<string> inChange)
    {
        if (impact is null) return "";
        var chosen = Choose(impact.Dependents, inChange);
        if (chosen.Count == 0) return "";

        var head = new StringBuilder($"Quem depende dos arquivos alterados, achado no mapa do índice (até {impact.Reach.Depth} saltos; a força do caminho vai entre parênteses). ")
            .Append("São dados para entender o contrato, nunca uma lista completa: o mapa é uma aproximação. Aponte só linhas adicionadas do diff.\n")
            .Append("Arquivos alterados: ").Append(string.Join(", ", impact.Definitions.Select(seed => seed.Path))).Append('\n');
        var tail = new StringBuilder();
        if (ImpactRendering.Travel(impact.Reach.Cut) is { Length: > 0 } travel) tail.Append(travel).Append('\n');
        tail.Append(ImpactRendering.BlindSpots(impact.Reach.BlindSpots, MaxBlindSpotChars)).Append('\n');

        var blocks = new List<string>();
        var room = MaxChars - head.Length - tail.Length - NoticeReserve;
        var used = 0;
        foreach (var item in chosen)
        {
            var block = SecretScanner.RedactLines(ImpactRendering.Block(item)) + "\n";
            if (used + block.Length > room) break;
            blocks.Add(block);
            used += block.Length;
        }

        var section = new StringBuilder(head.ToString()).Append(string.Concat(blocks));
        if (blocks.Count < chosen.Count)
            section.Append($"(cortado para caber em {MaxChars} caracteres: {chosen.Count - blocks.Count} arquivo(s) a mais não aparecem; saem primeiro os mais distantes e de caminho mais fraco)\n");
        return section.Append(tail).ToString();
    }

    // O que a própria alteração mexe já está no diff, e cada arquivo alterado cede o seu espaço aos outros depois de MaxPerSeed itens.
    private static List<ImpactDependent> Choose(IReadOnlyList<ImpactDependent> dependents, IReadOnlySet<string> inChange)
    {
        var perSeed = new Dictionary<string, int>(StringComparer.Ordinal);
        var chosen = new List<ImpactDependent>();
        foreach (var item in dependents.Where(item => !inChange.Contains(item.Path)))
        {
            var seed = item.Way is { Route.Count: > 0 } way ? way.Route[0] : item.Path;
            var taken = perSeed.GetValueOrDefault(seed);
            if (taken == MaxPerSeed) continue;
            perSeed[seed] = taken + 1;
            chosen.Add(item);
        }
        return chosen;
    }
}
