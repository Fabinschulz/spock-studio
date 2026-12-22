using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// spock_brain_dependencies e spock_brain_explain: resolver o alvo e perguntar ao motor. A travessia, os caminhos e os ciclos são dele.
public sealed partial class ProjectContextTools
{
    private async Task<McpReply> RenderDependenciesAsync(McpCall call)
    {
        var wanted = WantedTarget(call.Arguments, "target");
        var direction = McpArguments.Text(call.Arguments, "direction", 10) ?? RelationDirections.Both;
        if (!RelationDirections.All.Contains(direction)) throw new McpToolException($"'direction' é um destes: {string.Join(", ", RelationDirections.All)}.");
        var depth = McpArguments.Number(call.Arguments, "depth", BrainRelationTools.DefaultDepth, 1, ReachQuery.MaxDepth);
        var floor = McpArguments.Text(call.Arguments, "minConfidence", 20) ?? "";
        if (floor.Length > 0 && floor != MapConfidence.Extracted && floor != MapConfidence.Inferred)
            throw new McpToolException($"'minConfidence' é {MapConfidence.Extracted} ou {MapConfidence.Inferred}.");
        var kinds = Kinds(call.Arguments);

        var (project, workspace, map, gate, root) = OpenMap(call);
        var target = await ResolveTargetAsync(map, project.ProjectId, wanted, gate, withModules: true, call.Ct);
        ReachResult? reach = null;
        CyclesResult? cycles = null;
        if (target is { Files.Count: > 0 })
        {
            reach = await map.ReachAsync(project.ProjectId, target.Files, call.Ct, new ReachQuery(depth, kinds, floor, Direction: direction), root);
            if (reach is not null) cycles = await map.CyclesAsync(project.ProjectId, target.Files, call.Ct);
        }
        var index = await BrainIndexAsync(workspace, project.ProjectId, reach is not null || target?.Mode == BrainRelationTools.Modes.None, call.Ct);
        var reply = BrainRelationTools.DependenciesReply(project.ProjectId, project.DisplayName, wanted, target, direction, depth, reach, cycles, gate, index);
        AuditDelivered(project.ProjectId, BrainRelationTools.DependenciesName, call.Client, reply);
        return reply;
    }

    private async Task<McpReply> RenderExplainAsync(McpCall call)
    {
        var from = WantedTarget(call.Arguments, "from");
        var to = WantedTarget(call.Arguments, "to");
        var maxDepth = McpArguments.Number(call.Arguments, "maxDepth", PathsQuery.DepthCeiling, 1, PathsQuery.DepthCeiling);
        var maxPaths = McpArguments.Number(call.Arguments, "maxPaths", BrainRelationTools.DefaultPaths, 1, BrainRelationTools.MaxPaths);

        var (project, workspace, map, gate, root) = OpenMap(call);
        var source = await ResolveEndAsync(map, project.ProjectId, from, "from", gate, call.Ct);
        var end = source is null ? null : await ResolveEndAsync(map, project.ProjectId, to, "to", gate, call.Ct);
        PathsResult? found = null;
        if (source is not null && end is not null)
        {
            if (source.Files[0] == end.Files[0]) throw new McpToolException("'from' e 'to' são o mesmo arquivo: informe dois arquivos diferentes.");
            found = await map.BetweenAsync(project.ProjectId, source.Files[0], end.Files[0], call.Ct, new PathsQuery(MaxDepth: maxDepth, MaxPaths: maxPaths), root);
        }
        var index = await BrainIndexAsync(workspace, project.ProjectId, found is not null, call.Ct);
        var reply = BrainRelationTools.ExplainReply(project.ProjectId, project.DisplayName,
            source ?? new RelationTarget(BrainRelationTools.Modes.None, from, [], 0, []),
            end ?? new RelationTarget(BrainRelationTools.Modes.None, to, [], 0, []), maxDepth, found, gate, index);
        AuditDelivered(project.ProjectId, BrainRelationTools.ExplainName, call.Client, reply);
        return reply;
    }

    private (AuthorizedProject Project, WorkspaceAuthorizer Workspace, ProjectStructureMap Map, AttentionGate Gate, string Root) OpenMap(McpCall call)
    {
        var workspace = workspaces();
        var project = Resolve(workspace, call.Arguments);
        if (search is null || indexRoot is null) throw new McpToolException("O mapa do índice não está disponível nesta instalação do Spock.", McpErrorCodes.Unavailable);
        var root = workspace.RequireRoot(project.ProjectId);
        return (project, workspace, new ProjectStructureMap(search, indexRoot), new AttentionGate(files.Open(root)), root);
    }

    // A trilha guarda os arquivos entregues, não o que foi pedido.
    private void AuditDelivered(string projectId, string tool, string? client, McpReply reply)
    {
        var delivered = reply.Structured?["evidence"] as JsonArray ?? [];
        Audit(projectId, tool, client, delivered.Count, [.. delivered.Select(item => item!["file"]!.GetValue<string>())]);
    }

    private static string WantedTarget(JsonObject arguments, string name)
    {
        var text = McpArguments.Text(arguments, name, ProjectImpact.MaxTarget)
            ?? throw new McpToolException($"Informe '{name}': um arquivo do projeto ou um nome de código.");
        var wanted = ImpactTargets.Normalize(text);
        if (wanted != "." && ImpactTargets.Check(wanted) is { } reason) throw new McpToolException(reason.Replace("'target'", $"'{name}'", StringComparison.Ordinal));
        return wanted;
    }

    private static IReadOnlyList<string>? Kinds(JsonObject arguments)
    {
        if (arguments["kinds"] is not { } node) return null;
        var kinds = node is JsonArray items ? items.Select(item => item is JsonValue value && value.TryGetValue<string>(out var text) ? text : "").ToList() : null;
        return kinds is { Count: > 0 } && kinds.All(MapKinds.All.Contains)
            ? kinds
            : throw new McpToolException($"'kinds' é uma lista com {string.Join(", ", MapKinds.All)}.");
    }

    // Uma ponta do caminho é um arquivo só: um nome declarado em vários não se escolhe sozinho.
    private async Task<RelationTarget?> ResolveEndAsync(ProjectStructureMap map, string projectId, string wanted, string argument, AttentionGate gate, CancellationToken ct)
    {
        var target = await ResolveTargetAsync(map, projectId, wanted, gate, withModules: false, ct);
        if (target is null) return null;
        if (target.Files.Count == 0)
            throw new McpToolException($"'{argument}': '{wanted}' não é um arquivo que possa ser citado nem um nome de código declarado no índice.", McpErrorCodes.ItemNotFound);
        return target.Files.Count == 1
            ? target
            : throw new McpToolException($"'{argument}': '{wanted}' é declarado em {target.Files.Count} arquivos ({string.Join(", ", target.Files)}). Informe o arquivo.");
    }

    /// <summary>Arquivo, depois módulo do mapa, depois nome de código. Nulo quando o mapa não respondeu a quem precisava dele.</summary>
    private static async Task<RelationTarget?> ResolveTargetAsync(
        ProjectStructureMap map, string projectId, string wanted, AttentionGate gate, bool withModules, CancellationToken ct)
    {
        var isFile = ImpactTargets.LooksLikeFile(wanted);
        if (isFile && gate.Allows(wanted)) return new RelationTarget(BrainRelationTools.Modes.File, wanted, [wanted], 0, []);

        var withheld = 0;
        // O nome exato de um módulo vale antes do nome de código: em .NET o namespace raiz tem o nome do módulo, e só parte dos arquivos o declara.
        if (withModules)
        {
            if (await map.ModuleAsync(projectId, wanted, ct) is not { } module) return null;
            var paths = module.Files.Select(item => item.Path).ToList();
            var allowed = paths.Where(gate.Allows).Order(StringComparer.Ordinal).Take(ProjectStructureMap.MaxPaths).ToList();
            var barred = paths.Count(path => !gate.Allows(path));
            if (allowed.Count > 0)
            {
                List<string> limitations = module.Members > allowed.Count
                    ? [$"O módulo tem {module.Members} arquivos; a análise saiu de {allowed.Count} deles, e os outros podem aparecer como ligados a ele."]
                    : [];
                return new RelationTarget(BrainRelationTools.Modes.Module, wanted, allowed, barred, limitations);
            }
            // Um módulo sem nenhum arquivo que possa ser citado não é analisado nem descrito.
            withheld = barred;
        }

        if (!isFile && wanted != ".")
        {
            if (await map.DefinitionsAsync(projectId, [wanted], ct) is not { } declared) return null;
            var paths = declared.Select(item => item.Path).Distinct(StringComparer.Ordinal).ToList();
            var allowed = paths.Where(gate.Allows).ToList();
            withheld += paths.Count - allowed.Count;
            if (allowed.Count > 0)
            {
                List<string> limitations = allowed.Count > ImpactTargets.MaxDefinitions
                    ? [$"Só os {ImpactTargets.MaxDefinitions} primeiros dos {allowed.Count} arquivos que declaram o nome entram na análise."]
                    : [];
                return new RelationTarget(BrainRelationTools.Modes.Symbol, wanted, [.. allowed.Take(ImpactTargets.MaxDefinitions)], withheld, limitations);
            }
        }
        return new RelationTarget(BrainRelationTools.Modes.None, wanted, [], withheld, []);
    }
}
