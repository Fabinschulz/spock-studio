using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

// Só projetos que a pessoa autorizou no Spock e que estão no escopo da conexão: a pasta atual da IDE escolhe entre eles, nunca
// autoriza outro. O escopo é obrigatório; sem ele não há projeto nenhum. Um id estável (spk-) no escopo vale para toda cópia
// autorizada cujo mariliz.yaml o declare (F1): clone e worktree do mesmo repositório, cada um com o próprio estado. A pasta de um ambiente
// de tarefa não é uma cópia autorizada: ela escolhe o projeto pelo id, e quem lê git, revisão e entrega troca a pasta lida pela worktree
// (WorkingCopyResolver), sem autorizar nada.
// folderOnly é a conexão numa pasta que ainda não tem spock.yaml (projeto novo): sem id estável para o escopo, o único projeto visível é a
// cópia autorizada no Spock que contém a pasta da IDE; nenhum outro projeto autorizado entra, nem por nome nem por id.
public sealed class McpProjectResolver(WorkspaceAuthorizer workspace, string workingDirectory, IReadOnlySet<string> scope, bool folderOnly = false)
{
    public IReadOnlyList<AuthorizedProject> Projects() =>
        folderOnly
            ? Containing(workspace.Projects()) is { } folder ? [folder] : []
            : workspace.Projects().Where(InScope).ToList();

    private bool InScope(AuthorizedProject project) =>
        scope.Contains(project.ProjectId) || (workspace.StableIdOf(project.ProjectId) is { } stable && scope.Contains(stable));

    public AuthorizedProject? Current() => Containing(Projects());

    // O hook da IDE roda na pasta da conversa, e a pasta de uma tarefa (um worktree) fica fora da raiz da cópia aberta. Como no MCP com
    // --project-dir, quando a pasta não está dentro de uma cópia aberta, o id estável do spock.yaml dela escolhe a cópia. Sem id, com id
    // de projeto que não está aberto ou com mais de uma cópia aberta, não há projeto: o hook nunca adivinha.
    public static AuthorizedProject? ForDirectory(WorkspaceAuthorizer workspace, string directory, Func<string, string?> readDeclaration)
    {
        var full = Path.GetFullPath(directory);
        var all = workspace.Projects().Select(project => project.ProjectId).ToHashSet(StringComparer.Ordinal);
        if (new McpProjectResolver(workspace, full, all).Current() is { } inside) return inside;
        try
        {
            var scoped = new McpOptions(new HashSet<string>(StringComparer.Ordinal), full).WithDirectoryResolved(readDeclaration);
            return new McpProjectResolver(workspace, full, scoped.Scope).Resolve(null);
        }
        catch (Exception ex) when (ex is McpOptionsException or McpToolException)
        {
            return null;
        }
    }

    // Um cliente sem pasta de projeto (o Claude Desktop) com escopo de um projeto só não tem o que escolher. Numa pasta de
    // outro projeto do Spock a resposta continua sendo erro, para a IDE nunca receber o contexto de um projeto por engano.
    private AuthorizedProject? Default()
    {
        if (Current() is { } current) return current;
        if (scope.Count != 1 || Containing(workspace.Projects()) is not null) return null;
        return Projects() is [var only] ? only : null;
    }

    private AuthorizedProject? Containing(IEnumerable<AuthorizedProject> projects) =>
        projects
            .Select(project => (Project: project, Root: workspace.TryGetRoot(project.ProjectId, out var root) ? root : ""))
            .Where(item => item.Root.Length > 0 && Contains(item.Root, workingDirectory))
            .OrderByDescending(item => item.Root.Length)
            .Select(item => item.Project)
            .FirstOrDefault();

    public AuthorizedProject Resolve(string? project)
    {
        if (project is null)
            return Default() ?? throw new McpToolException(
                $"A pasta atual não é de um projeto {Available}. Informe 'project' com um nome de spock_list_projects, ou abra a pasta no Spock primeiro.", McpErrorCodes.ProjectNotFound);

        // Fora do escopo responde igual a inexistente: a conexão não fica sabendo de projetos que não pode ler. O nome da pasta
        // continua valendo porque era o nome exibido antes de o Spock ler o do manifesto, e configurações antigas o usam.
        var matches = Projects()
            .Where(item => item.ProjectId == project || workspace.StableIdOf(item.ProjectId) == project
                           || string.Equals(item.DisplayName, project, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0)
            matches = Projects().Where(item => string.Equals(FolderOf(item), project, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new McpToolException($"'{project}' não é um projeto {Available}. Veja os disponíveis em spock_list_projects.", McpErrorCodes.ProjectNotFound),
            _ => throw new McpToolException($"Há mais de um projeto ou cópia que responde por '{project}'. Use o id da cópia (p-) de spock_list_projects.", McpErrorCodes.ProjectAmbiguous)
        };
    }

    private string FolderOf(AuthorizedProject project) =>
        workspace.TryGetRoot(project.ProjectId, out var root) ? Path.GetFileName(root) : "";

    private const string Available = "disponível para esta conexão";

    private static bool Contains(string root, string path)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return string.Equals(full, root, comparison) || full.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }
}
