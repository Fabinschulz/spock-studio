using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Context;

// C4: a validação chama o mesmo ContextEngine e o mesmo resolvedor de pasta do MCP e do hook de sessão. O motor só é criado
// quando uma validação precisa dele.
public sealed class ContextProbe(WorkspaceAuthorizer workspace, Func<ContextEngine> engine, ITokenizers tokenizers) : IContextProbe
{
    public string? ProjectIn(string directory)
    {
        var all = workspace.Projects().Select(project => project.ProjectId).ToHashSet(StringComparer.Ordinal);
        return new McpProjectResolver(workspace, Path.GetFullPath(directory), all).Current()?.ProjectId;
    }

    // A validação compõe para medir, não para entregar: fica fora do registro de entregas.
    public ContextPackage Bootstrap(string projectId, int? budgetTokens) =>
        engine().Compose(projectId, ContextIntents.Bootstrap, budgetTokens, destination: ContextDestination.None);

    public int CountTokens(string text) => tokenizers.For(null, null).Count(text);
}
