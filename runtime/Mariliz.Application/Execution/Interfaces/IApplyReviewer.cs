namespace Mariliz.Application.Execution;

// Quem aplica o Harness pede a revisão simples (sem modelo e sem comando do projeto) e guarda só o veredito.
public interface IApplyReviewer
{
    Task<JournalReview> ReviewWorkingTreeAsync(string projectId, CancellationToken ct);
}
