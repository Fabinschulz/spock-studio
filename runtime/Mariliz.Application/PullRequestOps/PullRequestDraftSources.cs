using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Pipeline;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.PullRequestOps;

/// <summary>Um arquivo que a branch mudou em relação à base: só o nome e as contagens de linhas, nunca o conteúdo.</summary>
/// <param name="Status"><see cref="FileStatuses"/>: <c>added</c>, <c>modified</c>, <c>deleted</c> ou <c>renamed</c> (o novo caminho em <paramref name="Path"/>).</param>
public sealed record DraftFileChange(string Path, string? OldPath, string Status, int Added, int Removed);

/// <summary>O que a branch da tarefa tem a mais que a base, lido do git.</summary>
/// <param name="Base">A referência de onde a branch foi cortada.</param>
/// <param name="HeadCommit">O commit da ponta da branch no momento da leitura.</param>
/// <param name="Truncated">Verdadeiro quando o git leu só parte da alteração (arquivos demais ou diff grande demais).</param>
public sealed record DraftChanges(string Base, string? HeadCommit, IReadOnlyList<DraftFileChange> Files, bool Truncated);

/// <summary>
/// Os registros que o motor já tem e que o rascunho do PR cita. Cada um pode faltar: o que falta vira "não informado" ou "não verificado" no texto,
/// nunca um preenchimento.
/// </summary>
public sealed record PullRequestDraftSources(DraftChanges? Changes = null, IReadOnlyList<ReviewRecord>? Reviews = null, ContextDeliveryRecord? Delivery = null,
    ExecutionIntelligence? CreatedIntelligence = null)
{
    /// <summary>A revisão que o artefato aponta, quando ela foi lida; o artefato declarado nunca aponta para um registro do motor.</summary>
    public ReviewRecord? ReviewOf(PipelineArtifact artifact) =>
        artifact.Basis == ArtifactBasis.Observed ? Reviews?.FirstOrDefault(review => review.Id == artifact.Ref) : null;
}

/// <summary>
/// Lê o que a branch da tarefa mudou em relação à base do ambiente, só com comandos de leitura do git (<see cref="GitChangeReader"/>). Fica só com nomes e
/// contagens: o texto do diff não sai daqui. Sem ambiente pronto, sem base ou sem git a resposta é nula, e o rascunho diz "não informado".
/// </summary>
public sealed class TaskBranchChanges(WorkspaceAuthorizer workspace, TaskEnvironmentService environments, GitChangeReader git)
{
    public async Task<DraftChanges?> ReadAsync(string projectId, string branch, CancellationToken ct)
    {
        try
        {
            var environment = await environments.StatusAsync(projectId, branch, ct);
            if (environment is not { State: "ready", Base: { Length: > 0 } baseRef }) return null;

            var set = await git.ReadBranchAsync(workspace.RequireRoot(projectId), baseRef, branch, ct);
            var files = set.Files.Select(file => new DraftFileChange(file.Path, file.OldPath, file.Status, file.Added, file.Removed)).ToList();
            return new DraftChanges(baseRef, set.HeadCommit, files, set.Truncated);
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
        {
            // Sem a leitura o rascunho sai sem a lista de arquivos e diz isso; a pessoa continua podendo escrever o resumo.
            return null;
        }
    }
}
