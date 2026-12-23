using System.Text;
using Mariliz.Application.Context;

namespace Mariliz.Application.Mcp;

/// <param name="Lines">Uma linha por item, na ordem em que o corte as tira (de trás para a frente).</param>
internal sealed record BrainSection(string Title, IReadOnlyList<string> Lines);

/// <summary>O texto das ferramentas do cérebro que respondem em várias listas: o orçamento é repartido entre elas e o rodapé nunca é cortado.</summary>
internal static class BrainSections
{
    private const int MaxBlindSpotChars = 1400;
    private const int MaxLimitChars = 170;

    /// <summary>
    /// Quantas linhas de cada seção cabem em <paramref name="room"/>. Uma linha por seção a cada rodada: a primeira lista longa não empurra as
    /// outras para fora.
    /// </summary>
    public static int[] Fit(IReadOnlyList<BrainSection> sections, int room)
    {
        var taken = new int[sections.Count];
        var used = 0;
        for (var round = 0; ; round++)
        {
            var any = false;
            for (var index = 0; index < sections.Count; index++)
            {
                var section = sections[index];
                if (taken[index] != round || round >= section.Lines.Count) continue;
                var cost = section.Lines[round].Length + 1 + (round == 0 ? section.Title.Length + 2 : 0);
                if (used + cost > room) continue;
                used += cost;
                taken[index]++;
                any = true;
            }
            if (!any) return taken;
        }
    }

    public static void Append(StringBuilder text, IReadOnlyList<BrainSection> sections, IReadOnlyList<int> taken)
    {
        for (var index = 0; index < sections.Count; index++)
        {
            if (taken[index] == 0) continue;
            text.Append("\n\n").Append(sections[index].Title).Append('\n').AppendJoin('\n', sections[index].Lines.Take(taken[index]));
        }
    }

    public static string Tail(IReadOnlyList<ReachBlindSpot> spots, IReadOnlyList<string> limitations, int withheld)
    {
        var parts = new List<string>();
        if (withheld > 0) parts.Add($"[{withheld} item(ns) ficaram de fora: saíram das regras de conhecimento do projeto ou não existem mais.]");
        var blind = ImpactRendering.BlindSpots(spots, MaxBlindSpotChars);
        if (blind.Length > 0) parts.Add(blind);
        if (limitations.Count > 0)
            parts.Add($"## Limites\n{string.Join("\n", limitations.Distinct(StringComparer.Ordinal).Select(item => $"- {(item.Length <= MaxLimitChars ? item : item[..(MaxLimitChars - 1)].TrimEnd() + "…")}"))}");
        return string.Join("\n\n", parts);
    }
}
