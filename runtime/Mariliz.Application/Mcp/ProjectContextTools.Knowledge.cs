using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Management;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// spock_brain_find_rule e spock_brain_knowledge: o Registro de conhecimento e as decisões. As duas leem a pasta de dados e o disco; o mapa do índice só
// entra para ligar cada arquivo ancorado a quem depende dele, e a falta dele não derruba a resposta.
public sealed partial class ProjectContextTools
{
    private async Task<McpReply> RenderFindRuleAsync(McpCall call)
    {
        var query = BrainKnowledgeTools.RuleArguments(call.Arguments);
        var (project, workspace, gate, ledger) = OpenLedger(call);
        var selection = BrainKnowledgeTools.Select(ledger, query);
        ledger = await LinkedAsync(project.ProjectId, ledger, selection, gate, call.Ct);
        var index = await BrainIndexAsync(workspace, project.ProjectId, ledger.Dependents is not null, call.Ct);
        var reply = BrainKnowledgeTools.FindRuleReply(project.ProjectId, project.DisplayName, query, selection, ledger, index, clock.UtcNow);
        AuditKnowledge(project.ProjectId, BrainKnowledgeTools.FindRuleName, call.Client, reply, "rules", "candidates", "needsReview");
        return reply;
    }

    private async Task<McpReply> RenderKnowledgeAsync(McpCall call)
    {
        var query = BrainKnowledgeTools.KnowledgeArguments(call.Arguments);
        var (project, workspace, gate, ledger) = OpenLedger(call);
        var selection = BrainKnowledgeTools.Select(ledger, query);
        ledger = await LinkedAsync(project.ProjectId, ledger, selection, gate, call.Ct);
        var index = await BrainIndexAsync(workspace, project.ProjectId, ledger.Dependents is not null, call.Ct);
        var reply = BrainKnowledgeTools.KnowledgeReply(project.ProjectId, project.DisplayName, query, selection, ledger, index, clock.UtcNow);
        AuditKnowledge(project.ProjectId, BrainKnowledgeTools.KnowledgeName, call.Client, reply, "knowledge", "decisions", "retired", "candidates", "needsReview");
        return reply;
    }

    private (AuthorizedProject Project, WorkspaceAuthorizer Workspace, AttentionGate Gate, KnowledgeLedger Ledger) OpenLedger(McpCall call)
    {
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        var disk = files.Open(workspace.RequireRoot(project.ProjectId));
        var gate = new AttentionGate(disk);
        var recorded = new DecisionMemory(workspace, decisions).Entries(project.ProjectId).Select(entry => entry.Decision).ToList();
        return (project, workspace, gate, KnowledgeLedger.Read(registry, recorded, project.ProjectId, disk, gate));
    }

    // Duas perguntas baratas ao mapa: a revisão (que também diz se há índice) e quem depende de cada arquivo ancorado do que a resposta vai mostrar.
    private async Task<KnowledgeLedger> LinkedAsync(string projectId, KnowledgeLedger ledger, KnowledgeSelection selection, AttentionGate gate, CancellationToken ct)
    {
        if (search is null || indexRoot is null) return ledger;
        var map = new ProjectStructureMap(search, indexRoot);
        if (await map.RevisionAsync(projectId, null, ct, 1) is not { } revision) return ledger;
        var (seeds, dropped) = KnowledgeLedger.Seeds(selection.Linkable, gate);
        var dependents = seeds.Count == 0 ? new Dictionary<string, MapDependents>(StringComparer.Ordinal) : await map.DependentsAsync(projectId, seeds, ct);
        return ledger with { Dependents = dependents, GraphRevision = revision.Current?.Revision, AnchorsNotAsked = dropped };
    }

    // A trilha guarda quantos registros saíram e as âncoras citadas, nunca o pedido nem o texto.
    private void AuditKnowledge(string projectId, string tool, string? client, McpReply reply, params string[] lists)
    {
        var result = reply.Structured?["result"] as JsonObject;
        var items = lists.Sum(list => (result?[list] as JsonArray)?.Count ?? 0);
        var evidence = reply.Structured?["evidence"] as JsonArray ?? [];
        Audit(projectId, tool, client, items, [.. evidence.Select(item => item!["file"]!.GetValue<string>())]);
    }
}
