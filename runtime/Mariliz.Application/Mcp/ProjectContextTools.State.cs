using Mariliz.Application.Analysis;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Discovery;

namespace Mariliz.Application.Mcp;

// spock_brain_overview e spock_brain_revision: o retrato do projeto e o do índice. O relatório de arquitetura é o mesmo de spock_architecture_state.
public sealed partial class ProjectContextTools
{
    private async Task<McpReply> RenderOverviewAsync(McpCall call)
    {
        var module = BrainOverviewTools.Query(call.Arguments);
        var (project, workspace, map, gate, root) = OpenMap(call);
        var disk = files.Open(root);
        var architecture = await new ArchitectureReportService(map, reports ?? new UnkeptReports(), clock).GetAsync(project.ProjectId, disk, call.Ct);
        var composition = await map.CompositionAsync(project.ProjectId, call.Ct);
        // Um índice que mudou entre as duas perguntas não mistura revisões.
        if (architecture.Modules is { } modules && composition?.GraphRevision != modules.GraphRevision) composition = null;
        var index = await BrainIndexAsync(workspace, project.ProjectId, composition is not null || architecture.Modules is not null, call.Ct);

        var inputs = architecture.Inputs!;
        var scan = ProjectDiscoverer.Scan(disk, inputs.All, []);
        var reply = BrainOverviewTools.Reply(new OverviewData(project.ProjectId, project.DisplayName, module, architecture, composition,
            ProjectModules.From(scan.Stacks, scan.Frameworks, scan.Runtimes), ExternalDependencies.Read(disk, inputs.All, inputs.Read), clock.UtcNow), gate, index);
        AuditDelivered(project.ProjectId, BrainOverviewTools.Name, call.Client, reply);
        return reply;
    }

    private async Task<McpReply> RenderRevisionAsync(McpCall call)
    {
        var since = BrainRevisionTool.Query(call.Arguments);
        var (project, workspace, map, gate, _) = OpenMap(call);
        var state = await map.RevisionAsync(project.ProjectId, since, call.Ct, BrainRevisionTool.EngineLimit);
        var index = await BrainIndexAsync(workspace, project.ProjectId, state is not null, call.Ct);
        var reply = BrainRevisionTool.Reply(project.ProjectId, project.DisplayName, since, state, gate, index, clock.UtcNow);
        AuditDelivered(project.ProjectId, BrainRevisionTool.Name, call.Client, reply);
        return reply;
    }

    // Sem onde guardar, o relatório é calculado a cada consulta.
    private sealed class UnkeptReports : IArchitectureReportStore
    {
        public StoredArchitectureReport? Read(string projectId, int graphRevision) => null;

        public void Write(string projectId, StoredArchitectureReport stored)
        {
        }
    }
}
