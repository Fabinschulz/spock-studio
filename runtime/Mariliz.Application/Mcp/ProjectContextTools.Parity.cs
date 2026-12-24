using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// spock_brain_parity: a mesma leitura que a tela faz do par de modernização, vista pelo vínculo da conexão. Os dois projetos do par precisam estar no
// escopo dela, e cada funcionalidade passa pelas regras de conhecimento do projeto do seu lado.
public sealed partial class ProjectContextTools
{
    private async Task<McpReply> RenderParityAsync(McpCall call)
    {
        var query = BrainParityTool.Arguments(call.Arguments);
        var workspace = workspaces();
        var resolver = new McpProjectResolver(workspace, workingDirectory, scope);
        var project = resolver.Resolve(McpArguments.Text(call.Arguments, "project", MaxProjectArgument));
        if (parity is null) throw new McpToolException("A paridade da modernização não está disponível nesta instalação do Spock.", McpErrorCodes.Unavailable);

        var bound = resolver.Projects().Select(item => item.ProjectId).ToHashSet(StringComparer.Ordinal);
        var reader = parity(workspace);
        var pair = ChoosePair(workspace, reader.PairsOf(project.ProjectId, bound.Contains), query.Pair);
        ParityView? view = null;
        try
        {
            if (pair is not null) view = await reader.ReadAsync(pair.Id, bound.Contains, call.Ct);
        }
        // O par pode ser removido, ou um projeto dele sair das pastas autorizadas, entre a escolha e a leitura: vale o mesmo que não haver par.
        catch (EngineException ex) when (ex.Code is ModernizationPairService.NotFound or ModernizationPairService.ProjectNotAuthorized)
        {
        }

        ParityPairScope? shown = null;
        bool indexed;
        if (pair is not null && view is not null)
        {
            var role = pair.LegacyProjectId == project.ProjectId ? ParityRoles.Legacy : ParityRoles.Modern;
            shown = new ParityPairScope(pair, workspace.DisplayNameOf(pair.LegacyProjectId), workspace.DisplayNameOf(pair.ModernProjectId), role,
                Gate(workspace, pair.LegacyProjectId), Gate(workspace, pair.ModernProjectId));
            indexed = (role == ParityRoles.Legacy ? view.Parity.Legacy : view.Parity.Modern).Index == ParityIndexStates.Read;
        }
        else
        {
            // Sem par não há relatório que diga se o lado tem índice: pergunta-se ao mapa, e sem mapa o estado fica "unknown", não "sem índice".
            indexed = search is null || indexRoot is null || await new ProjectStructureMap(search, indexRoot).RevisionAsync(project.ProjectId, null, call.Ct, 1) is not null;
        }
        var index = await BrainIndexAsync(workspace, project.ProjectId, indexed, call.Ct);
        var reply = BrainParityTool.Reply(project.ProjectId, project.DisplayName, query, shown, view, index, clock.UtcNow);
        // A trilha guarda quantos itens saíram e os arquivos citados dos dois lados, nunca o recorte pedido nem o motivo de uma declaração.
        AuditKnowledge(project.ProjectId, BrainParityTool.Name, call.Client, reply, "items", "pending", "declarations", "modernOnly");
        return reply;
    }

    private AttentionGate Gate(WorkspaceAuthorizer workspace, string projectId) => new(files.Open(workspace.RequireRoot(projectId)));

    // O par da resposta: o único do projeto, ou o pedido em 'pair'. Nulo quando a conexão não lê par nenhum dele. Os nomes só saem de pares cujos dois
    // projetos estão no escopo.
    private static ModernizationPair? ChoosePair(WorkspaceAuthorizer workspace, IReadOnlyList<ModernizationPair> readable, string? wanted)
    {
        if (wanted is not null)
            return readable.FirstOrDefault(pair => pair.Id == wanted)
                   ?? throw new McpToolException("'pair' não é um par deste projeto disponível para esta conexão. Chame sem 'pair' para ver o que há.", McpErrorCodes.ItemNotFound);
        if (readable.Count <= 1) return readable.FirstOrDefault();
        var options = readable.Select(pair => $"{pair.Id} (legado {workspace.DisplayNameOf(pair.LegacyProjectId)}, moderno {workspace.DisplayNameOf(pair.ModernProjectId)})");
        throw new McpToolException($"Este projeto está em mais de um par de modernização. Informe 'pair' com um de: {string.Join("; ", options)}.");
    }
}
