using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Handoff;

/// <summary>
/// O checklist de prontidão do ambiente local da tarefa: a worktree existe, as dependências estão instaladas, há comando de inicialização, porta e
/// serviços externos declarados, e o <c>.env</c> existe. É leitura de arquivos de exemplo e conferência de pasta: o Spock não instala, não inicia
/// nada e nunca abre o <c>.env</c>. O que o checklist não prova (que a aplicação sobe, que o banco está de pé) vem como <c>not_verified</c>.
/// </summary>
public static class EnvironmentReadinessBuilder
{
    public static EnvironmentReadiness Absent(string reason) => new(
        false, false,
        [new ChecklistItem("worktree", "A worktree da tarefa existe", ChecklistStatuses.Missing, reason, "Prepare o ambiente da tarefa na Execução antes de seguir para o QA.")],
        ["A worktree da tarefa existe"], [], [], [], ["Sem worktree não há o que ler: nada foi descoberto."]);

    public static EnvironmentReadiness Build(IProjectFiles worktree, EnvironmentDiscovery discovery)
    {
        var items = new List<ChecklistItem>
        {
            new("worktree", "A worktree da tarefa existe", ChecklistStatuses.Ok, null, null)
        };

        items.Add(discovery.TemplatesRead.Count > 0
            ? new ChecklistItem("templates", "Arquivos de modelo de configuração lidos", ChecklistStatuses.Ok, string.Join(", ", discovery.TemplatesRead.Take(6)), null)
            : new ChecklistItem("templates", "Arquivos de modelo de configuração lidos", ChecklistStatuses.NotVerified,
                "Nenhum .env.example, appsettings, docker-compose ou package.json foi encontrado.", "Descreva à mão como configurar e iniciar a aplicação."));

        // Dependências: o que se confere é a pasta, não se o conteúdo dela está em dia.
        foreach (var folder in discovery.UiPackageFolders)
        {
            var label = folder.Length == 0 ? "Dependências do frontend instaladas" : $"Dependências do frontend instaladas ({folder}/)";
            var installed = worktree.DirectoryExists(folder.Length == 0 ? "node_modules" : $"{folder}/node_modules");
            items.Add(installed
                ? new ChecklistItem($"deps:{folder}", label, ChecklistStatuses.Ok, "A pasta node_modules existe (o Spock não confere se está em dia).", null)
                : new ChecklistItem($"deps:{folder}", label, ChecklistStatuses.Missing, "A pasta node_modules não existe na worktree.",
                    $"Instale as dependências{(folder.Length == 0 ? "" : $" em {folder}/")}: o Spock só instala se você autorizar."));
        }
        foreach (var command in discovery.StartCommands.Where(command => command.Name == "dotnet run"))
        {
            var folder = command.Command.Replace("dotnet run --project ", "", StringComparison.Ordinal);
            var directory = folder.Contains('/') ? folder[..folder.LastIndexOf('/')] : "";
            var restored = worktree.FileExists(directory.Length == 0 ? "obj/project.assets.json" : $"{directory}/obj/project.assets.json");
            items.Add(restored
                ? new ChecklistItem($"restore:{folder}", $"Pacotes .NET restaurados ({folder})", ChecklistStatuses.Ok, null, null)
                : new ChecklistItem($"restore:{folder}", $"Pacotes .NET restaurados ({folder})", ChecklistStatuses.Missing, "O obj/project.assets.json não existe.",
                    "Restaure os pacotes (dotnet restore): o Spock só roda comandos do projeto se você autorizar."));
        }

        items.Add(discovery.StartCommands.Count > 0
            ? new ChecklistItem("start", "Há um comando para iniciar a aplicação", ChecklistStatuses.Ok, string.Join("; ", discovery.StartCommands.Take(4).Select(command => command.Command)), null)
            : new ChecklistItem("start", "Há um comando para iniciar a aplicação", ChecklistStatuses.Missing, "Nenhum script dev/start/serve e nenhum projeto web .NET foi encontrado.",
                "Informe como a aplicação é iniciada."));

        var ports = discovery.Ports;
        items.Add(ports.Count > 0
            ? new ChecklistItem("port", "A porta da aplicação está declarada", ChecklistStatuses.Ok, string.Join(", ", ports.Take(6)), null)
            : new ChecklistItem("port", "A porta da aplicação está declarada", ChecklistStatuses.NotVerified, "Nenhuma porta aparece nos scripts, no vite.config, no launchSettings nem no compose.",
                "Use a porta padrão do servidor de desenvolvimento ou confira no terminal ao iniciar."));

        foreach (var service in discovery.Services)
            items.Add(new ChecklistItem($"service:{service.Name}", $"Serviço externo declarado: {service.Name} ({service.Kind})", ChecklistStatuses.NotVerified,
                $"Declarado em {service.Source}{(service.Port is { } port ? $", porta {port}" : "")}. O Spock não verifica se está no ar.", "Suba o serviço antes de testar (docker compose up)."));

        // O .env de verdade: só se confere que existe ao lado do modelo; o conteúdo nunca é aberto.
        var envTemplates = discovery.TemplatesRead.Where(path => System.IO.Path.GetFileName(path).StartsWith(".env", StringComparison.OrdinalIgnoreCase)).ToList();
        var needing = discovery.Variables.Count(variable => variable.NeedsValue);
        foreach (var template in envTemplates.Take(3))
        {
            var folder = template.Contains('/') ? template[..template.LastIndexOf('/')] : "";
            var envPath = folder.Length == 0 ? ".env" : $"{folder}/.env";
            var exists = worktree.FileExists(envPath);
            var label = $"Arquivo .env ao lado de {template}";
            items.Add(exists
                ? new ChecklistItem($"env:{template}", label, ChecklistStatuses.Ok, "O arquivo existe. O Spock não o abre: não confere os valores.", null)
                : new ChecklistItem($"env:{template}", label, ChecklistStatuses.Missing, $"Não existe. {needing} variável(is) do modelo precisam de valor.",
                    "Crie o .env a partir do modelo e preencha os valores: eles ficam com você, nunca no Spock."));
        }
        if (envTemplates.Count == 0 && needing > 0)
            items.Add(new ChecklistItem("variables", "Variáveis que precisam de valor", ChecklistStatuses.NotVerified, $"{needing} nome(s) vêm sem valor utilizável nos arquivos de modelo.", "Preencha onde a aplicação as lê."));

        var missing = items.Where(item => item.Status == ChecklistStatuses.Missing).Select(item => item.Label).ToList();
        return new EnvironmentReadiness(true, missing.Count == 0, items, missing, discovery.StartCommands, discovery.Services, discovery.Ports,
        [
            "O checklist lê arquivos e confere pastas: não prova que a aplicação sobe nem que um serviço está no ar. O Spock não instala dependências nem inicia a aplicação.",
            .. discovery.Limitations
        ]);
    }
}
