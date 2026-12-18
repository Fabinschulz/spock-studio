using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Checks;

/// <param name="Current">As execuções do Spock que ainda são desta versão do código, no formato de uma verificação de revisão (o DG-004 as lê como as demais).</param>
/// <param name="Notes">As execuções que existem mas não valem mais, com o porquê.</param>
public sealed record CheckEvidenceReading(IReadOnlyList<GateResult> Current, IReadOnlyList<string> Notes)
{
    public static readonly CheckEvidenceReading None = new([], []);
}

/// <summary>
/// Entrega ao DG-004 e ao ciclo o que o Spock executou, mas só a execução mais recente de cada verificação e só quando o código da pasta é o que foi executado. A versão
/// é a mesma ideia do frescor da revisão: o conteúdo (sem o commit de partida) lido contra o commit em que a execução aconteceu. Commitar sem mudar nada não derruba a
/// execução; mudar o código depois dela, sim, e a frase diz que a execução é de outra versão do código.
/// </summary>
public static class CheckEvidenceReader
{
    public static async Task<CheckEvidenceReading> ReadAsync(ICheckStore store, GitChangeReader git, string projectId, string? folder, CancellationToken ct)
    {
        if (folder is null) return CheckEvidenceReading.None;
        var key = CheckRunService.Normalize(folder);
        var latest = store.Evidence(projectId).Where(item => CheckRunService.Normalize(item.Folder) == key)
            .GroupBy(item => item.GateId).Select(group => group.First()).OrderBy(item => item.GateId, StringComparer.Ordinal).ToList();
        if (latest.Count == 0) return CheckEvidenceReading.None;

        ChangeSet? now = null;
        try
        {
            now = await git.ReadWorkingTreeAsync(folder, ct);
        }
        catch (EngineException)
        {
        }

        var current = new List<GateResult>();
        var notes = new List<string>();
        foreach (var evidence in latest)
        {
            if (now is not null && await IsSameCodeAsync(git, folder, now, evidence, ct))
                current.Add(new GateResult(evidence.GateId, evidence.Kind, evidence.Command.Split(' ')[0], evidence.Command, evidence.Directory, evidence.Origin, evidence.State,
                    evidence.ExitCode, evidence.DurationMs, evidence.Summary, evidence.LogTail));
            else
                notes.Add($"A execução de \"{evidence.Command}\" é de outra versão do código: o que ela provou não vale para o que está na pasta agora. Chame spock_run_checks de novo.");
        }
        return new CheckEvidenceReading(current, notes);
    }

    private static async Task<bool> IsSameCodeAsync(GitChangeReader git, string folder, ChangeSet now, CheckEvidence evidence, CancellationToken ct)
    {
        if (now.HeadCommit == evidence.HeadCommit) return TreeIdentity.ContentOf(now) == evidence.ContentId;
        if (evidence.HeadCommit is null) return false;
        try
        {
            // O HEAD andou (commit depois da execução): o conteúdo contra o commit da execução é o que diz se o código é o mesmo.
            var since = await git.ReadWorkingTreeSinceAsync(folder, evidence.HeadCommit, ct);
            return TreeIdentity.ContentOf(since) == evidence.ContentId;
        }
        catch (EngineException)
        {
            return false;
        }
    }
}
