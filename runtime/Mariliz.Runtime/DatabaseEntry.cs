using System.Diagnostics;
using Mariliz.Application;
using Mariliz.Application.Databases;
using Mariliz.Application.Harness;
using Mariliz.Application.Mcp;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Databases;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Runtime;

// spock db --project-dir <pasta>: o que a IDE inicia para ligar o banco declarado no projeto. Lê o que a pessoa informou nesta máquina
// (pasta de dados e cofre do sistema), monta o arquivo do DBHub só com referências a variáveis de ambiente e inicia o DBHub, somente
// leitura, passando os valores direto ao processo dele. Nenhuma credencial vai para arquivo, para o projeto ou para a IDE.
// stdout é do protocolo MCP do DBHub; o que este comando diz vai para stderr.
internal static class DatabaseEntry
{
    public const string Command = "db";

    public static async Task<int> RunAsync(string[] args, CancellationToken ct)
    {
        McpOptions options;
        try
        {
            options = McpOptions.Parse(args).WithDirectoryResolved(McpEntry.DeclarationIn);
        }
        catch (McpOptionsException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
        if (options.ProjectDirectory is null || options.Scope.Count != 1)
        {
            Console.Error.WriteLine("Uso: spock db --project-dir <pasta do projeto>");
            return 2;
        }

        var stableId = options.Scope.Single();
        var dataRoot = FileRunStore.DefaultDataRoot();
        var workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(dataRoot));
        if (!workspace.Projects().Any(project => workspace.StableIdOf(project.ProjectId) == stableId))
        {
            Console.Error.WriteLine("O projeto não está aberto no Spock nesta máquina. Abra a pasta no Spock e reinicie a conexão.");
            return 3;
        }

        var root = ProjectRootOf(options.ProjectDirectory);
        var files = new LocalProjectFiles(root);
        var (declared, error) = DeclaredConfig.TryRead(files);
        if (declared?.Databases is not { Count: > 0 } databases)
        {
            Console.Error.WriteLine(error ?? "O spock.yaml deste projeto não declara bancos (seção databases).");
            return 3;
        }

        var vault = LocalIntegrationHub.SecretVault(dataRoot);
        if (!vault.Available)
        {
            Console.Error.WriteLine($"O {vault.Name} não está disponível nesta máquina: sem ele o Spock não guarda nem lê a senha do banco.");
            return 3;
        }

        var plan = DatabaseLaunchPlan.Build(databases, new FileDatabaseConnectionStore(dataRoot).Read(stableId),
            id => vault.TryRead(DatabaseSecrets.KeyOf(stableId, id), out var secret) ? secret : null, root, File.Exists);
        foreach (var id in plan.Missing)
            Console.Error.WriteLine($"Aviso: o banco '{id}' não está configurado nesta máquina e fica de fora. Informe as credenciais na tela do Spock (Projeto, Banco de dados).");
        foreach (var id in plan.MissingFiles)
            Console.Error.WriteLine($"Aviso: o arquivo do SQLite '{id}' não existe nesta máquina e o banco fica de fora. Crie o arquivo ou corrija o caminho na tela do Spock (Projeto, Banco de dados).");
        if (plan.Configured.Count == 0)
        {
            Console.Error.WriteLine("Nenhum banco configurado nesta máquina. Informe as credenciais na tela do Spock (Projeto, Banco de dados) e reinicie a conexão.");
            return 3;
        }

        // Antes de qualquer arquivo ou processo: com Node ausente ou antigo o DBHub falha de modo obscuro e leva todos os bancos junto.
        if (await NodeRuntime.RefuseUnlessUsableAsync(new SystemProcessRunner(), root, Console.Error.WriteLine, ct) is { } nodeExit)
            return nodeExit;

        var projectFile = ReadProjectFile(Path.Combine(root, files.Naming().DatabaseConfig));
        if (plan.CanUseProjectFile(databases, projectFile.Text))
            return await RunDbHubAsync(projectFile.Path, plan.Environment, ct);

        // Sem o arquivo do projeto, ou com ele diferente do que o Spock geraria, ou com banco de fora nesta máquina: uma cópia só para
        // esta máquina, só com os bancos configurados, que some quando o servidor termina.
        if (DatabaseLaunchPlan.ProjectFileDiffers(databases, projectFile.Text))
            Console.Error.WriteLine($"Aviso: {projectFile.Path} difere do que o Spock geraria e não foi usado. Planeje de novo no Spock para regravá-lo.");
        var configPath = Path.Combine(dataRoot, "db-runtime", stableId + ".toml");
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        await File.WriteAllTextAsync(configPath, plan.Toml, ct);
        try
        {
            return await RunDbHubAsync(configPath, plan.Environment, ct);
        }
        finally
        {
            TryDelete(configPath);
        }
    }

    private static async Task<int> RunDbHubAsync(string configPath, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
    {
        var (command, arguments) = DatabaseMcp.DbHubCommand(configPath, OperatingSystem.IsWindows());
        var start = new ProcessStartInfo(command) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        // O filho herda o ambiente sem o que parece segredo; as variáveis do banco entram depois, só para ele.
        ChildEnvironment.Apply(start.Environment, null, environment);

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new InvalidOperationException("O processo não iniciou.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine($"Não consegui iniciar o DBHub com npx: {ex.Message} Instale o Node.js para usar o banco.");
            return 4;
        }

        using (process)
        {
            // stdin e stdout do filho são os nossos: o DBHub conversa direto com a IDE.
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                TryKill(process);
                return 130;
            }
            return process.ExitCode;
        }
    }

    private static (string Path, string? Text) ReadProjectFile(string path)
    {
        try
        {
            var file = new FileInfo(path);
            return (path, file.Exists && file.Length <= 64 * 1024 ? File.ReadAllText(path) : null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (path, null);
        }
    }

    // A pasta da declaração mais próxima, subindo a partir da pasta da IDE (a mesma busca de McpOptions.WithDirectoryResolved).
    private static string ProjectRootOf(string directory)
    {
        for (var current = new DirectoryInfo(Path.GetFullPath(directory)); current is not null; current = current.Parent)
            if (McpEntry.DeclarationIn(current.FullName) is not null) return current.FullName;
        return Path.GetFullPath(directory);
    }

    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
