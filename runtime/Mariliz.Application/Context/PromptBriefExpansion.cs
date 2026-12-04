namespace Mariliz.Application.Context;

/// <summary>Afirmação do modelo amarrada a evidências já listadas no brief (índices 0-based).</summary>
public sealed record PromptBriefClaim(string Text, IReadOnlyList<int> EvidenceIndexes);

/// <summary>Resultado do estágio de modelo sobre um brief determinístico.</summary>
/// <param name="State">Mesmos valores de <c>ModelStages</c> do Boot: skipped, unavailable, failed, used.</param>
public sealed record PromptBriefModelResult(
    string State,
    string? Reading,
    IReadOnlyList<PromptBriefClaim> Claims,
    IReadOnlyList<string> OpenQuestions,
    string? FailureCode,
    int Calls,
    int InputTokens,
    int OutputTokens)
{
    public const string Skipped = "skipped";
    public const string Unavailable = "unavailable";
    public const string Failed = "failed";
    public const string Used = "used";

    public static PromptBriefModelResult Fail(string code, int calls = 0, int input = 0, int output = 0) =>
        new(Failed, null, [], [], code, calls, input, output);

    public static PromptBriefModelResult Skip(string state = Skipped) =>
        new(state, null, [], [], null, 0, 0, 0);
}
