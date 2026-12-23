using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Scaffold;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality;

public static class GateKinds
{
    public const string Build = "build";
    public const string Test = "test";
    public const string Lint = "lint";
    public const string Typecheck = "typecheck";

    /// <summary>O gate de lint do harness do projeto (um script <c>harness_lint</c>), não uma verificação do código do produto.</summary>
    public const string Harness = "harness";

    /// <summary>A validação da especificação de uma funcionalidade (<c>validate_spec.py</c> da skill de especificação do projeto).</summary>
    public const string Spec = "spec";

    /// <summary>A conferência das telas num navegador (script <c>check:visual</c>): o que o teste com jsdom não vê.</summary>
    public const string Visual = "visual";
}

/// <summary>Uma verificação que o próprio projeto define. O comando é montado pelo motor a partir do que achou no projeto, nunca de um texto livre.</summary>
/// <param name="Definition">O que o manifesto do projeto diz que o comando faz (o corpo do script do package.json e o dos ganchos pre e post dele), quando o comando só nomeia
/// um script. Entra na impressão da autorização permanente: mudou o script, a autorização cai.</param>
public sealed record GateCandidate(string Id, string Kind, string Tool, string Command, string Directory, string Origin, string Executable, IReadOnlyList<string> Arguments, string? Definition = null);

/// <summary>
/// Descobre, só lendo arquivos, quais verificações o projeto oferece: os scripts <c>build</c>, <c>test</c>, <c>lint</c> e
/// <c>typecheck</c> do package.json (com o gerenciador que o projeto usa), o build e os testes de uma solução .NET, pytest, ruff e
/// mypy quando o pyproject (ou o arquivo de configuração da ferramenta) os declara, <c>go build</c> e <c>go test</c>, <c>cargo</c>
/// (build, test e clippy quando o projeto o configura) e Maven ou Gradle, pelo wrapper do projeto quando ele existe. Nada é executado
/// aqui, e um modelo nunca escolhe o comando: cada um é montado pelo motor a partir do que o arquivo do projeto diz.
/// </summary>
public sealed partial class QualityGateCatalog(IProjectFilesFactory filesFactory)
{
    public const int MaxCandidates = 20;

    // (ferramenta, tipo, argumentos, arquivos de configuração que também a declaram)
    private static readonly (string Tool, string Kind, string[] Arguments, string[] Configs)[] PythonTools =
    [
        ("pytest", GateKinds.Test, ["-q"], ["pytest.ini"]),
        // O formato conciso é uma linha por violação: o fim da saída, que é o que o relatório guarda, mostra todas elas.
        ("ruff", GateKinds.Lint, ["check", "--output-format", "concise", "."], ["ruff.toml", ".ruff.toml"]),
        ("mypy", GateKinds.Typecheck, ["."], ["mypy.ini", ".mypy.ini"])
    ];

    private static readonly (string Script, string Kind)[] NodeScripts =
    [
        ("build", GateKinds.Build), ("test", GateKinds.Test), ("lint", GateKinds.Lint),
        ("typecheck", GateKinds.Typecheck), ("type-check", GateKinds.Typecheck), ("check-types", GateKinds.Typecheck),
        (ScaffoldVisual.Script, GateKinds.Visual)
    ];

    /// <summary>O projeto oferece a conferência das telas num navegador (o script <c>check:visual</c> num package.json).</summary>
    public static bool OffersVisualCheck(IProjectFiles files) => files.EnumerateFiles("", 3)
        .Where(path => FileName(path) == "package.json")
        .Any(manifest => files.ReadText(manifest) is { } text && ParseScripts(text)?.Contains(ScaffoldVisual.Script) == true);

    public IReadOnlyList<GateCandidate> Discover(string root)
    {
        var files = filesFactory.Open(root);
        var all = files.EnumerateFiles("", 3);
        var found = new List<GateCandidate>();

        foreach (var manifest in all.Where(path => FileName(path) == "package.json").OrderBy(path => path.Count(c => c == '/')).Take(4))
        {
            var directory = Directory(manifest);
            if (files.ReadText(manifest) is not { } text || ParseScripts(text) is not { } scripts) continue;
            var manager = ManagerOf(files, directory);
            foreach (var (script, kind) in NodeScripts)
            {
                if (!scripts.Contains(script) || found.Any(item => item.Directory == directory && item.Kind == kind)) continue;
                var arguments = new[] { "run", script };
                found.Add(new GateCandidate($"{kind}:{directory}:{manager}", kind, manager, $"{manager} run {script}", directory,
                    $"script \"{script}\" do package.json{(directory == "." ? "" : $" de {directory}")}", manager, arguments, ScriptDefinition(text, script)));
            }
        }

        foreach (var solution in all.Where(path => path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)).Take(2))
        {
            var directory = Directory(solution);
            var name = FileName(solution);
            found.Add(new GateCandidate($"build:{directory}:dotnet", GateKinds.Build, "dotnet", $"dotnet build {name}", directory, $"solução {name}", "dotnet", ["build", name, "--nologo", "-v", "q"]));
            if (all.Any(path => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && path.Contains("test", StringComparison.OrdinalIgnoreCase)
                    && (directory == "." || path.StartsWith(directory + "/", StringComparison.Ordinal))))
                found.Add(new GateCandidate($"test:{directory}:dotnet", GateKinds.Test, "dotnet", $"dotnet test {name}", directory, $"solução {name}", "dotnet", ["test", name, "--nologo", "-v", "q"]));
        }

        AddPython(root, files, all, found);
        AddGo(all, found);
        AddRust(files, all, found);
        AddJava(root, files, all, found);
        // O gate do harness vem primeiro: o corte em MaxCandidates nunca deve deixá-lo de fora.
        return [.. HarnessGates(root, files, all).Concat(found).Take(MaxCandidates)];
    }

    // Scripts do package.json que o projeto dedica ao lint do próprio harness, do mais específico ao mais genérico.
    private static readonly string[] HarnessScripts = ["harness:lint", "lint:harness", "check:harness", "harness"];

    /// <summary>
    /// O gate de lint do harness do projeto: só os que rodam sem argumento (<c>harness_lint</c>, <c>lint_harness</c>, <c>check_harness</c>, em
    /// Python ou Node) e os scripts do package.json com esse fim. Os gates que pedem argumento (a mensagem do commit, a funcionalidade) e os
    /// hooks de git não entram: o motor não inventa argumento, e um hook pode reescrever arquivos.
    /// </summary>
    private static List<GateCandidate> HarnessGates(string root, IProjectFiles files, IReadOnlyList<string> shallow)
    {
        var found = new List<GateCandidate>();
        foreach (var script in files.EnumerateFiles("", 6).Where(ProjectHarnessDetector.IsRunnableHarnessLint).OrderBy(path => path.Count(c => c == '/')).ThenBy(path => path, StringComparer.Ordinal).Take(2))
        {
            var isPython = script.EndsWith(".py", StringComparison.OrdinalIgnoreCase);
            string? venv = null;
            var tool = isPython ? PythonInterpreter(root, files, out venv) : "node";
            var executable = venv ?? tool;
            var where = venv is null ? "do PATH" : "do ambiente virtual do projeto";
            found.Add(new GateCandidate($"{GateKinds.Harness}:{script}", GateKinds.Harness, tool, $"{tool} {script}", ".",
                $"gate de lint do harness do projeto ({script}), {where}", executable, [script]));
        }

        foreach (var manifest in shallow.Where(path => FileName(path) == "package.json").OrderBy(path => path.Count(c => c == '/')).Take(4))
        {
            var directory = Directory(manifest);
            if (files.ReadText(manifest) is not { } text || ParseScripts(text) is not { } scripts) continue;
            var name = HarnessScripts.FirstOrDefault(scripts.Contains);
            if (name is null) continue;
            var manager = ManagerOf(files, directory);
            found.Add(new GateCandidate($"{GateKinds.Harness}:{directory}:{manager}", GateKinds.Harness, manager, $"{manager} run {name}", directory,
                $"script \"{name}\" do package.json{InFolder(directory)}, o lint do harness do projeto", manager, ["run", name]));
        }
        found.AddRange(SpecGates(root, files));
        return found;
    }

    public const int MaxSpecGates = 5;

    private static readonly string SpecValidator = $"{ManagedScope.SpecificationDirectory}/scripts/validate_spec.py";

    private static readonly Regex SafeFeatureName = new(@"^[A-Za-z0-9][A-Za-z0-9._-]*$", RegexOptions.CultureInvariant);

    /// <summary>
    /// <c>validate_spec.py</c> da skill de especificação instalada no projeto, uma verificação por funcionalidade que tem <c>spec.md</c> em
    /// <c>.specs/features/</c> (a pessoa marca a da tarefa). Só lê o <c>spec.md</c> e não escreve nada. O <c>check_proofs</c> não entra: ele
    /// roda todos os testes da funcionalidade e grava <c>proofs.md</c> no projeto. A skill de outro projeto, com outra linha de comando, também não.
    /// </summary>
    private static List<GateCandidate> SpecGates(string root, IProjectFiles files)
    {
        var found = new List<GateCandidate>();
        if (!files.FileExists(SpecValidator)) return found;
        var features = files.EnumerateFiles(".specs/features", 1)
            .Select(path => path.Split('/'))
            .Where(parts => parts.Length == 4 && parts[3] == "spec.md" && SafeFeatureName.IsMatch(parts[2]))
            .Select(parts => parts[2])
            .Distinct(StringComparer.Ordinal)
            .Take(MaxSpecGates);
        foreach (var feature in features)
        {
            var target = $".specs/features/{feature}";
            var tool = PythonInterpreter(root, files, out var venv);
            found.Add(new GateCandidate($"{GateKinds.Spec}:{feature}", GateKinds.Spec, tool, $"{tool} {SpecValidator} {target}", ".",
                $"validação da especificação da funcionalidade \"{feature}\" (validate_spec da skill do projeto), {(venv is null ? "do PATH" : "do ambiente virtual do projeto")}",
                venv ?? tool, [SpecValidator, target, "--root", "."]));
        }
        return found;
    }

    private static string PythonInterpreter(string root, IProjectFiles files, out string? venv)
    {
        venv = null;
        foreach (var environment in new[] { ".venv", "venv" })
        {
            var relative = OperatingSystem.IsWindows() ? $"{environment}/Scripts/python.exe" : $"{environment}/bin/python";
            if (!files.FileExists(relative)) continue;
            venv = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
            break;
        }
        return OperatingSystem.IsWindows() ? "python" : "python3";
    }

    private static void AddPython(string root, IProjectFiles files, IReadOnlyList<string> all, List<GateCandidate> found)
    {
        foreach (var manifest in ShallowFirst(all, "pyproject.toml", 3))
        {
            var directory = Directory(manifest);
            var text = files.ReadText(manifest) ?? "";
            foreach (var (tool, kind, arguments, configs) in PythonTools)
            {
                if (!DeclaresPythonTool(text, tool) && !configs.Any(config => files.FileExists(Prefix(directory) + config))) continue;
                // O ambiente virtual do próprio projeto vale mais que o que estiver no PATH.
                var executable = ProjectEnvironmentTool(root, files, directory, tool);
                found.Add(new GateCandidate($"{kind}:{directory}:{tool}", kind, tool, $"{tool} {string.Join(' ', arguments)}", directory,
                    $"{tool} declarado no projeto Python{InFolder(directory)}, {(executable is null ? "do PATH" : "do ambiente virtual do projeto")}",
                    executable ?? tool, arguments));
            }
        }
    }

    private static void AddGo(IReadOnlyList<string> all, List<GateCandidate> found)
    {
        foreach (var module in ShallowFirst(all, "go.mod", 2))
        {
            var directory = Directory(module);
            var origin = $"módulo Go (go.mod){InFolder(directory)}";
            found.Add(new GateCandidate($"build:{directory}:go", GateKinds.Build, "go", "go build ./...", directory, origin, "go", ["build", "./..."]));
            found.Add(new GateCandidate($"test:{directory}:go", GateKinds.Test, "go", "go test ./...", directory, origin, "go", ["test", "./..."]));
        }
    }

    private static void AddRust(IProjectFiles files, IReadOnlyList<string> all, List<GateCandidate> found)
    {
        var workspaces = new List<string>();
        foreach (var manifest in ShallowFirst(all, "Cargo.toml", 3))
        {
            var directory = Directory(manifest);
            // Um membro de workspace já é coberto pelo cargo da raiz.
            if (workspaces.Any(root => root == "." || directory.StartsWith(root + "/", StringComparison.Ordinal))) continue;
            var text = files.ReadText(manifest) ?? "";
            var isWorkspace = text.Contains("[workspace]", StringComparison.Ordinal);
            if (!isWorkspace && !text.Contains("[package]", StringComparison.Ordinal)) continue;
            if (isWorkspace) workspaces.Add(directory);

            var origin = $"{(isWorkspace ? "workspace" : "crate")} Rust (Cargo.toml){InFolder(directory)}";
            found.Add(new GateCandidate($"build:{directory}:cargo", GateKinds.Build, "cargo", "cargo build", directory, origin, "cargo", ["build"]));
            found.Add(new GateCandidate($"test:{directory}:cargo", GateKinds.Test, "cargo", "cargo test", directory, origin, "cargo", ["test"]));
            // O clippy é um componente à parte do rustup: só entra quando o projeto o configura.
            var prefix = Prefix(directory);
            if (text.Contains("clippy", StringComparison.Ordinal) || files.FileExists(prefix + "clippy.toml") || files.FileExists(prefix + ".clippy.toml")
                || ToolchainMentionsClippy(files, prefix))
                found.Add(new GateCandidate($"lint:{directory}:cargo", GateKinds.Lint, "cargo", "cargo clippy", directory, $"clippy configurado no projeto Rust{InFolder(directory)}", "cargo", ["clippy"]));
        }
    }

    private static bool ToolchainMentionsClippy(IProjectFiles files, string prefix) =>
        new[] { "rust-toolchain.toml", "rust-toolchain" }.Any(name => files.ReadText(prefix + name)?.Contains("clippy", StringComparison.Ordinal) == true);

    private static void AddJava(string root, IProjectFiles files, IReadOnlyList<string> all, List<GateCandidate> found)
    {
        foreach (var pom in ShallowFirst(all, "pom.xml", 2))
        {
            var directory = Directory(pom);
            var (executable, label, wrapped) = Wrapper(root, files, directory, "mvnw", "mvnw.cmd", "mvn");
            var origin = $"projeto Maven (pom.xml){InFolder(directory)}{WrapperNote(wrapped, "Maven")}";
            found.Add(new GateCandidate($"build:{directory}:{label}", GateKinds.Build, label, $"{label} -B -q compile", directory, origin, executable, ["-B", "-q", "compile"]));
            found.Add(new GateCandidate($"test:{directory}:{label}", GateKinds.Test, label, $"{label} -B -q test", directory, origin, executable, ["-B", "-q", "test"]));
        }

        var gradleDirectories = all.Where(path => FileName(path) is "build.gradle" or "build.gradle.kts" or "settings.gradle" or "settings.gradle.kts")
            .Select(Directory).Distinct(StringComparer.Ordinal).OrderBy(path => path == "." ? 0 : path.Count(c => c == '/') + 1).ThenBy(path => path, StringComparer.Ordinal).Take(2);
        foreach (var directory in gradleDirectories)
        {
            var (executable, label, wrapped) = Wrapper(root, files, directory, "gradlew", "gradlew.bat", "gradle");
            var origin = $"projeto Gradle{InFolder(directory)}{WrapperNote(wrapped, "Gradle")}";
            found.Add(new GateCandidate($"build:{directory}:{label}", GateKinds.Build, label, $"{label} build -x test --console=plain", directory, origin, executable, ["build", "-x", "test", "--console=plain"]));
            found.Add(new GateCandidate($"test:{directory}:{label}", GateKinds.Test, label, $"{label} test --console=plain", directory, origin, executable, ["test", "--console=plain"]));
        }
    }

    // O wrapper do projeto, com o caminho absoluto (o processo filho não o acharia pelo nome); sem ele, a ferramenta do PATH.
    private static (string Executable, string Label, bool Wrapped) Wrapper(string root, IProjectFiles files, string directory, string unixName, string windowsName, string fallback)
    {
        var name = OperatingSystem.IsWindows() ? windowsName : unixName;
        if (!files.FileExists(Prefix(directory) + name)) return (fallback, fallback, false);
        var full = Path.Combine(root, directory == "." ? "" : directory.Replace('/', Path.DirectorySeparatorChar), name);
        return (full, name, true);
    }

    private static string WrapperNote(bool wrapped, string distribution) =>
        wrapped ? $", pelo wrapper do projeto (na primeira execução ele pode baixar o {distribution})" : ", pela ferramenta do PATH";

    private static string? ProjectEnvironmentTool(string root, IProjectFiles files, string directory, string tool)
    {
        foreach (var environment in new[] { ".venv", "venv" })
        {
            var relative = OperatingSystem.IsWindows() ? $"{environment}/Scripts/{tool}.exe" : $"{environment}/bin/{tool}";
            if (files.FileExists(Prefix(directory) + relative))
                return Path.Combine(root, directory == "." ? "" : directory.Replace('/', Path.DirectorySeparatorChar), relative.Replace('/', Path.DirectorySeparatorChar));
        }
        return null;
    }

    // A ferramenta como tabela de configuração ("[tool.ruff]") ou como dependência ("ruff>=0.5", ruff = "^0.5"); "pytest-cov" não é "pytest".
    internal static bool DeclaresPythonTool(string pyproject, string tool)
    {
        var name = Regex.Escape(tool);
        return Regex.IsMatch(pyproject, $@"(^\s*\[tool\.{name}[\].])|([""']{name}(?![\w.-])[^""']*[""'])|(^\s*{name}\s*=)", RegexOptions.Multiline | RegexOptions.CultureInvariant);
    }

    private static IEnumerable<string> ShallowFirst(IReadOnlyList<string> all, string fileName, int take) =>
        all.Where(path => FileName(path) == fileName).OrderBy(path => path.Count(c => c == '/')).ThenBy(path => path, StringComparer.Ordinal).Take(take);

    private static string Prefix(string directory) => directory == "." ? "" : directory + "/";

    private static string InFolder(string directory) => directory == "." ? "" : $" de {directory}";

    private static HashSet<string>? ParseScripts(string json)
    {
        try
        {
            return JsonNode.Parse(json) is JsonObject root && root["scripts"] is JsonObject scripts
                ? [.. scripts.Where(pair => pair.Value is JsonValue).Select(pair => pair.Key)]
                : null;
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // O que o gerenciador executa ao rodar "run <script>": o próprio script e os ganchos pre e post dele, que rodam junto sem ninguém pedir.
    private static string? ScriptDefinition(string json, string script)
    {
        try
        {
            if (JsonNode.Parse(json) is not JsonObject root || root["scripts"] is not JsonObject scripts) return null;
            var parts = new[] { "pre" + script, script, "post" + script }
                .Where(name => scripts[name] is JsonValue value && value.TryGetValue<string>(out _))
                .Select(name => $"{name}={scripts[name]!.GetValue<string>()}");
            return string.Join('\n', parts);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    // O gerenciador que o projeto já usa, pelo arquivo de bloqueio da pasta ou da raiz.
    private static string ManagerOf(IProjectFiles files, string directory)
    {
        foreach (var folder in directory == "." ? new[] { "." } : new[] { directory, "." })
        {
            var prefix = folder == "." ? "" : folder + "/";
            if (files.FileExists(prefix + "pnpm-lock.yaml")) return "pnpm";
            if (files.FileExists(prefix + "yarn.lock")) return "yarn";
            if (files.FileExists(prefix + "package-lock.json")) return "npm";
        }
        return "npm";
    }

    private static string Directory(string path) => path.Contains('/') ? path[..path.LastIndexOf('/')] : ".";

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];
}

/// <summary>
/// Roda as verificações que a pessoa autorizou, uma a uma, e conta o que houve: passou, falhou, não rodou por falta da ferramenta
/// (nunca é aprovação), estourou o prazo ou foi cancelada. É um processo filho do Spock, sem sandbox: o relatório diz isso, e só roda
/// o que o catálogo descobriu no projeto e a pessoa marcou.
/// </summary>
public sealed partial class QualityGateRunner(IProcessRunner runner, QualityGateCatalog catalog, TimeSpan? timeout = null)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);
    public const int MaxLogLines = 14;
    public const int MaxLogChars = 1800;

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;

    public IReadOnlyList<GateCandidate> Candidates(string root) => catalog.Discover(root);

    public async Task<IReadOnlyList<GateResult>> RunAsync(string root, IReadOnlyList<string> ids, bool approved, CancellationToken ct)
    {
        var known = catalog.Discover(root);
        var chosen = new List<GateCandidate>();
        foreach (var id in ids.Distinct(StringComparer.Ordinal))
            chosen.Add(known.FirstOrDefault(candidate => candidate.Id == id) ?? throw new EngineException("REVIEW_GATE_UNKNOWN", "Uma das verificações pedidas não existe neste projeto."));

        var results = new List<GateResult>();
        foreach (var gate in chosen)
        {
            if (!approved)
            {
                results.Add(Result(gate, GateStates.NotRun, null, 0, "Não rodou: faltou a sua autorização para executar o comando do projeto.", null));
                continue;
            }
            if (ct.IsCancellationRequested)
            {
                results.Add(Result(gate, GateStates.NotRun, null, 0, "Não rodou: a revisão foi cancelada antes.", null));
                continue;
            }
            results.Add(await RunOneAsync(root, gate, ct));
        }
        return results;
    }

    /// <summary>
    /// Roda verificações que quem chama já escolheu e já conferiu com uma autorização (o <c>spock_run_checks</c>): não redescobre nada, para que o que
    /// foi conferido seja exatamente o que roda. Uma cancelada no meio deixa as seguintes como não executadas.
    /// </summary>
    public async Task<IReadOnlyList<GateResult>> RunChosenAsync(string root, IReadOnlyList<GateCandidate> chosen, CancellationToken ct)
    {
        var results = new List<GateResult>();
        foreach (var gate in chosen)
            results.Add(ct.IsCancellationRequested
                ? Result(gate, GateStates.NotRun, null, 0, "Não rodou: a execução foi cancelada antes.", null)
                : await RunOneAsync(root, gate, ct));
        return results;
    }

    private async Task<GateResult> RunOneAsync(string root, GateCandidate gate, CancellationToken ct)
    {
        var directory = gate.Directory == "." ? root : Path.Combine(root, gate.Directory.Replace('/', Path.DirectorySeparatorChar));
        var timer = Stopwatch.StartNew();
        ProcessResult result;
        try
        {
            result = await runner.RunAsync(new ProcessSpec(gate.Executable, gate.Arguments, directory, _timeout), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Result(gate, GateStates.Cancelled, null, timer.ElapsedMilliseconds, "A revisão foi cancelada enquanto o comando rodava.", null);
        }

        var tail = Tail(result.StandardOutput, result.StandardError);
        var seconds = $"{timer.Elapsed.TotalSeconds:0.#} s";
        if (result.NotFound) return Result(gate, GateStates.Blocked, null, timer.ElapsedMilliseconds, $"A ferramenta \"{gate.Executable}\" não foi encontrada neste computador: a verificação não rodou, e isso não é aprovação.", null);
        if (result.TimedOut) return Result(gate, GateStates.TimedOut, null, timer.ElapsedMilliseconds, $"O comando passou do prazo de {_timeout.TotalMinutes:0.#} min e foi encerrado.", tail);
        // O cargo sem o clippy e o wrapper sem Java terminam com erro, mas o que faltou foi a ferramenta, não o código do projeto.
        if (result.ExitCode != 0 && MissingEnvironment(gate, result) is { } missing)
            return Result(gate, GateStates.Blocked, null, timer.ElapsedMilliseconds, $"{missing}: a verificação não rodou, e isso não é aprovação.", tail);
        return result.ExitCode == 0
            ? Result(gate, GateStates.Passed, 0, timer.ElapsedMilliseconds, $"Terminou sem erro em {seconds}.", tail)
            : Result(gate, GateStates.Failed, result.ExitCode, timer.ElapsedMilliseconds, $"Terminou com código {result.ExitCode} em {seconds}.", tail);
    }

    private static string? MissingEnvironment(GateCandidate gate, ProcessResult result)
    {
        var output = result.StandardError + "\n" + result.StandardOutput;
        if (gate.Kind == GateKinds.Visual && output.Contains(ScaffoldVisual.MissingBrowser, StringComparison.Ordinal))
            return "Nenhum navegador (Chrome, Edge ou o Chromium do Playwright) foi encontrado neste computador";
        if (gate.Tool == "cargo" && output.Contains("no such command", StringComparison.OrdinalIgnoreCase))
            return $"O comando \"{gate.Command}\" não existe nesta instalação do Rust (falta o componente)";
        if ((gate.Tool.StartsWith("mvn", StringComparison.Ordinal) || gate.Tool.StartsWith("gradle", StringComparison.Ordinal))
            && (output.Contains("JAVA_HOME is not set", StringComparison.OrdinalIgnoreCase) || output.Contains("JAVA_HOME not found", StringComparison.OrdinalIgnoreCase)
                || output.Contains("no 'java' command", StringComparison.OrdinalIgnoreCase)))
            return "O Java não foi encontrado neste computador";
        return null;
    }

    private static GateResult Result(GateCandidate gate, string state, int? exit, long ms, string summary, string? tail) =>
        new(gate.Id, gate.Kind, gate.Tool, gate.Command, gate.Directory, gate.Origin, state, exit, ms, summary, tail);

    // O fim da saída, sem cores de terminal e com a redação de linhas com cara de segredo: é o que a pessoa lê para achar a causa.
    internal static string? Tail(string standardOutput, string standardError)
    {
        var lines = (standardOutput + "\n" + standardError).Replace("\r\n", "\n").Split('\n')
            .Select(line => Ansi().Replace(line, "").TrimEnd()).Where(line => line.Length > 0).ToList();
        if (lines.Count == 0) return null;
        var text = string.Join('\n', lines.TakeLast(MaxLogLines).Select(line => line.Length > 240 ? line[..240] : line));
        if (text.Length > MaxLogChars) text = text[^MaxLogChars..];
        return SecretScanner.RedactLines(text);
    }

    [GeneratedRegex("\u001b\\[[0-9;?]*[ -/]*[@-~]")]
    private static partial Regex Ansi();
}
