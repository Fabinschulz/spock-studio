using Mariliz.Application.Intelligence;

namespace Mariliz.Application.GitIgnore;

/// <summary>O que uma regra protege: o que decide se um arquivo versionado com esse nome é um achado da entrega.</summary>
public static class GitIgnoreKinds
{
    /// <summary>Saída de build, dependência instalada ou cache: nasce da máquina e nunca é código do produto.</summary>
    public const string Generated = "generated";
    /// <summary>Segredo ou chave local. Quem acusa na entrega é a regra de arquivo sensível, não esta.</summary>
    public const string Secret = "secret";
    /// <summary>Ruído de sistema operacional, editor ou estado local do Spock: ignorado, mas nunca bloqueia nada.</summary>
    public const string Local = "local";
}

/// <param name="Line">A linha que vai para o .gitignore.</param>
/// <param name="Reinclude">Linhas de negação que acompanham a regra e só valem com ela (o .env.example continua versionado).</param>
public sealed record GitIgnoreRule(string Line, string Kind, IReadOnlyList<string>? Reinclude = null);

/// <param name="Id">"common", "dotnet", "node"...</param>
/// <param name="Label">O título do trecho no .gitignore e na tela.</param>
public sealed record GitIgnoreGroup(string Id, string Label, IReadOnlyList<GitIgnoreRule> Rules);

/// <summary>
/// As regras por stack. Uma lista só, que o esqueleto, o preparo do repositório e o complemento aprovado leem: um arquivo nunca é
/// ignorado para um e versionável para outro. Regras na raiz valem para as subpastas (backend/, frontend/), porque padrões sem barra
/// no meio casam em qualquer profundidade.
/// </summary>
public static class GitIgnoreCatalog
{
    public const string Common = "common";
    public const string DotNet = "dotnet";
    public const string Node = "node";
    public const string Python = "python";
    public const string Java = "java";
    public const string Go = "go";
    public const string Rust = "rust";
    public const string Flutter = "flutter";
    public const string Php = "php";
    public const string Ruby = "ruby";

    // Frameworks do Node que têm a própria saída de build; só entram quando o package.json os declara.
    public const string NodeNext = "node-next";
    public const string NodeNuxt = "node-nuxt";
    public const string NodeSvelteKit = "node-sveltekit";

    private static readonly string[] EnvExamples = ["!.env.example", "!.env.sample", "!.env.template", "!.env.*.example"];

    private static GitIgnoreRule G(string line) => new(line, GitIgnoreKinds.Generated);

    private static GitIgnoreRule L(string line, params string[] reinclude) => new(line, GitIgnoreKinds.Local, reinclude.Length == 0 ? null : reinclude);

    private static GitIgnoreRule S(string line, params string[] reinclude) => new(line, GitIgnoreKinds.Secret, reinclude.Length == 0 ? null : reinclude);

    private static readonly IReadOnlyDictionary<string, GitIgnoreGroup> Groups = new[]
    {
        new GitIgnoreGroup(Common, "Segredos e arquivos locais",
        [
            S(".env"),
            S(".env.*", EnvExamples),
            S("*.pem"), S("*.key"), S("*.p12"), S("*.pfx"), S("id_rsa"), S("id_ed25519"),
            L("*.log"),
            L(".DS_Store"), L("Thumbs.db"), L("Desktop.ini"),
            L(".idea/"),
            L(".vscode/*", "!.vscode/extensions.json", "!.vscode/settings.json", "!.vscode/launch.json", "!.vscode/tasks.json"),
            L("*.swp"),
            .. IntelligencePolicy.IgnoreLines.Select(line => L(line))
        ]),
        new GitIgnoreGroup(DotNet, "Backend .NET",
        [
            G("bin/"), G("obj/"), G(".vs/"), G("*.user"), G("*.suo"), G("*.rsuser"), G("TestResults/"), G("publish/"),
            G("coverage/"), G("*.coverage"), G("*.coveragexml"), G("BenchmarkDotNet.Artifacts/")
        ]),
        new GitIgnoreGroup(Node, "Frontend Node e TypeScript",
        [
            G("node_modules/"), G("dist/"), G("build/"), G(".vite/"), G("coverage/"), G(".turbo/"), G(".parcel-cache/"), G(".angular/"),
            G("storybook-static/"), G("*.tsbuildinfo"), G(".eslintcache"), G(".pnpm-store/"),
            G("npm-debug.log*"), G("yarn-debug.log*"), G("yarn-error.log*"), G("pnpm-debug.log*")
        ]),
        new GitIgnoreGroup(NodeNext, "Next.js", [G(".next/"), G("out/")]),
        new GitIgnoreGroup(NodeNuxt, "Nuxt", [G(".nuxt/"), G(".output/")]),
        new GitIgnoreGroup(NodeSvelteKit, "SvelteKit", [G(".svelte-kit/")]),
        new GitIgnoreGroup(Python, "Python",
        [
            G("__pycache__/"), G("*.py[cod]"), G(".venv/"), G("venv/"), G(".pytest_cache/"), G(".mypy_cache/"), G(".ruff_cache/"),
            G(".tox/"), G("*.egg-info/"), G("dist/"), G("build/"), G(".coverage"), G("htmlcov/"), G(".ipynb_checkpoints/")
        ]),
        new GitIgnoreGroup(Java, "Java e Kotlin",
        [
            G("target/"), G("build/"), G("out/"), G(".gradle/"), G("*.class"), G("hs_err_pid*"), G("*.iml"), G(".classpath"), G(".project"), G(".settings/")
        ]),
        new GitIgnoreGroup(Go, "Go", [G("bin/"), G("*.exe"), G("*.test"), G("*.out")]),
        new GitIgnoreGroup(Rust, "Rust", [G("target/"), G("**/*.rs.bk")]),
        new GitIgnoreGroup(Flutter, "Flutter e Dart",
        [
            G(".dart_tool/"), G(".packages"), G(".pub-cache/"), G(".pub/"), G("build/"), G(".flutter-plugins"), G(".flutter-plugins-dependencies"), G("*.iml")
        ]),
        new GitIgnoreGroup(Php, "PHP", [G("vendor/"), G(".phpunit.cache/"), G(".phpunit.result.cache")]),
        new GitIgnoreGroup(Ruby, "Ruby", [G(".bundle/"), G("vendor/bundle/"), G("tmp/"), G("log/"), G("coverage/")])
    }.ToDictionary(group => group.Id, StringComparer.Ordinal);

    // A ordem do .gitignore: o comum primeiro, depois cada stack na ordem em que o catálogo as conhece.
    private static readonly string[] Order =
        [Common, DotNet, Node, NodeNext, NodeNuxt, NodeSvelteKit, Python, Java, Go, Rust, Flutter, Php, Ruby];

    public static GitIgnoreGroup? Find(string id) => Groups.GetValueOrDefault(id);

    /// <summary>Os grupos das stacks pedidas (e sempre o comum), na ordem do catálogo; id desconhecido é ignorado.</summary>
    public static IReadOnlyList<GitIgnoreGroup> For(IEnumerable<string> stackIds)
    {
        var wanted = stackIds.ToHashSet(StringComparer.Ordinal);
        wanted.Add(Common);
        return [.. Order.Where(wanted.Contains).Select(id => Groups[id])];
    }

    public static IEnumerable<GitIgnoreGroup> All => Order.Select(id => Groups[id]);
}
