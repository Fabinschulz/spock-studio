using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment.Package;

/// <summary>
/// O comentário da pessoa sobre o que a evidência de um passo mostra. É texto local, no disco do Spock: não vai ao modelo nem a
/// provedor nenhum, e passa pela redação por valor antes de gravar, então uma senha colada por engano não fica guardada.
/// </summary>
public sealed class EvidenceCommentService(
    QualityAssessmentService assessments,
    IAssessmentArtifacts artifacts,
    IEvidenceCommentStore store,
    AssessmentSecrets secrets,
    IClock clock,
    IAuditLog audit)
{
    public const int MaxLength = 1000;

    public IReadOnlyList<EvidenceComment> List(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        return Current(projectId, view.Assessment.Id, artifacts.FindExecution(projectId, view.Assessment.Id));
    }

    /// <summary>Grava, troca ou (com texto vazio) tira o comentário de um passo. Um passo tem um comentário só.</summary>
    public EvidenceCommentSet Set(string projectId, string assessmentId, string scenarioId, int stepIndex, string text)
    {
        var view = assessments.Detail(projectId, assessmentId);
        var id = view.Assessment.Id;
        var execution = artifacts.FindExecution(projectId, id) ?? throw new EngineException(PackageErrors.NoResult, "Esta avaliação ainda não tem resultado para comentar.");
        if (execution.State == ExecutionStates.Running) throw new EngineException(PackageErrors.Running, "Espere a execução terminar para comentar as evidências.");
        if (execution.Scenarios?.FirstOrDefault(scenario => scenario.ScenarioId == scenarioId)?.Steps.Any(step => step.Index == stepIndex) != true)
            throw new EngineException(PackageErrors.CommentTarget, "Esse passo não existe no resultado desta avaliação.");

        var clean = Normalize(text);
        if (clean.Length > MaxLength) throw new EngineException(PackageErrors.CommentTooLong, $"O comentário passa de {MaxLength} caracteres.");
        var redacted = secrets.RedactorFor(id).Redact(clean);

        var kept = Current(projectId, id, execution).Where(comment => comment.ScenarioId != scenarioId || comment.StepIndex != stepIndex).ToList();
        if (redacted.Length > 0) kept.Add(new EvidenceComment(scenarioId, stepIndex, redacted, clock.UtcNow));
        var ordered = kept.OrderBy(comment => comment.ScenarioId, StringComparer.Ordinal).ThenBy(comment => comment.StepIndex).ToList();
        store.Save(projectId, id, new EvidenceCommentFile(execution.RunId, ordered));

        // Só ids e tamanho: o texto da pessoa não entra na auditoria.
        audit.Record(AuditActions.QualityEvidenceCommented, new JsonObject
        {
            ["projectId"] = projectId,
            ["assessmentId"] = id,
            ["scenarioId"] = scenarioId,
            ["stepIndex"] = stepIndex,
            ["length"] = redacted.Length,
            ["cleared"] = redacted.Length == 0
        });
        return new EvidenceCommentSet(ordered, redacted != clean);
    }

    internal IReadOnlyList<EvidenceComment> Current(string projectId, string assessmentId, ExecutionRecord? execution) =>
        execution is not null && store.Find(projectId, assessmentId) is { } file && file.RunId == execution.RunId ? file.Comments : [];

    // Quebra de linha e tabulação ficam; qualquer outro controle sai, para que o texto não carregue nada que o leitor não veja.
    private static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'))
            if (ch is '\n' or '\t' || !char.IsControl(ch)) builder.Append(ch);
        return builder.ToString().Trim();
    }
}
