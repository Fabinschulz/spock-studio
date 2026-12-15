using Mariliz.Application.Workspace;

namespace Mariliz.Infrastructure;

public static class LocalWorkspaces
{
    /// <summary>
    /// O autorizador de pastas deste computador: lê o disco de verdade e lembra, na pasta de dados, as pastas que a pessoa já autorizou.
    /// </summary>
    public static WorkspaceAuthorizer Remembered(string dataRoot) => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(dataRoot));
}
