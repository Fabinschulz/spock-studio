using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Repositories;

public sealed record CleanupCandidate(string WorkspaceId, string ProjectId, string ProjectName, string Branch, int IdleDays, string State);

public sealed record CleanupKept(string WorkspaceId, string? ProjectId, string Branch, int IdleDays, IReadOnlyList<string> Reasons);

public sealed record CloneCandidate(string CloneId, string ProjectId, string Repository, int IdleDays);

public sealed record CloneKept(string CloneId, string? Repository, IReadOnlyList<string> Reasons);

/// <param name="Recent">Quantos ambientes ainda não passaram da idade e por isso nem entram na conversa.</param>
public sealed record CleanupPlan(
    int MinIdleDays, IReadOnlyList<CleanupCandidate> Workspaces, IReadOnlyList<CleanupKept> WorkspacesKept, int Recent,
    int CloneMinIdleDays, IReadOnlyList<CloneCandidate> Clones, IReadOnlyList<CloneKept> ClonesKept);

/// <param name="Kind"><c>workspace</c> ou <c>clone</c>.</param>
public sealed record CleanupItemResult(string Id, string Kind, bool Removed, string? Reason);

public sealed record CleanupOutcome(IReadOnlyList<CleanupItemResult> Results);

/// <summary>
/// A política de retenção: o que está abandonado (sem mexida há dias) e <b>seguro</b> de limpar (árvore limpa e todos os commits no
/// servidor) é oferecido em lote; o resto fica, com o motivo. Na limpeza pedida pela pessoa ela escolhe o que sai; a automática
/// (<see cref="AutoCleanupService"/>, ligada de partida) usa este mesmo plano. Cada item é avaliado de novo na hora (o plano mostrado
/// pode ter ficado velho). Reaproveita o descarte de um ambiente, que nunca usa <c>--force</c>.
/// </summary>
public sealed class WorkspaceRetention(
    WorkspaceLifecycleService lifecycle, ManagedCloneRetention clones, WorkspaceAuthorizer workspace, IClock clock, IConcludedTasks? concluded = null)
{
    public const int DefaultIdleDays = 14;
    public const int MinIdleDays = 1;
    public const int MaxIdleDays = 3650;
    /// <summary>O clone gerenciado é compartilhado entre tarefas e custa uma baixada inteira: sai mais devagar que um ambiente.</summary>
    public const int CloneMinIdleDays = 30;
    public const int MaxBatch = 50;

    /// <param name="automatic">
    /// A limpeza automática. O ambiente de uma tarefa concluída entra sem esperar a idade (continua só se for seguro), e o clone gerenciado que ficou
    /// sem ambiente nenhum também, sem a espera de 30 dias. A limpeza pedida pela pessoa mantém as idades de sempre.
    /// </param>
    public async Task<CleanupPlan> PlanAsync(string? projectId, int? minIdleDays, CancellationToken ct, bool automatic = false)
    {
        var min = Threshold(minIdleDays);
        var now = clock.UtcNow;
        var candidates = new List<CleanupCandidate>();
        var kept = new List<CleanupKept>();
        var recent = 0;

        foreach (var entry in await lifecycle.ListAsync(projectId, ct))
        {
            // Sem pasta de trabalho (já descartado, ou apagado à mão) não há o que limpar: o registro fica como evidência.
            if (entry.State == WorkspaceStates.Gone) continue;
            var idle = IdleDays(entry.LastActivityAt, now);
            var concludedTask = automatic && entry.ProjectId is not null && concluded?.IsConcluded(entry.ProjectId, entry.Branch) == true;
            if (idle is { } days && days < min && !concludedTask)
            {
                recent++;
                continue;
            }
            if (entry.ProjectId is null || entry.State == WorkspaceStates.Legacy)
                kept.Add(new(entry.WorkspaceId, entry.ProjectId, entry.Branch, idle ?? 0, entry.Assessment.Reasons));
            else if (idle is null && !concludedTask)
                kept.Add(new(entry.WorkspaceId, entry.ProjectId, entry.Branch, 0, ["o registro não diz quando o ambiente foi preparado"]));
            else if (!entry.Assessment.Safe)
                kept.Add(new(entry.WorkspaceId, entry.ProjectId, entry.Branch, idle ?? 0, entry.Assessment.Reasons));
            else
                candidates.Add(new(entry.WorkspaceId, entry.ProjectId, workspace.DisplayNameOf(entry.ProjectId), entry.Branch, idle ?? 0, entry.State));
        }

        var cloneMin = automatic ? 0 : Math.Max(min, CloneMinIdleDays);
        var (cloneCandidates, cloneKept) = projectId is null ? await clones.PlanAsync(cloneMin, ct) : ([], []);
        return new CleanupPlan(min, candidates, kept, recent, cloneMin, cloneCandidates, cloneKept);
    }

    /// <summary>Limpa só o que a pessoa escolheu e que ainda é abandonado e seguro. O que mudou desde o plano fica, com o motivo.</summary>
    public async Task<CleanupOutcome> ApplyAsync(
        IReadOnlyList<string> workspaceIds, IReadOnlyList<string> cloneIds, int? minIdleDays, CancellationToken ct, string reason = DiscardReasons.Retention,
        bool automatic = false)
    {
        var chosen = workspaceIds.Distinct(StringComparer.Ordinal).ToList();
        var chosenClones = cloneIds.Distinct(StringComparer.Ordinal).ToList();
        if (chosen.Count + chosenClones.Count == 0) throw new ParamException("Escolha ao menos um ambiente ou clone para limpar.");
        if (chosen.Count + chosenClones.Count > MaxBatch) throw new ParamException($"Limpe até {MaxBatch} itens por vez.");

        var plan = await PlanAsync(null, minIdleDays, ct, automatic);
        var results = new List<CleanupItemResult>();

        foreach (var id in chosen)
        {
            if (plan.Workspaces.FirstOrDefault(item => item.WorkspaceId == id) is not { } item)
            {
                results.Add(new(id, "workspace", false, "Este ambiente não está mais entre os abandonados e seguros; nada foi apagado."));
                continue;
            }
            try
            {
                await lifecycle.DiscardAsync(item.ProjectId, item.Branch, ct, reason);
                results.Add(new(id, "workspace", true, null));
            }
            catch (EngineException error)
            {
                results.Add(new(id, "workspace", false, error.Message));
            }
        }

        foreach (var id in chosenClones)
        {
            if (plan.Clones.FirstOrDefault(item => item.CloneId == id) is not { } item)
            {
                results.Add(new(id, "clone", false, "Este clone não está mais entre os que podem sair; nada foi apagado."));
                continue;
            }
            var removed = await clones.RemoveAsync(item, ct);
            results.Add(new(id, "clone", removed, removed ? null : "Não consegui apagar a pasta do clone (ela pode estar aberta em outro programa) ou ele passou a ter trabalho a perder. Nada foi apagado além do que já saiu."));
        }
        return new CleanupOutcome(results);
    }

    private static int Threshold(int? requested) =>
        requested is null ? DefaultIdleDays : requested is >= MinIdleDays and <= MaxIdleDays ? requested.Value : throw new ParamException($"'minIdleDays' precisa estar entre {MinIdleDays} e {MaxIdleDays}.");

    internal static int? IdleDays(DateTimeOffset? lastActivity, DateTimeOffset now) =>
        lastActivity is null ? null : Math.Max(0, (int)Math.Floor((now - lastActivity.Value).TotalDays));
}
