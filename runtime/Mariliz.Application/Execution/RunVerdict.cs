using System.Text.Json.Nodes;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Execution;

// O veredito que o diário já guarda, lido sem I/O novo. Cada fonte tem a sua régua e nunca se soma com a outra.
// Fora de apply e workflow não existe veredito: o campo vai null ("não se aplica"), que é diferente de
// "none" ("aplica, mas esta execução não tem"). A decisão de entrega e o resultado do PR não entram, porque não têm runId.
public static class RunVerdict
{
    public const string SourceCodeReview = "code_review";
    public const string SourceJudge = "judge";

    public const string None = "none";
    public const string BelowMinimum = "below_minimum";
    public const string Passed = "passed";

    // Nulo quando o veredito não se aplica ao tipo.
    public static string? SourceOf(string kind) => kind switch
    {
        RunKinds.Apply => SourceCodeReview,
        RunKinds.Workflow => SourceJudge,
        _ => null
    };

    public static JsonObject? Of(RunJournal journal)
    {
        if (SourceOf(journal.Kind) is not { } source) return null;

        // Falha, cancelamento, espera e queda não têm veredito: o que sobrou no diário dessas execuções não vale como resultado.
        if (journal.State is not (RunStates.Completed or RunStates.CompletedWithLimitations)) return Build(source, None);

        return journal.Kind == RunKinds.Apply ? FromReview(journal.Review) : FromJudgment(journal);
    }

    private static JsonObject FromReview(JournalReview? review)
    {
        if (review is null || !IsKnownReviewVerdict(review.Verdict)) return Build(SourceCodeReview, None);

        var verdict = Build(SourceCodeReview, review.Verdict);
        // O id não é resolvido aqui: revisões antigas são podadas, e a tela tolera o link que virou 404.
        verdict["reviewId"] = review.ReviewId;
        verdict["blocking"] = review.Blocking;
        return verdict;
    }

    private static JsonObject FromJudgment(RunJournal journal)
    {
        if (journal.Judgment is { } judged)
        {
            return judged.Outcome switch
            {
                "passed" => Build(SourceJudge, Passed),
                "failed" => Build(SourceJudge, BelowMinimum),
                _ => Build(SourceJudge, None)
            };
        }

        return journal.Evals.Any(item => item.Id == "JUDGE_NOT_RUN")
            ? Build(SourceJudge, ReviewVerdicts.NotRun)
            : Build(SourceJudge, None);
    }

    private static bool IsKnownReviewVerdict(string verdict) =>
        verdict is ReviewVerdicts.Approved or ReviewVerdicts.ApprovedWithWarnings or ReviewVerdicts.Rejected
            or ReviewVerdicts.Inconclusive or ReviewVerdicts.NotRun;

    private static JsonObject Build(string source, string status) => new() { ["source"] = source, ["status"] = status };
}
