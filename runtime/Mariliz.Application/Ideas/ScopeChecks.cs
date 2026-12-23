using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Discovery;
using Mariliz.Application.Harness;
using Mariliz.Application.Scaffold;
using static Mariliz.Application.Ideas.IdeaChecks;

namespace Mariliz.Application.Ideas;

// O escopo é a decisão da pessoa e a arquitetura obedece: o modelo (ou o agente) que propõe backend onde só o frontend foi pedido
// erra de forma que o esqueleto repetiria. O motor confere pela área e pela tecnologia da stack, sem interpretar prosa.
internal static partial class ScopeChecks
{
    private static readonly HashSet<string> BackendAreas = ["backend", "back-end", "back end", "servidor", "servico", "servicos", "api"];
    private static readonly HashSet<string> FrontendAreas = ["frontend", "front-end", "front end", "interface", "ui"];
    private static readonly HashSet<string> ServerTechnologies = [Technologies.Dotnet.Id, Technologies.Python.Id, Technologies.Java.Id, Technologies.Go.Id,
        Technologies.Rust.Id, Technologies.Php.Id, Technologies.Ruby.Id, Technologies.Cpp.Id];
    private static readonly HashSet<string> InterfaceTechnologies = [Technologies.React.Id, Technologies.Angular.Id, Technologies.Nextjs.Id, Technologies.Flutter.Id];

    [GeneratedRegex(@"\b(nestjs|express|fastify|koa|hapi)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NodeServer();

    public static IdeaCheck For(JsonObject architecture, ProjectScope scope)
    {
        var stack = Objects(architecture, "stack");
        var problems = new List<string>();

        if (scope.Create == ScopeCreate.Frontend)
        {
            foreach (var item in stack.Where(IsBackendToCreate))
                problems.Add($"a stack escolhe backend a criar ({Describe(item)}); o escopo é só o frontend, então tire essa escolha da stack e cite o backend existente em \"integrations\"");
            if (scope.ExistingApi is { } api && !CitesExisting(architecture, api))
                problems.Add($"\"integrations\" precisa citar o sistema existente ({api.Location}) e para que o frontend o usa");
        }
        else if (scope.Create == ScopeCreate.Backend)
        {
            foreach (var item in stack.Where(IsFrontendToCreate))
                problems.Add($"a stack escolhe frontend a criar ({Describe(item)}); o escopo é só o backend, então tire essa escolha da stack");
        }

        var label = scope.Create switch
        {
            ScopeCreate.Frontend => "Respeita o escopo (só o frontend): sem backend a criar, e o sistema existente aparece em integrações",
            ScopeCreate.Backend => "Respeita o escopo (só o backend): sem frontend a criar",
            _ => "Respeita o escopo (frontend e backend)"
        };
        return new IdeaCheck("scope", label, problems.Count == 0, problems.Count == 0 ? null : string.Join("; ", problems.Take(6)));
    }

    // Com o escopo declarado, o Spock vai criar o projeto a partir desta stack: o que o criador recusa não pode passar no desenho, senão a
    // recusa só aparece depois de aprovado e gravado, sem nada criado.
    public static IdeaCheck Creatable(JsonObject architecture, ProjectScope scope)
    {
        var stack = Objects(architecture, "stack")
            .Select(item => ArchitectureDocuments.Planned(Text(item, "area"), Text(item, "choice"), ""))
            .OfType<PlannedStack>().ToList();
        var problems = new List<string>();
        ScaffoldPlans.Parts(stack, scope, problems, []);
        return new IdeaCheck("creatable", "O que a stack manda criar é o que o Spock cria: API .NET e frontend React com Vite",
            problems.Count == 0, problems.Count == 0 ? null : string.Join(" ", problems.Take(6)));
    }

    private static bool IsBackendToCreate(JsonObject item)
    {
        var area = Area(item);
        if (FrontendAreas.Contains(area)) return false;
        if (BackendAreas.Contains(area)) return true;
        var choice = Text(item, "choice");
        return Technologies.Named(choice) is { } technology && ServerTechnologies.Contains(technology.Id) || NodeServer().IsMatch(choice);
    }

    internal static bool IsFrontendToCreate(JsonObject item)
    {
        if (FrontendAreas.Contains(Area(item))) return true;
        return !BackendAreas.Contains(Area(item)) && Technologies.Named(Text(item, "choice")) is { } technology && InterfaceTechnologies.Contains(technology.Id);
    }

    // Cita o sistema existente: a localização inteira ou o que a identifica (o host do endereço, a pasta, o nome do repositório).
    private static bool CitesExisting(JsonObject architecture, ExistingApi api)
    {
        var tokens = new List<string> { api.Location };
        if (Key(api) is { Length: > 0 } key) tokens.Add(key);
        return Strings(architecture, "integrations").Any(line => tokens.Any(token => line.Contains(token, StringComparison.OrdinalIgnoreCase)));
    }

    private static string Key(ExistingApi api)
    {
        if (api.Kind != ExistingApiKinds.Local && Uri.TryCreate(api.Location, UriKind.Absolute, out var uri)) return uri.Host;
        var segments = api.Location.Split('/', '\\', ':').Where(segment => segment.Length > 0).ToList();
        var last = segments.LastOrDefault() ?? "";
        return last.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? last[..^4] : last;
    }

    private static string Describe(JsonObject item) => $"{Text(item, "area")}: {Text(item, "choice")}";

    private static string Area(JsonObject item) => Plain(Text(item, "area"));

    private static string Plain(string value)
    {
        var text = new StringBuilder();
        foreach (var c in value.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) text.Append(char.ToLowerInvariant(c));
        return text.ToString().Trim();
    }
}
