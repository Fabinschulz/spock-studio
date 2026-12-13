using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Tests;

public sealed class ContextSelectionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 15, 0, 0, TimeSpan.Zero);

    private static ContextPackage Package(
        string intent = ContextIntents.Bootstrap,
        ContextFocusInfo? focus = null,
        IReadOnlyList<ContextItem>? items = null,
        IReadOnlyList<ContextOmission>? omitted = null,
        IReadOnlyList<ContextOmission>? skipped = null) =>
        new("p-1", "spk-1", intent, 1500, 100, "caracteres/3", "v1", Now, items ?? [], omitted ?? [], [], "", focus, skipped);

    [Fact]
    public void Development_sem_focus_marca_lexical_como_skipped()
    {
        var package = Package(ContextIntents.Development, items:
        [
            new ContextItem("identity", "Projeto", "spock", "p-1", ContextClassifications.Discovered, Now, ContextFreshness.Fresh)
        ]);

        var lexical = Assert.Single(ContextSelection.Of(package), entry => entry.Piece == ContextPieces.Lexical);

        Assert.Equal(ContextSelectionStates.Skipped, lexical.State);
        Assert.Contains("sem focus", lexical.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Ide_closed_aparece_em_selection_e_omitted_do_bootstrap()
    {
        var package = Package(skipped:
        [
            new ContextOmission("policies", "jira-1", "A política do vínculo fecha esta fonte para a IDE.", OmissionCodes.IdeClosed)
        ], items:
        [
            new ContextItem("identity", "Projeto", "spock", "p-1", ContextClassifications.Discovered, Now, ContextFreshness.Fresh)
        ]);

        var connectors = Assert.Single(ContextSelection.Of(package), entry => entry.Piece == ContextPieces.Connectors);
        Assert.Equal(ContextSelectionStates.Skipped, connectors.State);
        Assert.StartsWith(OmissionCodes.IdeClosed, connectors.Reason);

        var structured = ContextBootstrapTool.Structured(package);
        var omitted = structured["omitted"]!.AsArray();
        Assert.Equal(OmissionCodes.IdeClosed, omitted[0]!["code"]!.GetValue<string>());
        Assert.Contains(structured["selection"]!.AsArray(), node =>
            node!["piece"]!.GetValue<string>() == ContextPieces.Connectors
            && node["state"]!.GetValue<string>() == ContextSelectionStates.Skipped);
    }

    [Fact]
    public void Evidence_usada_marca_lexical_used()
    {
        var package = Package(ContextIntents.Development, new ContextFocusInfo(ContextFocusKinds.File, "src/A.cs"), items:
        [
            new ContextItem("evidence", "trecho", "index", "src/A.cs:1", ContextClassifications.Discovered, Now, ContextFreshness.Fresh)
        ]);

        var lexical = Assert.Single(ContextSelection.Of(package), entry => entry.Piece == ContextPieces.Lexical);
        Assert.Equal(ContextSelectionStates.Used, lexical.State);
        Assert.Equal(1, lexical.ItemCount);
    }
}
