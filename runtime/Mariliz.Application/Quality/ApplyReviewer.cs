using Mariliz.Application.Execution;

namespace Mariliz.Application.Quality;

// A revisão simples no fim do apply: sem modelo, sem comando do projeto. Uma pasta que não é git vira "não executada";
// o apply segue, e o veredito fica no diário.
public sealed class ApplyReviewer(CodeReviewService reviews) : IApplyReviewer
{
    public async Task<JournalReview> ReviewWorkingTreeAsync(string projectId, CancellationToken ct)
    {
        try
        {
            var record = await reviews.ReviewWorkingTreeAsync(projectId, ct);
            return new JournalReview
            {
                Verdict = record.Verdict,
                ReviewId = record.Id,
                Summary = record.Summary,
                Blocking = record.Findings.Count(ReviewJudges.IsBlocking)
            };
        }
        catch (EngineException ex)
        {
            return new JournalReview { Verdict = ReviewVerdicts.NotRun, Summary = ex.Message, Error = ex.Code };
        }
    }
}
