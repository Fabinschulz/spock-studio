using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Mcp;
using Mariliz.Core.Evals;
using static Mariliz.Application.Validation.EvalResults;

namespace Mariliz.Application.Validation.Checks;

// C4: o servidor MCP que a IDE sobe é o deste projeto. A configuração chama `spock mcp --project-dir` para a pasta certa, e o
// bootstrap, composto pelo mesmo motor do MCP, devolve o id e a versão de contexto deste projeto e não de outro.
internal sealed partial class ContextMcpCheck : IEvalCheck
{
    public string Id => EvalIds.ContextMcp;

    // Variáveis de pasta que cada IDE expande para a raiz do projeto aberto.
    private static readonly string[] ProjectFolderVariables = ["${workspaceFolder}", "${CLAUDE_PROJECT_DIR}"];

    public Task<EvalResult> RunAsync(EvalSpec spec, ValidationContext ctx, IReadOnlyList<EvalResult> completed, CancellationToken ct) =>
        Task.FromResult(Run(spec, ctx));

    private static EvalResult Run(EvalSpec spec, ValidationContext ctx)
    {
        if (ctx.Lock is null) return Block(spec, $"Sem {ctx.Naming.Lock}, não há servidor MCP de IDE a conferir.");
        var entries = IdeArtifacts.Entries(ctx, IdeArtifacts.Mcp);
        var problems = new List<string>();
        var evidence = new List<string>();
        var limitations = new List<string>();

        foreach (var entry in entries)
        {
            var problem = ConfigProblem(ctx, entry);
            if (problem is null) evidence.Add($"{IdeArtifacts.Describe(entry)}: spock mcp --project-dir aponta para a pasta deste projeto");
            else problems.Add($"{IdeArtifacts.Describe(entry)}: {problem}");
        }
        if (entries.Count == 0)
        {
            evidence.Add("Nenhum servidor MCP de IDE gerenciado");
            limitations.Add("Sem o comando spock nesta máquina o Harness não grava o servidor MCP; conecte a IDE pela tela Agentes.");
        }

        if (ctx.Context is null)
            limitations.Add("O motor de contexto não está disponível nesta execução: a resposta ao bootstrap não foi conferida.");
        else
            problems.AddRange(BootstrapProblems(ctx, evidence));

        return problems.Count == 0
            ? Pass(spec, evidence, limitations)
            : Fail(spec, $"{Plural(problems.Count, "divergência", "divergências")} entre o MCP configurado e este projeto.", problems);
    }

    private static string? ConfigProblem(ValidationContext ctx, ManagedLockFile.ManagedFileEntry entry)
    {
        var text = ctx.Files.ReadText(entry.Path);
        if (text is null) return "o arquivo não existe.";
        string? region;
        try
        {
            region = ManagedRegion.Extract(entry.Mode, entry.Region ?? "", text);
        }
        catch (FormatException)
        {
            return "o trecho do servidor não pôde ser lido.";
        }
        if (region is null) return "o servidor spock sumiu do arquivo.";

        var (command, args) = entry.Mode == ManagedRegion.TomlTable ? ReadToml(region) : ReadJson(region);
        if (command != "spock") return "o comando do servidor não é spock.";
        if (args.Count == 0 || args[0] != "mcp") return "os argumentos não começam por mcp.";
        var at = args.ToList().IndexOf("--project-dir");
        if (at < 0 || at + 1 >= args.Count) return "faltou --project-dir: o servidor não sabe de qual projeto falar.";

        var folder = args[at + 1];
        if (ProjectFolderVariables.Contains(folder, StringComparer.Ordinal) || folder == ".") return null;
        if (folder.Contains("${", StringComparison.Ordinal)) return $"--project-dir usa a variável {folder}, que o Spock não conhece.";
        var resolved = Path.GetFullPath(Path.IsPathRooted(folder) ? folder : Path.Combine(ctx.RootPath, folder));
        return SamePath(resolved, ctx.RootPath) ? null : $"--project-dir aponta para {folder}, e não para a pasta deste projeto.";
    }

    private static List<string> BootstrapProblems(ValidationContext ctx, List<string> evidence)
    {
        // O que a IDE faz ao abrir a pasta: o MCP e o hook de sessão a resolvem para um projeto autorizado no Spock.
        var resolved = ctx.Context!.ProjectIn(ctx.RootPath);
        if (resolved is null) return ["a pasta do projeto não resolve para um projeto aberto no Spock: o servidor responderia PROJECT_NOT_BOUND."];
        if (resolved != ctx.ProjectId) return [$"a pasta do projeto resolve para outro projeto ({resolved}), não para {ctx.ProjectId}."];

        ContextPackage first, second;
        try
        {
            first = ctx.Context.Bootstrap(ctx.ProjectId, null);
            second = ctx.Context.Bootstrap(ctx.ProjectId, null);
        }
        catch (EngineException ex)
        {
            return [$"o bootstrap falhou ({ex.Code})."];
        }

        // A resposta que o MCP serializa, não só o pacote.
        var answer = ContextBootstrapTool.Reply(first).Structured!;
        var problems = new List<string>();
        if (answer["projectId"]?.GetValue<string>() != ctx.ProjectId) problems.Add("o bootstrap devolve o id de outro projeto.");
        var declared = ctx.Declared?.Project.Id;
        if (declared is not null && answer["stableId"]?.GetValue<string>() != declared)
            problems.Add($"o id estável do bootstrap não é o declarado em {ctx.Naming.Declaration}.");
        var version = answer["contextVersion"]?.GetValue<string>();
        if (string.IsNullOrEmpty(version)) problems.Add("o bootstrap não devolve a versão do contexto.");
        else if (second.ContextVersion != version) problems.Add("a versão do contexto muda entre duas leituras seguidas sem nada ter mudado.");

        if (problems.Count == 0) evidence.Add($"Bootstrap composto em processo: projeto {ctx.ProjectId}, versão {version}");
        return problems;
    }

    private static (string? Command, IReadOnlyList<string> Args) ReadJson(string region)
    {
        try
        {
            if (JsonNode.Parse(region) is not JsonObject server) return (null, []);
            var args = (server["args"] as JsonArray)?.Select(item => item?.GetValue<string>() ?? "").ToList() ?? [];
            return (server["command"]?.GetValue<string>(), args);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return (null, []);
        }
    }

    [GeneratedRegex(@"^\s*command\s*=\s*""([^""]*)""", RegexOptions.Multiline)]
    private static partial Regex TomlCommand();

    [GeneratedRegex(@"^\s*args\s*=\s*\[(.*)\]", RegexOptions.Multiline)]
    private static partial Regex TomlArgs();

    [GeneratedRegex(@"""((?:[^""\\]|\\.)*)""")]
    private static partial Regex TomlString();

    private static (string? Command, IReadOnlyList<string> Args) ReadToml(string region) =>
        (TomlCommand().Match(region) is { Success: true } command ? command.Groups[1].Value : null,
         TomlArgs().Match(region) is { Success: true } args
             ? TomlString().Matches(args.Groups[1].Value).Select(item => Regex.Unescape(item.Groups[1].Value)).ToList()
             : []);

    private static bool SamePath(string a, string b)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), comparison);
    }
}
