using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Mcp;

public static class IdeSetupOutcomes
{
    public const string Configured = "configured";
    public const string Updated = "updated";
    public const string Unchanged = "unchanged";
    public const string ToolMissing = "tool-missing";
    public const string Failed = "failed";
}

/// <param name="Location">Onde o registro ficou, quando a ferramenta o guarda num arquivo que a pessoa pode abrir.</param>
public sealed record IdeSetupResult(string Ide, string Outcome, string Message, string? Location);

// O passo "Copie para a IDE" feito pelo Spock, a pedido da pessoa na tela. Claude Code e Codex guardam o registro num arquivo cheio
// de outro estado, então quem escreve nele é a CLI deles; Cursor e Gemini leem um JSON simples, que o Spock junta sem tocar no resto.
// Só o servidor deste projeto é escrito, com o mesmo comando que a tela mostra para copiar.
public sealed partial class IdeSetupService(
    WorkspaceAuthorizer workspace,
    IdeConnection connection,
    IExecutableLocator locator,
    IProcessRunner runner,
    IAuditLog audit,
    Func<string> home)
{
    private static readonly TimeSpan CliTimeout = TimeSpan.FromSeconds(30);
    private const int MaxMessageChars = 300;

    [GeneratedRegex(@"^spock(-[a-z0-9]+)*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ServerNamePattern();

    private sealed record Target(string Id, string Name, string? Binary, string? ConfigDirectory, string? ConfigFile);

    private static readonly Target[] Targets =
    [
        new(IdeIds.ClaudeCode, "Claude Code", "claude", null, null),
        new("codex", "Codex CLI", "codex", null, null),
        new(IdeIds.Cursor, "Cursor", null, ".cursor", "mcp.json"),
        new("gemini", "Gemini CLI", null, ".gemini", "settings.json")
    ];

    public async Task<IdeSetupResult> ConfigureAsync(string ideId, string projectId, string serverName, CancellationToken ct)
    {
        var target = Targets.FirstOrDefault(item => item.Id == ideId)
            ?? throw new EngineException("INVALID_ARGUMENT", $"'ide' precisa ser um destes: {string.Join(", ", Targets.Select(item => item.Id))}.");
        if (!ServerNamePattern().IsMatch(serverName) || serverName.Length > 60)
            throw new EngineException("INVALID_ARGUMENT", "'serverName' precisa começar com spock e ter só letras minúsculas, números e hífens.");
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        var launch = connection.Launch(projectId)
            ?? throw new EngineException("ENGINE_PATH_UNKNOWN", "O motor não sabe onde está instalado. Reinstale o Spock e tente de novo.");

        var result = target.Binary is not null
            ? await RegisterWithCliAsync(target, serverName, launch.Command, launch.Args, ct)
            : MergeIntoJson(target, serverName, launch.Command, launch.Args);

        audit.Record(AuditActions.IdeConfigured, new JsonObject
        {
            ["ide"] = target.Id,
            ["projectId"] = projectId,
            ["serverName"] = serverName,
            ["outcome"] = result.Outcome
        });
        return result;
    }

    private async Task<IdeSetupResult> RegisterWithCliAsync(Target target, string serverName, string command, string[] args, CancellationToken ct)
    {
        var binary = locator.Find(target.Binary!);
        if (binary is null)
            return Result(target, IdeSetupOutcomes.ToolMissing,
                $"O comando {target.Binary} não foi encontrado neste computador. Instale o {target.Name} ou use o passo manual abaixo.");

        // As duas CLIs recusam registrar um nome que já existe; o nome é o deste projeto, então trocar é o que a pessoa quer.
        var removal = await RunAsync(binary, RemoveArguments(target, serverName), ct);
        var replaced = removal is { ExitCode: 0, TimedOut: false, NotFound: false };

        var add = await RunAsync(binary, AddArguments(target, serverName, command, args), ct);
        if (add is { ExitCode: 0, TimedOut: false, NotFound: false })
        {
            return replaced
                ? Result(target, IdeSetupOutcomes.Updated, $"O servidor “{serverName}” já existia no {target.Name} e foi atualizado. Reinicie o {target.Name} para carregá-lo.")
                : Result(target, IdeSetupOutcomes.Configured, $"Pronto: o servidor “{serverName}” foi registrado no {target.Name}. Reinicie o {target.Name} para carregá-lo.");
        }

        var reason = add.TimedOut
            ? $"o {target.Binary} não respondeu em {CliTimeout.TotalSeconds:0} segundos"
            : add.NotFound ? $"o {target.Binary} não pôde ser iniciado" : FirstLine(add.StandardError, add.StandardOutput);
        var lost = replaced ? " O registro anterior deste projeto foi removido; use o passo manual abaixo para refazê-lo." : " Use o passo manual abaixo.";
        return Result(target, IdeSetupOutcomes.Failed, $"Não foi possível registrar no {target.Name}: {reason}.{lost}");
    }

    private static string[] RemoveArguments(Target target, string serverName) => target.Id == IdeIds.ClaudeCode
        ? ["mcp", "remove", "--scope", "user", serverName]
        : ["mcp", "remove", serverName];

    private static string[] AddArguments(Target target, string serverName, string command, string[] args) => target.Id == IdeIds.ClaudeCode
        ? ["mcp", "add", "--scope", "user", serverName, "--", command, .. args]
        : ["mcp", "add", serverName, "--", command, .. args];

    private Task<ProcessResult> RunAsync(string binary, string[] arguments, CancellationToken ct) =>
        runner.RunAsync(new ProcessSpec(binary, arguments, Path.GetTempPath(), CliTimeout), ct);

    private IdeSetupResult MergeIntoJson(Target target, string serverName, string command, string[] args)
    {
        var directory = Path.Combine(home(), target.ConfigDirectory!);
        var path = Path.Combine(directory, target.ConfigFile!);
        // Sem a pasta, a ferramenta nunca rodou neste usuário: criar a pasta de outra ferramenta seria deixar lixo.
        if (!Directory.Exists(directory))
            return Result(target, IdeSetupOutcomes.ToolMissing,
                $"A pasta {Shown(directory)} não existe, então o {target.Name} ainda não foi aberto neste computador. Abra-o uma vez ou use o passo manual abaixo.");

        try
        {
            var root = ReadRoot(path, out var original);
            if (root is null) return Result(target, IdeSetupOutcomes.Failed, $"O arquivo {Shown(path)} não é um JSON válido, então não mexi nele. Corrija-o ou use o passo manual abaixo.", path);
            if (root["mcpServers"] is not null and not JsonObject)
                return Result(target, IdeSetupOutcomes.Failed, $"O campo mcpServers de {Shown(path)} não é um objeto, então não mexi no arquivo. Use o passo manual abaixo.", path);

            var servers = root["mcpServers"] as JsonObject ?? new JsonObject();
            var entry = new JsonObject { ["command"] = command, ["args"] = new JsonArray(args.Select(arg => (JsonNode)JsonValue.Create(arg)!).ToArray()) };
            var existing = servers[serverName];
            if (existing is not null && JsonNode.DeepEquals(existing, entry))
                return Result(target, IdeSetupOutcomes.Unchanged, $"O servidor “{serverName}” já estava configurado no {target.Name}, igual ao desta tela.", path);

            servers[serverName] = entry;
            root["mcpServers"] = servers;
            Save(path, root, original);
            var shown = Shown(path);
            return existing is null
                ? Result(target, IdeSetupOutcomes.Configured, $"Pronto: o servidor “{serverName}” foi adicionado a {shown}. Reinicie o {target.Name} para carregá-lo.", path)
                : Result(target, IdeSetupOutcomes.Updated, $"O servidor “{serverName}” já existia em {shown} e foi atualizado. Reinicie o {target.Name} para carregá-lo.", path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result(target, IdeSetupOutcomes.Failed, $"Não consegui gravar {Shown(path)}: {FirstLine(ex.Message)}. Use o passo manual abaixo.", path);
        }
    }

    // Aceita o que a própria ferramenta aceita (comentários e vírgula sobrando); um arquivo vazio é um objeto novo.
    private static JsonObject? ReadRoot(string path, out string? original)
    {
        original = File.Exists(path) ? File.ReadAllText(path) : null;
        if (string.IsNullOrWhiteSpace(original)) return new JsonObject();
        try
        {
            return JsonNode.Parse(original, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Gravar por cima de um arquivo que a pessoa escreveu à mão perde o que o JSON não guarda (comentários, formatação): a cópia fica
    // ao lado, uma vez só, para nunca trocar a original por uma já alterada.
    private static void Save(string path, JsonObject root, string? original)
    {
        if (!string.IsNullOrWhiteSpace(original) && !File.Exists(path + ".spock-backup")) File.WriteAllText(path + ".spock-backup", original);
        var temporary = path + ".spock-tmp";
        File.WriteAllText(temporary, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine);
        File.Move(temporary, path, overwrite: true);
    }

    private string Shown(string path)
    {
        var root = home();
        return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? "~" + path[root.Length..].Replace('\\', '/') : path;
    }

    private static IdeSetupResult Result(Target target, string outcome, string message, string? location = null) =>
        new(target.Id, outcome, message, location);

    private static string FirstLine(params string[] texts)
    {
        var line = texts.SelectMany(text => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).FirstOrDefault();
        if (line is null) return "sem detalhes da ferramenta";
        return (line.Length <= MaxMessageChars ? line : line[..MaxMessageChars] + "…").TrimEnd('.');
    }
}
