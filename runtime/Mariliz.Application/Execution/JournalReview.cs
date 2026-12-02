namespace Mariliz.Application.Execution;

// O veredito da revisão das alterações locais, gravado no diário do apply. Não desfaz o que já foi escrito.
public sealed class JournalReview
{
    public const string Rejected = "rejected";

    public string Verdict { get; set; } = "";
    public string? ReviewId { get; set; }
    public string Summary { get; set; } = "";
    public int Blocking { get; set; }
    public string? Error { get; set; }
}

// Quem aplica o Harness pede a revisão simples (sem modelo e sem comando do projeto) e guarda só o veredito.
public interface IApplyReviewer
{
    Task<JournalReview> ReviewWorkingTreeAsync(string projectId, CancellationToken ct);
}
