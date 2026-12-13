namespace Mariliz.Application.Context;

/// <summary>Peças grosseiras da política de contexto (Fase 2 v1) — o agente vê o que entrou ou ficou de fora.</summary>
public static class ContextPieces
{
    public const string Identity = "identity";
    public const string Harness = "harness";
    public const string Connectors = "connectors";
    public const string Lexical = "lexical";
    public const string Brain = "brain";
    public const string Structural = "structural";
    public const string Decisions = "decisions";
    public const string Management = "management";
    public const string Infrastructure = "infrastructure";
    public const string Delivery = "delivery";

    public static readonly IReadOnlyList<string> All =
    [
        Identity, Harness, Connectors, Lexical, Brain, Structural, Decisions, Management, Infrastructure, Delivery
    ];

    public static string OfSection(string section) => section switch
    {
        "identity" or "versions" or "warnings" => Identity,
        "harness" => Harness,
        "policies" or "connections" => Connectors,
        "focus" or "evidence" => Lexical,
        "knowledge" or "shared" or "retired" => Brain,
        "history" or "relations" or "releases" or "changes" or "stacks" or "commands" => Structural,
        "decisions" => Decisions,
        "sources" or "flow" or "risks" or "items" or "milestones" => Management,
        "iac" or "state" => Infrastructure,
        "origin" or "pending" or "unverifiable" or "verified" => Delivery,
        _ => Structural
    };
}

public static class ContextSelectionStates
{
    public const string Used = "used";
    public const string Skipped = "skipped";
    public const string Empty = "empty";
    public const string NotApplicable = "not_applicable";
}

/// <param name="Piece">Um de <see cref="ContextPieces"/>.</param>
/// <param name="State">Um de <see cref="ContextSelectionStates"/>.</param>
public sealed record ContextSelectionEntry(
    string Piece,
    string State,
    string? Reason = null,
    int ItemCount = 0,
    int OmittedCount = 0);

/// <summary>Telemetria de seleção a partir do pacote já composto — um só caminho para MCP, hook e registro de entrega.</summary>
public static class ContextSelection
{
    public static IReadOnlyList<ContextSelectionEntry> Of(ContextPackage package)
    {
        var used = new Dictionary<string, int>(StringComparer.Ordinal);
        var omitted = new Dictionary<string, (int Count, string Code, string Reason)>(StringComparer.Ordinal);

        foreach (var item in package.Items)
        {
            var piece = ContextPieces.OfSection(item.Section);
            used[piece] = used.GetValueOrDefault(piece) + 1;
        }

        foreach (var omission in package.Omitted.Concat(package.Skipped ?? []))
        {
            var piece = ContextPieces.OfSection(omission.Section);
            if (omitted.TryGetValue(piece, out var prior))
                omitted[piece] = (prior.Count + 1, prior.Code, prior.Reason);
            else
                omitted[piece] = (1, omission.Code, omission.Reason);
        }

        var entries = new List<ContextSelectionEntry>();
        foreach (var piece in ContextPieces.All)
        {
            var hasUsed = used.TryGetValue(piece, out var itemCount) && itemCount > 0;
            var hasOmitted = omitted.TryGetValue(piece, out var skip);

            if (hasUsed)
            {
                entries.Add(new ContextSelectionEntry(piece, ContextSelectionStates.Used, null, itemCount,
                    hasOmitted ? skip.Count : 0));
                continue;
            }

            if (hasOmitted)
            {
                entries.Add(new ContextSelectionEntry(piece, ContextSelectionStates.Skipped, $"{skip.Code}: {skip.Reason}", 0, skip.Count));
                continue;
            }

            if (piece == ContextPieces.Lexical && package.Intent is ContextIntents.Development or ContextIntents.Investigation)
            {
                entries.Add(package.Focus is null
                    ? new ContextSelectionEntry(piece, ContextSelectionStates.Skipped, "sem focus: evidência lexical não pedida")
                    : new ContextSelectionEntry(piece, ContextSelectionStates.Empty, "focus sem trechos no índice"));
            }
        }

        return entries;
    }
}
