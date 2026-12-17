using Mariliz.Application.Harness;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Ports;

namespace Mariliz.Application.TaskEnvironments;

/// <summary>
/// O harness que o projeto já tem, lido do que está no disco: instruções para o agente, skills, agentes, regras, hooks, gates de
/// commit e o ciclo de especificação. Vale tanto o que o próprio projeto montou quanto o que o Spock gravou nele.
/// </summary>
/// <param name="State"><c>configured</c> (instruções mais pelo menos mais uma peça), <c>minimal</c> (só o arquivo de instruções, ou peças soltas sem ele) ou <c>absent</c>.</param>
/// <param name="Instructions">Arquivos de instruções para o agente (<c>CLAUDE.md</c>, <c>AGENTS.md</c>…), só os que têm texto.</param>
/// <param name="Gates">Scripts que barram commit ou entrega (<c>check_commit.py</c>, <c>harness_lint</c>, hooks de git); só o caminho, nunca o conteúdo.</param>
/// <param name="SpecCycle">O projeto tem a pasta <c>.specs/</c>, onde o ciclo de especificação guarda o que decidiu e provou.</param>
/// <param name="ManagedBySpock">O Spock gravou parte dele (há o arquivo de controle do Harness do Spock).</param>
/// <param name="Intelligence">O que o repositório traz da inteligência do Spock e o que falta configurar nesta máquina; só o <c>taskenv.harness</c> preenche.</param>
/// <param name="Versioning">Se o Harness que o Spock aplicou está no commit de onde a tarefa parte; nulo quando a leitura não conferiu (só o preparo e o <c>taskenv.harness</c> conferem).</param>
public sealed record ProjectHarness(
    string ProjectId,
    string State,
    IReadOnlyList<string> Instructions,
    IReadOnlyList<string> Skills,
    IReadOnlyList<string> Agents,
    IReadOnlyList<string> Rules,
    IReadOnlyList<string> Gates,
    bool Hooks,
    bool SpecCycle,
    bool ManagedBySpock,
    HarnessVersioning? Versioning = null,
    IntelligenceInspection? Intelligence = null);

/// <summary>
/// Só leitura e só pelo nome e pela presença dos arquivos: nada do projeto é executado e nenhum conteúdo, além de saber se o arquivo
/// de instruções tem texto, é lido. O motor não adivinha o comando de cada gate; quem o diz é a documentação do projeto, que o agente lê.
/// </summary>
public static class ProjectHarnessDetector
{
    public const int MaxListed = 12;

    private static readonly string[] InstructionFiles = ["CLAUDE.md", ".claude/CLAUDE.md", "AGENTS.md", ".github/copilot-instructions.md"];

    // Nome do arquivo sem extensão, com '-' lido como '_'.
    private static readonly HashSet<string> GateNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "check_commit", "validate_spec", "validate_tasks", "check_proofs", "validate_verification", "harness_lint", "lint_harness", "check_harness"
    };

    private static readonly string[] GitHookFiles = [".husky/pre-commit", ".pre-commit-config.yaml", "lefthook.yml", "lefthook.yaml"];

    public static ProjectHarness Detect(string projectId, IProjectFiles files)
    {
        var all = files.EnumerateFiles("", 6);

        var instructions = InstructionFiles.Where(path => HasText(files, path)).ToList();
        // Regras do Cursor valem como instruções para o agente dele.
        instructions.AddRange(all.Where(path => path.StartsWith(".cursor/rules/", StringComparison.Ordinal)).Take(MaxListed));

        var skills = Names(all, [".claude/skills/", ".agents/skills/"], "/SKILL.md", folderName: true);
        var agents = Names(all, [".claude/agents/"], ".md", folderName: false, except: "README.md");
        var rules = Names(all, [".claude/rules/"], ".md", folderName: false);

        var gates = all.Where(IsGate).Take(MaxListed).ToList();
        gates.AddRange(GitHookFiles.Where(files.FileExists));

        var hooks = HasSettingsHooks(files) || all.Any(path => path.StartsWith(".claude/hooks/", StringComparison.Ordinal));
        var specCycle = files.DirectoryExists(".specs");
        var managed = files.FileExists(files.Naming().Lock);

        var anyOther = skills.Count + agents.Count + rules.Count + gates.Count > 0 || hooks || specCycle;
        var state = instructions.Count == 0 && !anyOther ? "absent" : anyOther && instructions.Count > 0 ? "configured" : "minimal";
        return new ProjectHarness(projectId, state, instructions, skills, agents, rules, gates, hooks, specCycle, managed);
    }

    /// <summary>
    /// O arquivo é uma peça do harness (instruções, skills, agentes, regras, hooks, gates) e não código do produto. A pasta
    /// <c>.specs/</c> fica de fora: é o registro do ciclo de especificação, que cada entrega deve alterar.
    /// </summary>
    public static bool IsHarnessFile(string path)
    {
        if (InstructionFiles.Contains(path, StringComparer.Ordinal) || GitHookFiles.Contains(path, StringComparer.Ordinal)) return true;
        if (path.StartsWith(".claude/worktrees/", StringComparison.Ordinal) || path == ".claude/settings.local.json") return false;
        return path.StartsWith(".claude/", StringComparison.Ordinal) || path.StartsWith(".cursor/rules/", StringComparison.Ordinal)
            || path.StartsWith(".agents/skills/", StringComparison.Ordinal) || path.StartsWith(".husky/", StringComparison.Ordinal) || IsGate(path);
    }

    private static bool HasText(IProjectFiles files, string path) => files.ReadText(path) is { } text && text.AsSpan().Trim().Length > 0;

    private static List<string> Names(IReadOnlyList<string> all, string[] folders, string suffix, bool folderName, string? except = null)
    {
        var names = new List<string>();
        foreach (var path in all)
        {
            var folder = folders.FirstOrDefault(f => path.StartsWith(f, StringComparison.Ordinal));
            if (folder is null || !path.EndsWith(suffix, StringComparison.Ordinal)) continue;
            if (except is not null && path.EndsWith("/" + except, StringComparison.OrdinalIgnoreCase)) continue;
            var name = folderName ? path[folder.Length..].Split('/')[0] : Path.GetFileNameWithoutExtension(path);
            if (name.Length > 0 && !names.Contains(name, StringComparer.Ordinal)) names.Add(name);
        }
        return names;
    }

    // Os que rodam sem argumento. check_commit pede a mensagem, validate_* pedem a funcionalidade: o Spock não inventa o argumento.
    private static readonly HashSet<string> LintGateNames = new(StringComparer.OrdinalIgnoreCase) { "harness_lint", "lint_harness", "check_harness" };

    private static readonly string[] LintGateExtensions = [".py", ".js", ".mjs", ".cjs"];

    /// <summary>O script é um lint do harness que roda sem argumento e que o Spock pode oferecer como verificação (a pessoa autoriza antes de rodar).</summary>
    public static bool IsRunnableHarnessLint(string path) =>
        !path.StartsWith(".claude/worktrees/", StringComparison.Ordinal)
        && LintGateNames.Contains(Path.GetFileNameWithoutExtension(path).Replace('-', '_'))
        && LintGateExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    internal static bool IsGate(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path).Replace('-', '_');
        return GateNames.Contains(name) && Path.HasExtension(path);
    }

    private static bool HasSettingsHooks(IProjectFiles files)
    {
        if (files.ReadText(".claude/settings.json") is not { } text) return false;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(text);
            return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object
                && doc.RootElement.TryGetProperty("hooks", out var hooks)
                && hooks.ValueKind == System.Text.Json.JsonValueKind.Object && hooks.EnumerateObject().Any();
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
