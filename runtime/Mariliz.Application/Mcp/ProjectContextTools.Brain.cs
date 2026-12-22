using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Repositories;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// As ferramentas spock_brain_*: o mapa do índice visto por quem decide. Todas só leem, passam pelo mesmo vínculo de projeto das demais e pelas regras de
// conhecimento do projeto antes de citar um arquivo.
public sealed partial class ProjectContextTools
{
    private Task<McpReply> RenderCriticalAsync(McpCall call) => RenderAttentionAsync(call, BrainAttentionTools.CriticalName, BrainAttentionTools.CriticalDefaultTop, BrainAttentionTools.CriticalMaxTop);

    private Task<McpReply> RenderDebtAsync(McpCall call) => RenderAttentionAsync(call, BrainAttentionTools.DebtName, BrainAttentionTools.DebtDefaultTop, BrainAttentionTools.DebtMaxTop);

    // As duas ferramentas fazem a mesma pergunta ao motor, sempre com o teto (200): a resposta guardada por revisão serve a qualquer 'top' e às duas.
    private async Task<McpReply> RenderAttentionAsync(McpCall call, string tool, int defaultTop, int maxTop)
    {
        var (scope, top) = BrainAttentionTools.Query(call.Arguments, defaultTop, maxTop);
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        if (search is null || indexRoot is null) throw new McpToolException("O mapa do índice não está disponível nesta instalação do Spock.", McpErrorCodes.Unavailable);

        var gate = new AttentionGate(files.Open(workspace.RequireRoot(project.ProjectId)));
        var map = await new ProjectStructureMap(search, indexRoot).AttentionAsync(project.ProjectId, call.Ct, new AttentionQuery(scope, AttentionQuery.TopCeiling));
        var index = await BrainIndexAsync(workspace, project.ProjectId, map is not null, call.Ct);
        var reply = tool == BrainAttentionTools.CriticalName
            ? BrainAttentionTools.CriticalReply(project.ProjectId, project.DisplayName, scope, top, map, gate, index)
            : BrainAttentionTools.DebtReply(project.ProjectId, project.DisplayName, scope, top, map, gate, index);
        // A trilha guarda os arquivos entregues, não o escopo pedido.
        var delivered = reply.Structured?["evidence"] as System.Text.Json.Nodes.JsonArray ?? [];
        Audit(project.ProjectId, tool, call.Client, delivered.Count, [.. delivered.Select(item => item!["file"]!.GetValue<string>())]);
        return reply;
    }

    // O estado do índice contra o git e o que a atualização do índice diz, como pontos cegos: o que o índice não viu não some, e um índice atrasado não derruba a consulta.
    private async Task<BrainIndexState> BrainIndexAsync(WorkspaceAuthorizer workspace, string projectId, bool indexed, CancellationToken ct)
    {
        var notes = new List<ReachBlindSpot>();
        if (IndexNote(upkeep?.State(projectId) ?? IdeIndexState.NotChecked).Trim() is { Length: > 0 } upkeepNote)
            notes.Add(new ReachBlindSpot("index_upkeep", upkeepNote, null));
        string? state = null;
        if (indexCheck is not null)
        {
            try
            {
                var freshness = await indexCheck(workspace).CheckAsync(projectId, ct);
                state = freshness.State;
                if (state is not (IndexStates.Current or IndexStates.Unknown))
                {
                    upkeep?.Invalidate(projectId);
                    notes.Add(new ReachBlindSpot("index_behind", $"{freshness.Message} Chame spock_boot com capabilityId engineering.knowledge_refresh para atualizar o índice.", null));
                }
            }
            catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException)
            {
                state = null;
            }
        }
        return new BrainIndexState(BrainAttentionTools.StateOf(state, indexed), notes);
    }
}
