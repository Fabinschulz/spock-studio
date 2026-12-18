using System.Globalization;
using Mariliz.Application.Execution;
using Mariliz.Application.Management;
using Mariliz.Application.PullRequestOps;

namespace Mariliz.Application.TaskEnvironments;

/// <summary>
/// De onde o acompanhamento do agente tira o pull request da branch da tarefa. Primeiro o que o Spock já sincronizou do provedor, em qualquer estado (é o único
/// caminho que vê um PR já mesclado ou fechado); se a sincronização ainda não o trouxe, a pergunta ao vivo ao provedor ligado ao projeto, que só vê o aberto.
/// A base do PR não entra no critério: numa tarefa empilhada ela é a branch de outra tarefa, e o que liga o PR à tarefa é a branch de cabeça.
/// </summary>
public static class AgentPullRequestSources
{
    // Um PR em andamento vale mais que um já encerrado (a tarefa pode ter sido refeita); entre iguais, o mais recente.
    private static int Rank(string state) => state switch { "open" or "draft" => 0, "merged" => 1, _ => 2 };

    public static AgentPullRequestFinder From(ManagementService management, PullRequestOpsService? live) => async (projectId, branch, ct) =>
    {
        var synced = management.TaskDelivery(projectId, null, branch).PullRequests
            .Where(item => item.MatchedBy == TaskDeliveryMatcher.ByBranch && int.TryParse(item.Number, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .OrderBy(item => Rank(item.State)).ThenByDescending(item => item.UpdatedAt)
            .FirstOrDefault();
        if (synced is not null)
            return new AgentPullRequest(int.Parse(synced.Number, CultureInfo.InvariantCulture), synced.Url, synced.State, synced.BaseBranch, synced.HeadBranch ?? branch, "provider");
        if (live is null) return null;

        try
        {
            var open = await live.FindOpenByHeadAsync(projectId, branch, ct);
            return open is null ? null : new AgentPullRequest(open.Number, open.Url, open.Draft ? "draft" : "open", open.Base, open.Head, "provider");
        }
        catch (EngineException)
        {
            // Sem fonte de pull requests ligada, ou o provedor recusou: o acompanhamento segue com o que já sabe, sem tratar isso como falha da tarefa.
            return null;
        }
    };
}
