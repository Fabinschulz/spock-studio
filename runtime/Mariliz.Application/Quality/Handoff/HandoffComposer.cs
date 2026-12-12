using System.Text.RegularExpressions;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Quality.Handoff;

/// <summary>
/// A parte do handoff que é só conta: classifica arquivo de interface, agrupa telas, monta os cenários a partir do texto que já existe (critérios do
/// ticket e do pedido, rotas detectadas) e o rascunho do plano. Nenhum modelo, nenhuma leitura de disco e nenhuma rede.
/// </summary>
public static partial class HandoffComposer
{
    private static readonly HashSet<string> UiExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".tsx", ".jsx", ".vue", ".svelte", ".html", ".htm", ".css", ".scss", ".sass", ".less", ".astro"
    };

    // Código de script que só é interface quando mora num pacote com framework de interface.
    private static readonly HashSet<string> ScriptExtensions = new(StringComparer.OrdinalIgnoreCase) { ".ts", ".js", ".mjs" };

    [GeneratedRegex(@"(^|/)(login|log-in|signin|sign-in|entrar|auth|authenticate|account/login)(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LoginRoute();

    [GeneratedRegex(@"auth|jwt|oauth|oidc|login|session|client_?id|issuer|identity|keycloak", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AuthName();

    [GeneratedRegex(@"connectionstring|database_?url|db_(host|url|name|user)|postgres|mysql|mongo|redis", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DatabaseName();

    [GeneratedRegex(@"(?<![A-Za-z0-9])[A-Za-z][A-Za-z0-9]+-\d+")]
    private static partial Regex KeyInBranch();

    private static readonly HashSet<string> DataKinds = new(StringComparer.Ordinal) { "postgresql", "mysql", "mariadb", "sqlserver", "mongodb", "redis", "elasticsearch" };

    /// <summary>A chave do item (ABC-123) que o nome da branch traz, quando traz; o Spock escreve a branch em minúsculas (spock/abc-123-...), então a chave volta em maiúsculas. Serve só para achar os critérios do ticket de uma branch sem tarefa do ciclo.</summary>
    public static string? KeyOfBranch(string branch) => KeyInBranch().Match(branch) is { Success: true } match ? match.Value.ToUpperInvariant() : null;

    public static bool IsFrontendFile(ChangedFile file, IReadOnlyList<string> uiFolders)
    {
        var path = file.Path.Replace('\\', '/');
        if (KnowledgeSources.IsTest(path) || path.EndsWith(".d.ts", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) return false;
        var extension = System.IO.Path.GetExtension(path);
        if (UiExtensions.Contains(extension)) return true;
        return ScriptExtensions.Contains(extension) && uiFolders.Any(folder => folder.Length == 0 || path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase));
    }

    public static HandoffFrontend Frontend(EnvironmentDiscovery discovery, IReadOnlyList<HandoffFile> files)
    {
        var present = discovery.UiPackageFolders.Count > 0;
        var changed = files.Any(file => file.Frontend);
        var reason = (present, changed) switch
        {
            (false, false) => "O projeto não tem pacote de interface (React, Vue, Angular, Svelte, Next, Nuxt ou Vite) nem arquivo de tela alterado: não há o que validar no navegador.",
            (false, true) => "A mudança toca arquivo de interface, mas nenhum package.json declara um framework de interface: o motor não sabe como a aplicação é servida.",
            (true, false) => "O projeto tem interface, mas a mudança desta tarefa não toca arquivo de tela, estilo ou componente.",
            _ => "A mudança toca arquivo de interface."
        };
        return new HandoffFrontend(present, changed, discovery.Frameworks, reason);
    }

    public static IReadOnlyList<HandoffScreen> Screens(IReadOnlyList<ChangedSurface> changed) =>
    [
        .. changed
            .Where(entry => entry.Item.Kind is SurfaceKinds.Page or SurfaceKinds.Redirect && entry.Item.Path is not null && entry.Item.Path is not ("/*" or "*"))
            .GroupBy(entry => entry.Item.Path!, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.OrderBy(entry => RegressionReasons.IsDirect(entry.Reason) ? 0 : 1).First())
            .OrderBy(entry => RegressionReasons.IsDirect(entry.Reason) ? 0 : 1).ThenBy(entry => entry.Item.Path, StringComparer.Ordinal)
            .Take(HandoffLimits.MaxScreens)
            .Select(entry => new HandoffScreen(entry.Item.Path!, entry.Item.Kind, RegressionReasons.IsDirect(entry.Reason) ? HandoffReasons.Direct : HandoffReasons.Related,
                entry.Item.File, entry.Item.Line, SurfaceComparer.HasParameter(entry.Item.Path!)))
    ];

    public static IReadOnlyList<HandoffEndpoint> Endpoints(IReadOnlyList<ChangedSurface> changed) =>
    [
        .. changed
            .Where(entry => entry.Item.Kind == SurfaceKinds.Endpoint && entry.Item.Path is not null)
            .Select(entry => new HandoffEndpoint(entry.Item.Method ?? "GET", entry.Item.Path!, RegressionReasons.IsDirect(entry.Reason) ? HandoffReasons.Direct : HandoffReasons.Related, entry.Item.File))
            .Distinct()
            .Take(HandoffLimits.MaxScreens)
    ];

    /// <summary>Agrupa as telas pelo primeiro trecho do caminho (<c>/pedidos</c>, <c>/pedidos/:id</c> → "pedidos"). Não sabe nada do negócio: é só contagem de rota.</summary>
    public static IReadOnlyList<HandoffJourney> Journeys(IReadOnlyList<HandoffScreen> screens) =>
    [
        .. screens
            .GroupBy(screen => Segment(screen.Path), StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select((group, index) => new HandoffJourney($"j{index + 1}", group.Key.Length == 0 ? "Página inicial" : $"Telas de /{group.Key}", [.. group.Select(screen => screen.Path).Order(StringComparer.Ordinal)]))
    ];

    private static string Segment(string path) => path.Trim('/').Split('/', 2)[0];

    /// <summary>
    /// Os cenários sugeridos, cada um com a origem: critério do ticket, critério do pedido ao agente, ou a abertura de uma tela detectada. O texto de um
    /// critério é o que a pessoa escreveu; o Spock não o transforma em passos (isso é decisão de quem revisa o plano).
    /// </summary>
    public static IReadOnlyList<HandoffScenario> Scenarios(IReadOnlyList<HandoffScreen> screens, IReadOnlyList<string> ticket, IReadOnlyList<string> brief)
    {
        var scenarios = new List<HandoffScenario>();
        void AddCriteria(IReadOnlyList<string> criteria, string origin, string prefix)
        {
            foreach (var criterion in criteria)
            {
                if (scenarios.Count >= HandoffLimits.MaxScenarios) return;
                scenarios.Add(new HandoffScenario($"{prefix}-{scenarios.Count(item => item.Origin == origin) + 1}", Clip(criterion), origin, criterion, null, Executable: false));
            }
        }

        // O mesmo critério no ticket e no pedido não aparece duas vezes.
        AddCriteria(ticket, HandoffOrigins.TicketCriterion, "ticket");
        AddCriteria([.. brief.Where(item => !ticket.Contains(item, StringComparer.OrdinalIgnoreCase))], HandoffOrigins.BriefCriterion, "pedido");

        foreach (var screen in screens.Where(screen => !screen.Param && screen.Kind == SurfaceKinds.Page && screen.Reason == HandoffReasons.Direct))
        {
            if (scenarios.Count >= HandoffLimits.MaxScenarios) break;
            var number = scenarios.Count(item => item.Origin == HandoffOrigins.RouteSmoke) + 1;
            scenarios.Add(new HandoffScenario($"rota-{number}", Clip($"Abrir {screen.Path} e conferir que carrega sem erro no console"), HandoffOrigins.RouteSmoke, null, screen.Path, Executable: true));
        }
        return scenarios;
    }

    /// <summary>O rascunho do plano só com o que o motor sabe montar sem a pessoa: abrir a tela e conferir o console. A pessoa revisa, completa e aprova pelo fluxo da avaliação.</summary>
    public static AssessmentPlan? DraftPlan(IReadOnlyList<HandoffScenario> scenarios)
    {
        var executable = scenarios.Where(scenario => scenario.Executable && scenario.Path is not null).ToList();
        if (executable.Count == 0) return null;
        return new AssessmentPlan(PlanContract.Version,
            [.. executable.Select(scenario => new PlanScenario(scenario.Id, scenario.Title, [new PlanStep(StepKinds.Open, Path: scenario.Path), new PlanStep(StepKinds.ConsoleClean)]))]);
    }

    public static HandoffEnvironmentAdvice Environment(EnvironmentDiscovery discovery)
    {
        var port = discovery.StartCommands.Select(command => command.Port).FirstOrDefault(port => port is not null) ?? discovery.Ports.Cast<int?>().FirstOrDefault();
        var hint = port is { } found ? $"http://localhost:{found}" : null;
        var basis = port is null ? null : "Porta declarada nos arquivos de configuração do projeto; confira antes de usar.";
        return new HandoffEnvironmentAdvice(
            EnvironmentKinds.Local,
            "A mudança está na branch da tarefa, que o Spock não sabe se foi publicada: só a aplicação rodando a partir da worktree prova este código.",
            [EnvironmentKinds.Development, EnvironmentKinds.Staging],
            hint, basis);
    }

    public static IReadOnlyList<HandoffCredentialNeed> Credentials(EnvironmentDiscovery discovery, IReadOnlyList<HandoffScreen> screens, IReadOnlyList<ChangedSurface> allChanged)
    {
        var loginScreen = screens.Any(screen => LoginRoute().IsMatch(screen.Path)) || allChanged.Any(entry => entry.Item.Path is { } path && LoginRoute().IsMatch(path));
        var authNames = discovery.Variables.Where(variable => AuthName().IsMatch(variable.Name)).Select(variable => variable.Name).Take(3).ToList();
        if (!loginScreen && authNames.Count == 0) return [];
        var evidence = loginScreen ? "há tela de entrada nas rotas alteradas" : $"há variáveis de autenticação ({string.Join(", ", authNames)})";
        return [new HandoffCredentialNeed("test_user", $"A aplicação parece pedir login ({evidence}). Informe um usuário e uma senha de teste na avaliação: ficam só na memória do motor, por até 4 horas.")];
    }

    public static IReadOnlyList<HandoffDataNeed> Data(EnvironmentDiscovery discovery)
    {
        var needs = new List<HandoffDataNeed>();
        foreach (var service in discovery.Services.Where(service => DataKinds.Contains(service.Kind)))
            needs.Add(new HandoffDataNeed($"Um {service.Kind} com massa de teste (serviço '{service.Name}')", $"declarado em {service.Source}"));
        foreach (var variable in discovery.Variables.Where(variable => (!variable.Secret || variable.Name.Contains("connectionstring", StringComparison.OrdinalIgnoreCase)) && DatabaseName().IsMatch(variable.Name)).Take(5))
            needs.Add(new HandoffDataNeed($"Um banco de testes apontado por {variable.Name}", $"variável em {variable.Sources.FirstOrDefault() ?? "arquivo de modelo"}"));
        return [.. needs.DistinctBy(need => need.Description)];
    }

    private static string Clip(string text)
    {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= HandoffLimits.MaxTitle ? line : line[..(HandoffLimits.MaxTitle - 1)].TrimEnd() + "…";
    }
}
