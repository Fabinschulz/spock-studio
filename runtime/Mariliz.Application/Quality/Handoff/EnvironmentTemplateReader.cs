using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Handoff;

/// <summary>Tudo o que se descobre do projeto sem abrir um arquivo de configuração real. Só nomes, comandos sem valor e portas.</summary>
/// <param name="Frameworks">Os frameworks de interface achados nos <c>package.json</c>.</param>
/// <param name="UiPackageFolders">As pastas dos pacotes que têm framework de interface (<c>""</c> é a raiz).</param>
/// <param name="TemplatesRead">Os arquivos de modelo que foram lidos, para a pessoa ver de onde veio cada nome.</param>
public sealed record EnvironmentDiscovery(
    IReadOnlyList<HandoffVariable> Variables,
    IReadOnlyList<StartCommand> StartCommands,
    IReadOnlyList<ExternalService> Services,
    IReadOnlyList<int> Ports,
    IReadOnlyList<string> Frameworks,
    IReadOnlyList<string> UiPackageFolders,
    IReadOnlyList<string> Stacks,
    IReadOnlyList<string> TemplatesRead,
    IReadOnlyList<string> Limitations);

/// <summary>
/// Descobre as variáveis de ambiente, os comandos de inicialização, os serviços externos e as portas de um projeto a partir dos arquivos de
/// <b>exemplo</b>: <c>.env.example</c>, <c>.env.sample</c>, <c>.env.template</c>, <c>appsettings*.json</c>, <c>docker-compose*.yml</c> e os scripts do
/// <c>package.json</c>. O <c>.env</c> de verdade nunca é aberto. O que sai é o nome: o valor é lido num instante só para saber se o modelo traz um
/// valor utilizável (um booleano) e some em seguida; nada dele vai para o resultado, para log, para erro nem para o disco.
/// </summary>
public static partial class EnvironmentTemplateReader
{
    private const int MaxFileBytes = 256 * 1024;
    private const int MaxScanDepth = 5;

    private static readonly string[] ScriptNames = ["dev", "start", "serve", "preview", "develop"];

    // O que torna um nome "provável segredo": a decisão é pelo nome, não pelo valor.
    [GeneratedRegex(@"token|secret|passw|pwd|credential|private|apikey|api_key|api-key|connectionstring|connection_string|dsn|(^|[_\-.])key($|[_\-.])|(^|[a-z])Key$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SecretName();

    // Só arquivos de modelo: o sufixo example/sample/template/dist é obrigatório. ".env", ".env.local" e ".env.production" não casam.
    [GeneratedRegex(@"^(\.env(\.[a-z0-9_-]+)*\.(example|sample|template|dist|tpl)|(example|sample|template)\.env)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnvTemplateFile();

    // appsettings.json e os de ambiente de desenvolvimento ou de exemplo; o de produção, o local e o de segredos não se abrem.
    [GeneratedRegex(@"^appsettings(\.(development|dev|example|sample|template|staging))?\.json$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AppSettingsFile();

    [GeneratedRegex(@"^(docker-)?compose(\.[a-z0-9_-]+)*\.ya?ml$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComposeFile();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]{0,127}$")]
    private static partial Regex VariableName();

    // Placeholders comuns: vazio, <valor>, {{valor}}, ${valor}, changeme, your-..., xxx, TODO.
    [GeneratedRegex(@"^\s*$|^<[^>]*>$|^\{\{.*\}\}$|^\$\{.*\}$|change.?me|your[-_ ]|^x{3,}$|^todo$|^replace|^insert|^example|^placeholder|^\*{3,}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)(:?[-?+][^}]*)?\}")]
    private static partial Regex ComposeReference();

    [GeneratedRegex(@"(?:--port|-p)[ =](\d{2,5})\b|\bPORT=(\d{2,5})\b")]
    private static partial Regex ScriptPort();

    [GeneratedRegex(@"\b([A-Z_][A-Z0-9_]*)=(\S+)")]
    private static partial Regex ScriptAssignment();

    [GeneratedRegex(@"\bport\s*:\s*(\d{2,5})\b")]
    private static partial Regex ConfigPort();

    [GeneratedRegex(@"""?(?<host>\d{2,5})\s*:\s*\d{2,5}(?:/\w+)?""?\s*$")]
    private static partial Regex ComposePort();

    [GeneratedRegex(@"localhost:(\d{2,5})|127\.0\.0\.1:(\d{2,5})|\[::1\]:(\d{2,5})", RegexOptions.IgnoreCase)]
    private static partial Regex LocalUrlPort();

    private static readonly (string Needle, string Kind)[] ServiceKinds =
    [
        ("postgres", "postgresql"), ("mysql", "mysql"), ("mariadb", "mariadb"), ("mssql", "sqlserver"), ("sqlserver", "sqlserver"), ("sql-server", "sqlserver"),
        ("mongo", "mongodb"), ("redis", "redis"), ("rabbitmq", "rabbitmq"), ("kafka", "kafka"), ("elasticsearch", "elasticsearch"), ("opensearch", "elasticsearch"),
        ("minio", "object-storage"), ("localstack", "aws-local"), ("mailhog", "smtp"), ("mailpit", "smtp"), ("keycloak", "identity"), ("memcached", "memcached")
    ];

    private static readonly HashSet<string> UiPackages = new(StringComparer.Ordinal)
    {
        "react", "react-dom", "vue", "@angular/core", "svelte", "@sveltejs/kit", "next", "nuxt", "solid-js", "preact", "astro", "@remix-run/react", "vite"
    };

    private sealed class Accumulator
    {
        public readonly Dictionary<string, (bool Secret, bool NeedsValue, SortedSet<string> Sources)> Variables = new(StringComparer.Ordinal);
        public readonly List<StartCommand> Commands = [];
        public readonly List<ExternalService> Services = [];
        public readonly SortedSet<int> Ports = [];
        public readonly SortedSet<string> Frameworks = new(StringComparer.Ordinal);
        public readonly List<string> UiFolders = [];
        public readonly SortedSet<string> Stacks = new(StringComparer.Ordinal);
        public readonly List<string> Read = [];
        public readonly List<string> Limits = [];

        public void Variable(string name, string source, bool placeholder)
        {
            if (!VariableName().IsMatch(name)) return;
            var secret = SecretName().IsMatch(name);
            var needs = placeholder || secret;
            if (Variables.TryGetValue(name, out var known))
            {
                known.Sources.Add(source);
                Variables[name] = (known.Secret, known.NeedsValue || needs, known.Sources);
            }
            else if (Variables.Count < HandoffLimits.MaxVariables)
            {
                Variables[name] = (secret, needs, [source]);
            }
        }
    }

    public static EnvironmentDiscovery Read(IProjectFiles project)
    {
        var acc = new Accumulator();
        var paths = project.EnumerateFiles("", MaxScanDepth);

        foreach (var path in paths.Order(StringComparer.Ordinal))
        {
            var name = path[(path.LastIndexOf('/') + 1)..];
            if (EnvTemplateFile().IsMatch(name)) Guard(acc, path, () => ReadEnvTemplate(project, path, acc));
            else if (AppSettingsFile().IsMatch(name)) Guard(acc, path, () => ReadAppSettings(project, path, acc));
            else if (ComposeFile().IsMatch(name)) Guard(acc, path, () => ReadCompose(project, path, acc));
            else if (name.Equals("package.json", StringComparison.OrdinalIgnoreCase)) Guard(acc, path, () => ReadPackage(project, path, acc));
            else if (name.Equals("launchSettings.json", StringComparison.OrdinalIgnoreCase)) Guard(acc, path, () => ReadLaunchSettings(project, path, acc));
            else if (name.StartsWith("vite.config.", StringComparison.OrdinalIgnoreCase)) Guard(acc, path, () => ReadViteConfig(project, path, acc));
            else if (name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)) Guard(acc, path, () => ReadProject(project, path, acc));
            else DetectStack(name, acc);
        }

        if (acc.Variables.Count >= HandoffLimits.MaxVariables)
            acc.Limits.Add($"Só os primeiros {HandoffLimits.MaxVariables} nomes de variável foram listados.");
        if (acc.Read.Count == 0)
            acc.Limits.Add("O projeto não tem arquivo de modelo de configuração (.env.example, appsettings, docker-compose, package.json): as variáveis e os comandos não puderam ser descobertos.");
        acc.Limits.Add("Só os nomes das variáveis são lidos, de arquivos de modelo. O .env de verdade nunca é aberto e nenhum valor é guardado.");

        var variables = acc.Variables
            .OrderByDescending(entry => entry.Value.NeedsValue).ThenByDescending(entry => entry.Value.Secret).ThenBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new HandoffVariable(entry.Key, entry.Value.Secret, entry.Value.NeedsValue, [.. entry.Value.Sources.Take(HandoffLimits.MaxSourceFiles)]))
            .ToList();
        return new EnvironmentDiscovery(variables, [.. acc.Commands], [.. acc.Services], [.. acc.Ports], [.. acc.Frameworks], [.. acc.UiFolders], [.. acc.Stacks], [.. acc.Read], acc.Limits);
    }

    // Um arquivo ilegível ou malformado vira um aviso com o nome do arquivo, nunca com o texto dele: o erro do parser costuma citar o conteúdo.
    private static void Guard(Accumulator acc, string path, Action read)
    {
        try
        {
            read();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            acc.Limits.Add($"{path}: não foi possível ler este arquivo de modelo.");
        }
    }

    private static string? Text(IProjectFiles project, string path, Accumulator acc)
    {
        var bytes = project.ReadBytes(path);
        if (bytes is null) return null;
        if (bytes.Length > MaxFileBytes)
        {
            acc.Limits.Add($"{path}: passa de {MaxFileBytes / 1024} KB e não foi lido.");
            return null;
        }
        acc.Read.Add(path);
        return Encoding.UTF8.GetString(bytes);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // .env.example
    // ---------------------------------------------------------------------------------------------------------------

    private static void ReadEnvTemplate(IProjectFiles project, string path, Accumulator acc)
    {
        if (Text(project, path, acc) is not { } text) return;
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].TrimStart();
            var equals = line.IndexOf('=');
            if (equals <= 0) continue;
            var value = line[(equals + 1)..].Trim().Trim('"', '\'');
            acc.Variable(line[..equals].Trim(), path, Placeholder().IsMatch(value));
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // appsettings*.json: a chave vira NomeDaSecao__NomeDaChave, que é como o ASP.NET a lê do ambiente.
    // ---------------------------------------------------------------------------------------------------------------

    private static void ReadAppSettings(IProjectFiles project, string path, Accumulator acc)
    {
        if (Text(project, path, acc) is not { } text) return;
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        Walk(document.RootElement, "", path, acc, 0);
    }

    private static void Walk(JsonElement element, string prefix, string source, Accumulator acc, int depth)
    {
        if (depth > 8) return;
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (depth == 0 && property.Name is "Logging" or "AllowedHosts" or "Serilog") continue;
                    Walk(property.Value, prefix.Length == 0 ? property.Name : $"{prefix}__{property.Name}", source, acc, depth + 1);
                }
                break;
            case JsonValueKind.Array:
                // Uma lista de itens não vira um nome por item: o nome da lista basta.
                if (prefix.Length > 0) acc.Variable(prefix, source, placeholder: element.GetArrayLength() == 0);
                break;
            case JsonValueKind.String:
                if (prefix.Length > 0) acc.Variable(prefix, source, Placeholder().IsMatch(element.GetString() ?? ""));
                break;
            case JsonValueKind.Null:
                if (prefix.Length > 0) acc.Variable(prefix, source, placeholder: true);
                break;
            default:
                if (prefix.Length > 0) acc.Variable(prefix, source, placeholder: false);
                break;
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // docker-compose*.yml, lido por linha: o suficiente para nomes de serviço, imagem, porta e variável, sem um parser de YAML.
    // ---------------------------------------------------------------------------------------------------------------

    private static void ReadCompose(IProjectFiles project, string path, Accumulator acc)
    {
        if (Text(project, path, acc) is not { } text) return;
        string? service = null;
        string? image = null;
        int? port = null;
        var flushed = true;
        var section = "";
        var sectionIndent = -1;

        void Flush()
        {
            if (flushed || service is null) return;
            var kind = image is null ? null : ServiceKinds.FirstOrDefault(entry => image.Contains(entry.Needle, StringComparison.OrdinalIgnoreCase)).Kind;
            kind ??= ServiceKinds.FirstOrDefault(entry => service.Contains(entry.Needle, StringComparison.OrdinalIgnoreCase)).Kind;
            if (kind is not null) acc.Services.Add(new ExternalService(service, kind, path, port));
            flushed = true;
        }

        var inServices = false;
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            foreach (Match match in ComposeReference().Matches(raw))
                acc.Variable(match.Groups[1].Value, path, placeholder: !match.Groups[2].Success || match.Groups[2].Value.StartsWith(":?") || match.Groups[2].Value.StartsWith('?'));

            if (raw.TrimStart().StartsWith('#') || raw.Trim().Length == 0) continue;
            var indent = raw.Length - raw.TrimStart().Length;
            var line = raw.Trim();

            if (indent == 0)
            {
                Flush();
                inServices = line.StartsWith("services:", StringComparison.Ordinal);
                service = null;
                section = "";
                continue;
            }
            if (!inServices) continue;

            if (indent == 2 && line.EndsWith(':'))
            {
                Flush();
                service = line.TrimEnd(':').Trim('"', '\'');
                image = null;
                port = null;
                flushed = false;
                section = "";
                continue;
            }
            if (service is null) continue;

            if (indent <= sectionIndent && !line.StartsWith('-')) section = "";
            if (line.StartsWith("image:", StringComparison.Ordinal)) image = line[6..].Trim().Trim('"', '\'');
            else if (line is "environment:" or "ports:")
            {
                section = line.TrimEnd(':');
                sectionIndent = indent;
            }
            else if (line.StartsWith("environment:", StringComparison.Ordinal) || line.StartsWith("ports:", StringComparison.Ordinal))
            {
                section = "";
            }
            else if (section == "environment") EnvironmentLine(line, path, acc);
            else if (section == "ports" && ComposePort().Match(line) is { Success: true } hit && int.TryParse(hit.Groups["host"].Value, out var host))
            {
                port ??= host;
                acc.Ports.Add(host);
            }
        }
        Flush();
    }

    // "- NOME=valor", "- NOME" ou "NOME: valor". Só o nome interessa; o valor decide apenas se é placeholder.
    private static void EnvironmentLine(string line, string path, Accumulator acc)
    {
        var entry = line.StartsWith('-') ? line[1..].Trim() : line;
        var split = entry.IndexOfAny(['=', ':']);
        if (split < 0)
        {
            acc.Variable(entry.Trim('"', '\''), path, placeholder: true);
            return;
        }
        acc.Variable(entry[..split].Trim().Trim('"', '\''), path, Placeholder().IsMatch(entry[(split + 1)..].Trim().Trim('"', '\'')));
    }

    // ---------------------------------------------------------------------------------------------------------------
    // package.json, launchSettings.json, vite.config, *.csproj
    // ---------------------------------------------------------------------------------------------------------------

    private static void ReadPackage(IProjectFiles project, string path, Accumulator acc)
    {
        if (Text(project, path, acc) is not { } text) return;
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return;
        var folder = path.Contains('/') ? path[..path.LastIndexOf('/')] : "";
        acc.Stacks.Add("node");

        var ui = false;
        foreach (var section in new[] { "dependencies", "devDependencies" })
        {
            if (!root.TryGetProperty(section, out var deps) || deps.ValueKind != JsonValueKind.Object) continue;
            foreach (var dependency in deps.EnumerateObject().Where(dependency => UiPackages.Contains(dependency.Name)))
            {
                ui = true;
                acc.Frameworks.Add(dependency.Name);
            }
        }
        if (ui && !acc.UiFolders.Contains(folder, StringComparer.Ordinal)) acc.UiFolders.Add(folder);

        if (!root.TryGetProperty("scripts", out var scripts) || scripts.ValueKind != JsonValueKind.Object) return;
        var manager = PackageManager(project, folder);
        foreach (var script in scripts.EnumerateObject())
        {
            if (script.Value.ValueKind != JsonValueKind.String || !IsStartScript(script.Name)) continue;
            var command = script.Value.GetString() ?? "";
            int? port = null;
            if (ScriptPort().Match(command) is { Success: true } hit)
                port = int.Parse(hit.Groups[1].Success ? hit.Groups[1].Value : hit.Groups[2].Value);
            foreach (Match assignment in ScriptAssignment().Matches(command))
                acc.Variable(assignment.Groups[1].Value, path, placeholder: false);
            if (port is { } found) acc.Ports.Add(found);
            var shown = $"{manager} run {script.Name}";
            acc.Commands.Add(new StartCommand(path, script.Name, folder.Length == 0 ? shown : $"{shown}  (em {folder}/)", port));
        }
    }

    private static bool IsStartScript(string name)
    {
        var head = name.Split(':')[0];
        return ScriptNames.Contains(head, StringComparer.OrdinalIgnoreCase);
    }

    private static string PackageManager(IProjectFiles project, string folder)
    {
        string At(string file) => folder.Length == 0 ? file : $"{folder}/{file}";
        if (project.FileExists(At("pnpm-lock.yaml")) || project.FileExists("pnpm-lock.yaml")) return "pnpm";
        if (project.FileExists(At("yarn.lock")) || project.FileExists("yarn.lock")) return "yarn";
        return "npm";
    }

    private static void ReadLaunchSettings(IProjectFiles project, string path, Accumulator acc)
    {
        if (Text(project, path, acc) is not { } text) return;
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 });
        if (!document.RootElement.TryGetProperty("profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Object) return;
        foreach (var profile in profiles.EnumerateObject())
        {
            if (!profile.Value.TryGetProperty("applicationUrl", out var urls) || urls.ValueKind != JsonValueKind.String) continue;
            foreach (Match match in LocalUrlPort().Matches(urls.GetString() ?? ""))
                foreach (var group in match.Groups.Cast<Group>().Skip(1).Where(group => group.Success))
                    if (int.TryParse(group.Value, out var port)) acc.Ports.Add(port);
        }
    }

    private static void ReadViteConfig(IProjectFiles project, string path, Accumulator acc)
    {
        if (Text(project, path, acc) is not { } text) return;
        if (ConfigPort().Match(text) is { Success: true } hit && int.TryParse(hit.Groups[1].Value, out var port)) acc.Ports.Add(port);
    }

    private static void ReadProject(IProjectFiles project, string path, Accumulator acc)
    {
        acc.Stacks.Add("dotnet");
        var bytes = project.ReadBytes(path);
        if (bytes is null || bytes.Length > MaxFileBytes) return;
        var text = Encoding.UTF8.GetString(bytes);
        if (!text.Contains("Microsoft.NET.Sdk.Web", StringComparison.Ordinal)) return;
        acc.Read.Add(path);
        acc.Commands.Add(new StartCommand(path, "dotnet run", $"dotnet run --project {path}", null));
    }

    private static void DetectStack(string fileName, Accumulator acc)
    {
        if (fileName.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || fileName.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)) acc.Stacks.Add("dotnet");
        else if (fileName is "pyproject.toml" or "requirements.txt" or "Pipfile" or "setup.py") acc.Stacks.Add("python");
        else if (fileName is "pom.xml" or "build.gradle" or "build.gradle.kts") acc.Stacks.Add("java");
        else if (fileName == "go.mod") acc.Stacks.Add("go");
        else if (fileName == "Cargo.toml") acc.Stacks.Add("rust");
        else if (fileName == "composer.json") acc.Stacks.Add("php");
        else if (fileName == "Gemfile") acc.Stacks.Add("ruby");
    }
}
