using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Mariliz.Application.Design;
using Mariliz.Application.GitIgnore;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Scaffold;

public sealed record ScaffoldCheck(string Id, string Part, string Label, bool Passed, string? Detail);

// O que o agente criou, conferido contra o plano só pelos arquivos: SDK, alvo e referências do .NET, Node e versões exatas do
// frontend, o passo de testes (script, bibliotecas e ao menos um teste), a autenticação que o contrato declara e o registro. Build
// e testes ficam com o agente, que roda os comandos de verificação do plano.
public static partial class ScaffoldChecks
{
    public static IReadOnlyList<ScaffoldCheck> Check(IProjectFiles files, ScaffoldPlan plan)
    {
        if (!plan.Supported) return [];
        var byId = plan.Technologies.ToDictionary(technology => technology.Id);
        var checks = new List<ScaffoldCheck>();
        if (plan.Backend) checks.AddRange(Backend(files, plan.ProjectName, byId["dotnet"]));
        if (plan.Frontend)
        {
            var auth = ScaffoldPlans.Auth(plan);
            checks.AddRange(Frontend(files, plan.FrontendDirectory, byId["node"], byId["react"], byId["vite"]));
            checks.AddRange(HttpLayer(files, plan.FrontendDirectory, auth, byId["axios"], byId["zod"], byId["tanstack-query"]));
            checks.AddRange(TestLayer(files, plan.FrontendDirectory, byId));
            if (InterfaceDecision.Read(files) is { UsesKit: true }) checks.AddRange(UiKitLayer(files, plan.FrontendDirectory));
            if (plan.Steps.Any(step => step.File == ScaffoldLayout.LayoutFile)) checks.AddRange(ShellLayer(files, plan));
            if (plan.Steps.Any(step => step.File == ScaffoldStructure.ArchitectureTestFile)) checks.AddRange(StructureLayer(files, plan));
        }
        checks.Add(GitIgnoreCheck(files, plan));
        checks.Add(ComposeCheck(files, plan));
        checks.Add(RecordCheck(files, plan));
        return checks;
    }

    private static IEnumerable<ScaffoldCheck> Backend(IProjectFiles files, string name, ScaffoldTechnology dotnet)
    {
        var framework = ScaffoldPlans.TargetFramework(dotnet.Cycle);
        var sdk = ScaffoldPlans.SdkVersion(dotnet.Cycle);
        var api = $"{ScaffoldPlans.BackendFolder}/src/{ScaffoldPlans.ApiProject(name)}/{ScaffoldPlans.ApiProject(name)}.csproj";
        var tests = $"{ScaffoldPlans.BackendFolder}/tests/{ScaffoldPlans.TestProject(name)}/{ScaffoldPlans.TestProject(name)}.csproj";

        var global = Json(files.ReadText($"{ScaffoldPlans.BackendFolder}/global.json"));
        var sdkVersion = global?["sdk"]?["version"]?.GetValue<string>();
        var rollForward = global?["sdk"]?["rollForward"]?.GetValue<string>();
        yield return Check("sdk", ScaffoldPlans.Backend, $"backend/global.json fixa o SDK {sdk} com rollForward latestFeature",
            sdkVersion == sdk && rollForward == "latestFeature", global is null ? "arquivo ausente" : $"{sdkVersion} {rollForward}");

        var apiProject = Project(files.ReadText(api));
        yield return Check("api", ScaffoldPlans.Backend, $"A API existe em {api}, com o SDK Web e alvo {framework}",
            apiProject is not null && apiProject.Sdk == "Microsoft.NET.Sdk.Web" && apiProject.Framework == framework,
            apiProject is null ? "projeto ausente" : $"{apiProject.Sdk} {apiProject.Framework}");

        var testProject = Project(files.ReadText(tests));
        var referencesApi = testProject?.References.Any(reference => reference.EndsWith(ScaffoldPlans.ApiProject(name) + ".csproj", StringComparison.OrdinalIgnoreCase)) == true;
        yield return Check("tests", ScaffoldPlans.Backend, $"O projeto de testes existe em {tests}, com alvo {framework} e referência à API",
            testProject is not null && testProject.Framework == framework && referencesApi,
            testProject is null ? "projeto ausente" : $"{testProject.Framework}{(referencesApi ? "" : ", sem referência à API")}");

        var solution = Solution(files);
        var listed = solution is not null
                     && solution.Contains(ScaffoldPlans.ApiProject(name) + ".csproj", StringComparison.OrdinalIgnoreCase)
                     && solution.Contains(ScaffoldPlans.TestProject(name) + ".csproj", StringComparison.OrdinalIgnoreCase);
        yield return Check("solution", ScaffoldPlans.Backend, $"A solução {name} em backend/ lista a API e os testes", listed,
            solution is null ? "solução ausente" : null);

        var image = ScaffoldDocker.BackendImage(dotnet.Cycle, "aspnet");
        var dockerfile = files.ReadText($"{ScaffoldPlans.BackendFolder}/Dockerfile");
        yield return Check("docker-backend", ScaffoldDocker.Part, $"backend/Dockerfile publica a API sobre a imagem {image}",
            dockerfile is not null && dockerfile.Contains(image, StringComparison.Ordinal), dockerfile is null ? "arquivo ausente" : "a imagem do plano não aparece");
    }

    private static IEnumerable<ScaffoldCheck> Frontend(IProjectFiles files, string directory, ScaffoldTechnology node, ScaffoldTechnology react, ScaffoldTechnology vite)
    {
        string At(string path) => ScaffoldPlans.InFrontend(directory, path);
        var nvmrc = files.ReadText(At(".nvmrc"))?.Trim();
        yield return Check("node", ScaffoldPlans.Frontend, $"{At(".nvmrc")} fixa o Node {node.Version}", nvmrc == node.Version, nvmrc ?? "arquivo ausente");

        var package = Json(files.ReadText(At("package.json")));
        var dependencies = package?["dependencies"] as JsonObject;
        var devDependencies = package?["devDependencies"] as JsonObject;
        var reactVersion = Version(dependencies, "react");
        var domVersion = Version(dependencies, "react-dom");
        yield return Check("react", ScaffoldPlans.Frontend, $"{At("package.json")} fixa react e react-dom em {react.Version}, sem faixa",
            reactVersion == react.Version && domVersion == react.Version,
            package is null ? "package.json ausente" : $"react {reactVersion ?? "ausente"}, react-dom {domVersion ?? "ausente"}");

        var viteVersion = Version(devDependencies, "vite");
        yield return Check("vite", ScaffoldPlans.Frontend, $"{At("package.json")} fixa o vite em {vite.Version}, sem faixa",
            viteVersion == vite.Version, package is null ? "package.json ausente" : $"vite {viteVersion ?? "ausente"}");

        var scripts = package?["scripts"] as JsonObject;
        var hasScripts = scripts?["build"] is not null && scripts["lint"] is not null;
        yield return Check("scripts", ScaffoldPlans.Frontend, $"{At("package.json")} tem os scripts build e lint do template", hasScripts, null);

        // O template do Vite não traz teste: sem o script, a verificação do plano (npm run test) não tem o que rodar.
        var testScript = Version(scripts, "test");
        yield return Check("test-script", ScaffoldFrontend.TestPart, $"{At("package.json")} tem o script test, que roda o Vitest",
            testScript?.Contains("vitest", StringComparison.Ordinal) == true,
            package is null ? "package.json ausente" : testScript is null ? "sem o script test" : $"test: {testScript}");

        var locked = files.FileExists(At("package-lock.json"));
        yield return Check("lockfile", ScaffoldPlans.Frontend, $"{At("package-lock.json")} existe: as dependências foram instaladas", locked, null);

        var image = $"node:{ScaffoldDocker.NodeMajor(node.Version)}-";
        var dockerfile = files.ReadText(At("Dockerfile"));
        var nginx = files.FileExists(At("nginx.conf.template"));
        yield return Check("docker-frontend", ScaffoldDocker.Part, $"{At("Dockerfile")} compila sobre a imagem {image}… e serve com o {At("nginx.conf.template")}",
            dockerfile is not null && dockerfile.Contains(image, StringComparison.Ordinal) && nginx,
            dockerfile is null ? "arquivo ausente" : !nginx ? "nginx.conf.template ausente" : "a imagem do plano não aparece");
    }

    // O .gitignore do template do Vite não traz .env nem os de uma raiz que já tinha outro: sem a conferência, bin, obj, node_modules e
    // dist iriam para o repositório. A regra é a mesma que gerou o passo do plano, então "ok" quer dizer que não falta nenhuma.
    private static ScaffoldCheck GitIgnoreCheck(IProjectFiles files, ScaffoldPlan plan)
    {
        string[] stacks = [.. plan.Backend ? [GitIgnoreCatalog.DotNet] : (string[])[], .. plan.Frontend ? [GitIgnoreCatalog.Node] : (string[])[]];
        var proposal = GitIgnorePlanner.Propose(files, stacks);
        var what = string.Join(", ", new[] { plan.Backend ? "bin, obj" : null, plan.Frontend ? "node_modules, dist" : null, ".env" }.Where(item => item is not null));
        return Check("gitignore", ScaffoldPlans.GitIgnorePart, $"O .gitignore da raiz ignora {what}",
            proposal.State == GitIgnoreStates.Ok,
            proposal.State switch
            {
                GitIgnoreStates.Create => "arquivo ausente",
                GitIgnoreStates.Complement => $"falta {string.Join(", ", proposal.Added.Take(6))}{(proposal.Added.Count > 6 ? "…" : "")}",
                _ => proposal.Message
            });
    }

    // A camada HTTP do frontend: as três dependências em versão exata, os arquivos-chave, a autenticação do contrato, o alias @/ e o provider do TanStack Query.
    private static IEnumerable<ScaffoldCheck> HttpLayer(IProjectFiles files, string directory, FrontendAuth auth, ScaffoldTechnology axios, ScaffoldTechnology zod, ScaffoldTechnology query)
    {
        string At(string path) => ScaffoldPlans.InFrontend(directory, path);
        var dependencies = Json(files.ReadText(At("package.json")))?["dependencies"] as JsonObject;
        var found = new[] { ("axios", axios), ("zod", zod), ("@tanstack/react-query", query) }
            .Select(item => (item.Item1, Expected: item.Item2.Version, Actual: Version(dependencies, item.Item1))).ToList();
        yield return Check("http-deps", ScaffoldFrontend.Part,
            $"{At("package.json")} fixa axios {axios.Version}, zod {zod.Version} e @tanstack/react-query {query.Version}, sem faixa",
            found.All(item => item.Actual == item.Expected),
            dependencies is null ? "package.json ausente" : string.Join(", ", found.Select(item => $"{item.Item1} {item.Actual ?? "ausente"}")));

        var missing = ScaffoldFrontend.KeyFiles(auth).Where(path => !files.FileExists(At(path))).ToList();
        yield return Check("http-layer", ScaffoldFrontend.Part, $"A camada HTTP existe em {At(ScaffoldFrontend.ApiFolder)} (http, {(auth.HasInterceptor ? "autenticação, " : "")}erro de domínio e TanStack Query)",
            missing.Count == 0, $"faltam {string.Join(", ", missing.Take(4))}{(missing.Count > 4 ? "…" : "")}");

        yield return AuthCheck(files, directory, auth);

        var tsconfig = files.ReadText(At(ScaffoldFrontend.TsConfigFile));
        var vite = files.ReadText(At(ScaffoldFrontend.ViteConfigFile));
        var alias = tsconfig?.Contains("\"@/*\"", StringComparison.Ordinal) == true && vite?.Contains("'@'", StringComparison.Ordinal) == true;
        yield return Check("alias", ScaffoldFrontend.Part, $"O alias @/ aponta para src no {ScaffoldFrontend.TsConfigFile} e no {ScaffoldFrontend.ViteConfigFile}", alias,
            tsconfig is null || vite is null ? "arquivo ausente" : "falta o alias em um dos dois");

        var main = files.ReadText(At(ScaffoldFrontend.MainFile));
        yield return Check("query-provider", ScaffoldFrontend.Part, $"{At(ScaffoldFrontend.MainFile)} envolve o app no QueryClientProvider",
            main?.Contains("QueryClientProvider", StringComparison.Ordinal) == true, main is null ? "arquivo ausente" : "o provider não aparece");
    }

    // A autenticação tem de casar com o contrato: chave em cabeçalho não tem renovação, e sem declaração o esqueleto não inventa uma.
    private static ScaffoldCheck AuthCheck(IProjectFiles files, string directory, FrontendAuth auth)
    {
        string At(string path) => ScaffoldPlans.InFrontend(directory, path);
        var interceptor = files.ReadText(At(ScaffoldFrontend.ApiFolder + "/axios-auth.ts"));
        var hasRefresh = files.FileExists(At("src/shared/auth/auth-session-api.ts"))
                         || interceptor?.Contains("refresh", StringComparison.OrdinalIgnoreCase) == true;
        switch (auth.Kind)
        {
            case FrontendAuthKind.Session:
                return Check("auth", ScaffoldFrontend.Part, "A sessão por cookie tem o interceptor de 401 com renovação única e a API de renovação",
                    interceptor is not null && hasRefresh, interceptor is null ? "falta o interceptor de sessão" : "falta a API de renovação");
            case FrontendAuthKind.ApiKeyHeader:
                var carriesHeader = interceptor?.Contains($"'{auth.Header}'", StringComparison.Ordinal) == true;
                return Check("auth", ScaffoldFrontend.Part, $"A chave da API vai no cabeçalho {auth.Header}, sem renovação de sessão (o contrato é de chave, não de sessão)",
                    carriesHeader && !hasRefresh, interceptor is null ? "falta o interceptor da chave" : hasRefresh ? "há renovação de sessão que o contrato não pede" : "o cabeçalho do contrato não aparece");
            case FrontendAuthKind.Undeclared:
                return Check("auth", ScaffoldFrontend.Part,
                    "A autenticação do sistema existente não foi declarada no escopo: o esqueleto não traz renovação de sessão nem interceptor de 401 (declare existingApi.auth para gerar a camada do contrato)",
                    interceptor is null && !hasRefresh, "há interceptor ou renovação de sessão que o contrato não declarou");
            default:
                return Check("auth", ScaffoldFrontend.Part, "Não há autenticação a configurar: o esqueleto não traz interceptor nem renovação de sessão",
                    interceptor is null && !hasRefresh, "há interceptor ou renovação de sessão que o contrato não pede");
        }
    }

    // O passo de testes: as cinco bibliotecas em versão exata, o setup e ao menos um teste de verdade.
    private static IEnumerable<ScaffoldCheck> TestLayer(IProjectFiles files, string directory, Dictionary<string, ScaffoldTechnology> byId)
    {
        string At(string path) => ScaffoldPlans.InFrontend(directory, path);
        var package = Json(files.ReadText(At("package.json")));
        var devDependencies = package?["devDependencies"] as JsonObject;
        var found = ScaffoldFrontend.TestPackages
            .Select(item => (item.Package, Expected: byId[item.Id].Version, Actual: Version(devDependencies, item.Package))).ToList();
        yield return Check("test-deps", ScaffoldFrontend.TestPart,
            $"{At("package.json")} fixa " + string.Join(", ", found.Select(item => $"{item.Package} {item.Expected}")) + ", sem faixa",
            found.All(item => item.Actual == item.Expected),
            package is null ? "package.json ausente" : string.Join(", ", found.Select(item => $"{item.Package} {item.Actual ?? "ausente"}")));

        var setup = files.FileExists(At(ScaffoldFrontend.TestSetupFile));
        var tests = files.EnumerateFiles(At("src")).Count(path => TestFile().IsMatch(path));
        yield return Check("test-files", ScaffoldFrontend.TestPart, $"{At(ScaffoldFrontend.TestSetupFile)} existe e há ao menos um teste (*.test.ts ou *.test.tsx) em {At("src")}",
            setup && tests > 0, !setup ? "setup dos testes ausente" : "nenhum arquivo de teste");
    }

    // O design system do projeto é o kit: as versões exatas do kit e das peers, o Provider com o tema e a fonte, e ao menos um teste de acessibilidade.
    private static IEnumerable<ScaffoldCheck> UiKitLayer(IProjectFiles files, string directory)
    {
        string At(string path) => ScaffoldPlans.InFrontend(directory, path);
        var package = Json(files.ReadText(At("package.json")));
        var dependencies = package?["dependencies"] as JsonObject;
        var devDependencies = package?["devDependencies"] as JsonObject;
        var found = new[] { ScaffoldKit.Runtime, ScaffoldKit.Support }.SelectMany(group => group)
            .Select(item => (item.Package, Expected: item.Version, Actual: Version(dependencies, item.Package)))
            .Concat(ScaffoldKit.Testing.Select(item => (item.Package, Expected: item.Version, Actual: Version(devDependencies, item.Package)))).ToList();
        var wrong = found.Where(item => item.Actual != item.Expected).ToList();
        yield return Check("kit-deps", ScaffoldKit.Part, $"{At("package.json")} fixa o {DesignSystemChoices.KitPackage} {ScaffoldKit.Runtime[0].Version} e as peers, o roteador, o resolvedor do formulário, a fonte Lato e o axe-core, sem faixa",
            wrong.Count == 0, package is null ? "package.json ausente" : string.Join(", ", wrong.Take(4).Select(item => $"{item.Package} {item.Actual ?? "ausente"}")) + (wrong.Count > 4 ? "…" : ""));

        var main = files.ReadText(At(ScaffoldFrontend.MainFile));
        var theme = files.ReadText(At(ScaffoldKit.ThemeFile));
        // O Provider pode estar no próprio main ou no AppProvider, que escolhe o tema claro ou escuro.
        var provided = main?.Contains("<Provider", StringComparison.Ordinal) == true
                       || main?.Contains("<AppProvider", StringComparison.Ordinal) == true && files.ReadText(At(ScaffoldKit.AppProviderFile))?.Contains("<Provider", StringComparison.Ordinal) == true;
        var wired = provided && main!.Contains("@fontsource/lato", StringComparison.Ordinal)
                    && theme?.Contains("initializeTheme", StringComparison.Ordinal) == true;
        yield return Check("kit-provider", ScaffoldKit.Part, $"{At(ScaffoldFrontend.MainFile)} envolve o app no Provider do kit com o tema ({At(ScaffoldKit.ThemeFile)}) e carrega a fonte Lato", wired,
            main is null ? "main.tsx ausente" : theme is null ? "falta o tema do kit" : "falta o Provider, a fonte Lato ou o initializeTheme");

        var accessibility = files.EnumerateFiles(At("src")).Where(path => TestFile().IsMatch(path))
            .Any(path => files.ReadText(path)?.Contains("axe", StringComparison.Ordinal) == true);
        yield return Check("kit-a11y", ScaffoldKit.Part, $"Há ao menos um teste de acessibilidade com o axe-core em {At("src")}", accessibility, "nenhum teste usa o axe");

        var app = files.ReadText(At(ScaffoldKit.AppFile)) ?? "";
        var experience = files.FileExists(At(ExperienceRules.ErrorBoundaryFile)) && app.Contains("lazy(", StringComparison.Ordinal)
                         && (app + files.ReadText(At(ScaffoldLayout.LayoutFile))).Contains("<RouteBoundary", StringComparison.Ordinal);
        yield return Check("kit-experience", ScaffoldKit.Part, $"As telas carregam sob demanda e cada rota contém o próprio erro, em {At("src")}", experience,
            "falta a fronteira de erro por rota ou o React.lazy das telas");

        var visual = files.FileExists(At(ScaffoldVisual.CheckFile)) && files.FileExists(At(ScaffoldVisual.ScreensFile))
                     && (package?["scripts"] as JsonObject)?[ScaffoldVisual.Script] is not null;
        yield return Check("kit-visual", ScaffoldKit.Part, $"{At("package.json")} tem o script {ScaffoldVisual.Script}, com {At(ScaffoldVisual.CheckFile)} e {At(ScaffoldVisual.ScreensFile)}", visual,
            "falta a conferência visual das telas");
    }

    // O formato da interface virou casca: o layout com a navegação decidida, a rota de cada destino e os testes que provam que a casca navega.
    private static IEnumerable<ScaffoldCheck> ShellLayer(IProjectFiles files, ScaffoldPlan plan)
    {
        string At(string path) => ScaffoldPlans.InFrontend(plan.FrontendDirectory, path);
        var layout = files.ReadText(At(ScaffoldLayout.LayoutFile));
        var navigation = files.ReadText(At(ScaffoldLayout.NavigationFile));
        var app = files.ReadText(At(ScaffoldKit.AppFile));
        var sidebar = plan.Steps.Any(step => step.File == ScaffoldLayout.LayoutFile && step.Content?.Contains("<Menu ", StringComparison.Ordinal) == true);
        var shell = layout is not null && layout.Contains("<Outlet", StringComparison.Ordinal) && layout.Contains("Navegação principal", StringComparison.Ordinal)
                    && layout.Contains(sidebar ? "<Menu " : "component=\"header\"", StringComparison.Ordinal);
        yield return Check("layout-shell", ScaffoldKit.Part, $"{At(ScaffoldLayout.LayoutFile)} traz o layout com {(sidebar ? "o menu lateral" : "a barra superior")} decidido e a navegação principal", shell,
            layout is null ? "layout ausente" : "falta o Outlet, a navegação principal ou o menu decidido");

        // Uma tela por destino: a pasta da feature (index.tsx) ou, no estilo por tipo, o arquivo da página. O App tem de importá-la.
        var screens = plan.Steps.Where(step => step.File is { } file && IsScreen(file)).ToList();
        var missing = screens.Where(step => !files.FileExists(At(step.File!))).Select(step => step.File!).ToList();
        yield return Check("layout-routes", ScaffoldKit.Part, $"{At(ScaffoldKit.AppFile)} registra o AppLayout e a rota de cada destino ({screens.Count}), com a tela de partida de cada um",
            app is not null && navigation is not null && app.Contains("<AppLayout", StringComparison.Ordinal) && missing.Count == 0 && screens.All(step => app.Contains(ScreenImport(step.File!), StringComparison.Ordinal)),
            missing.Count > 0 ? $"faltam {string.Join(", ", missing.Take(3))}" : "o App não usa o layout ou não registra todos os destinos");

        var tested = files.ReadText(At(ScaffoldLayout.LayoutTestFile))?.Contains("accessibilityViolations", StringComparison.Ordinal) == true && files.FileExists(At(ScaffoldLayout.RoutesTestFile));
        yield return Check("layout-tests", ScaffoldKit.Part, $"{At(ScaffoldLayout.LayoutTestFile)} e {At(ScaffoldLayout.RoutesTestFile)} provam a navegação, o teclado e a acessibilidade da casca", tested, "faltam os testes da casca");
    }

    private static bool IsScreen(string file) =>
        file.StartsWith("src/features/", StringComparison.Ordinal) && file.EndsWith("/index.tsx", StringComparison.Ordinal) && !file.StartsWith("src/features/home/", StringComparison.Ordinal)
        // A página de criação é uma rota a mais do mesmo destino.
        && !file.EndsWith("/new/index.tsx", StringComparison.Ordinal)
        || file.StartsWith("src/pages/", StringComparison.Ordinal) && file.EndsWith("-page.tsx", StringComparison.Ordinal) && !file.StartsWith("src/pages/home/", StringComparison.Ordinal);

    private static string ScreenImport(string file) => file.StartsWith("src/features/", StringComparison.Ordinal)
        ? "@/" + file[4..^"/index.tsx".Length]
        : "@/" + file[4..^".tsx".Length];

    // A estrutura de pastas decidida virou árvore: os barrels de shared, o exemplo do service e o teste de arquitetura que a confere.
    private static IEnumerable<ScaffoldCheck> StructureLayer(IProjectFiles files, ScaffoldPlan plan)
    {
        string At(string path) => ScaffoldPlans.InFrontend(plan.FrontendDirectory, path);
        var barrels = ScaffoldStructure.SharedBarrels.Select(item => item.File).Where(path => !files.FileExists(At(path))).ToList();
        yield return Check("structure-barrels", ScaffoldStructure.Part, $"{At("src/shared")} tem o barrel (index.ts) em schema, utils e hooks", barrels.Count == 0, $"faltam {string.Join(", ", barrels)}");

        var test = files.ReadText(At(ScaffoldStructure.ArchitectureTestFile));
        yield return Check("structure-test", ScaffoldStructure.Part, $"{At(ScaffoldStructure.ArchitectureTestFile)} confere as importações entre features, o service, o shared e o lugar e o nome dos testes",
            test?.Contains("import.meta.glob", StringComparison.Ordinal) == true, test is null ? "arquivo ausente" : "o teste não varre os arquivos");

        var service = plan.Steps.Where(step => step.File is { } file && file.Contains("/service/", StringComparison.Ordinal) && file.StartsWith("src/features/", StringComparison.Ordinal)).Select(step => step.File!).ToList();
        if (service.Count == 0) yield break;
        var absent = service.Where(path => !files.FileExists(At(path))).ToList();
        yield return Check("structure-service", ScaffoldStructure.Part, $"{At(System.IO.Path.GetDirectoryName(service[0])!.Replace('\\', '/'))} traz o exemplo do service, um arquivo por responsabilidade (api, keys, queries, schemas e índice)",
            absent.Count == 0, $"faltam {string.Join(", ", absent.Take(3))}");
    }

    [GeneratedRegex(@"\.test\.tsx?$")]
    private static partial Regex TestFile();

    // O compose da raiz tem um serviço por parte criada: é o que sobe o projeto inteiro com um comando.
    private static ScaffoldCheck ComposeCheck(IProjectFiles files, ScaffoldPlan plan)
    {
        var compose = files.ReadText(ScaffoldDocker.ComposeFile) ?? files.ReadText("compose.yaml");
        var services = new List<string>();
        if (plan.Backend) services.Add("backend");
        if (plan.Frontend) services.Add("frontend");
        var missing = compose is null ? services : services.Where(service => !compose.Contains($"  {service}:", StringComparison.Ordinal)).ToList();
        return Check("compose", ScaffoldDocker.Part, $"{ScaffoldDocker.ComposeFile} na raiz sobe {string.Join(" e ", services)}",
            missing.Count == 0, compose is null ? "arquivo ausente" : $"sem o serviço {string.Join(", ", missing)}");
    }

    // Compara o conteúdo, não o texto: quebra de linha ou indentação do editor do agente não contam.
    private static ScaffoldCheck RecordCheck(IProjectFiles files, ScaffoldPlan plan)
    {
        var written = Json(files.ReadText(plan.RecordPath));
        var expected = Json(plan.Record);
        return Check("record", "registro", $"{plan.RecordPath} tem as versões, os motivos, as fontes e as datas do plano",
            written is not null && expected is not null && JsonNode.DeepEquals(written, expected),
            written is null ? "arquivo ausente ou inválido" : null);
    }

    private static string? Version(JsonObject? dependencies, string name) =>
        dependencies?[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static string? Solution(IProjectFiles files)
    {
        if (!files.DirectoryExists(ScaffoldPlans.BackendFolder)) return null;
        var top = files.EnumerateFiles(ScaffoldPlans.BackendFolder, maxDepth: 1)
            .Where(path => !path[(ScaffoldPlans.BackendFolder.Length + 1)..].Contains('/')).ToList();
        foreach (var extension in new[] { ".slnx", ".sln" })
        {
            var match = top.FirstOrDefault(path => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
            if (match is not null) return files.ReadText(match);
        }
        return null;
    }

    private sealed record ProjectInfo(string Sdk, string? Framework, IReadOnlyList<string> References);

    private static ProjectInfo? Project(string? text)
    {
        if (text is null) return null;
        try
        {
            var root = XDocument.Parse(text).Root;
            if (root is null) return null;
            var framework = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "TargetFramework")?.Value.Trim();
            var references = root.Descendants().Where(element => element.Name.LocalName == "ProjectReference")
                .Select(element => (element.Attribute("Include")?.Value ?? "").Replace('\\', '/')).ToList();
            return new(root.Attribute("Sdk")?.Value ?? "", framework, references);
        }
        catch (System.Xml.XmlException)
        {
            return null;
        }
    }

    private static JsonNode? Json(string? text)
    {
        if (text is null) return null;
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ScaffoldCheck Check(string id, string part, string label, bool passed, string? detail) =>
        new(id, part, label, passed, passed ? null : detail);
}
