using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Mcp;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Scaffold;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// MV-6: da arquitetura aprovada ao esqueleto do projeto. O catálogo é fixo aqui, para o plano não mudar a cada geração do
// catálogo embutido; o que se prova é que a mesma stack e o mesmo catálogo dão os mesmos comandos, e que a conferência lê
// os manifestos que o agente criou.
public sealed class ScaffoldTests : IDisposable
{
    private const string Folder = "loja-nova";
    private static readonly DateOnly Today = new(2026, 11, 24);
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;
    private readonly string _root;

    public ScaffoldTests()
    {
        _root = Path.Combine(_project.Root, Folder);
        Directory.CreateDirectory(_root);
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private static readonly DateTimeOffset Checked = new(2026, 11, 19, 16, 0, 0, TimeSpan.Zero);

    private static readonly ReleaseCatalog Catalog = new(1, Checked,
    [
        new("dotnet", ".NET", "lifecycle", "major.minor", "https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json", Checked, false, null, null,
        [
            new("11.0", "sts", "active", null, "2028-11-14", "11.0.0", "2026-11-10", "C# 15"),
            new("10.0", "lts", "active", null, "2028-11-14", "10.0.15", "2026-11-10", "C# 14")
        ]),
        new("node", "Node.js", "lifecycle", "major", "https://github.com/nodejs/Release/blob/main/schedule.json", Checked, false, null, null,
        [
            new("26", "lts", "active", null, "2029-04-30", "26.13.1", null, null),
            new("24", "lts", "maintenance", null, "2028-04-30", "24.20.0", null, null)
        ]),
        new("react", "React", "latest-major", "major", "https://registry.npmjs.org/react", Checked, false, null, null,
            [new("19", "stable", "active", null, null, "19.3.1", null, null)]),
        new("vite", "Vite", "latest-major", "major", "https://registry.npmjs.org/vite", Checked, false, null, null,
            [new("8", "stable", "active", null, null, "8.3.8", null, null, new Dictionary<string, string> { ["node"] = "^20.19.0 || >=22.12.0" })]),
        new("axios", "Axios", "latest-major", "major", "https://registry.npmjs.org/axios", Checked, false, null, null,
            [new("1", "stable", "active", null, null, "1.21.1", null, null)]),
        new("zod", "Zod", "latest-major", "major", "https://registry.npmjs.org/zod", Checked, false, null, null,
            [new("4", "stable", "active", null, null, "4.6.7", null, null)]),
        new("tanstack-query", "TanStack Query", "latest-major", "major", "https://registry.npmjs.org/@tanstack/react-query", Checked, false, null, null,
            [new("5", "stable", "active", null, null, "5.108.4", null, null)]),
        new("vitest", "Vitest", "latest-major", "major", "https://registry.npmjs.org/vitest", Checked, false, null, null,
            [new("5", "stable", "active", null, null, "5.1.2", null, null)]),
        new("jsdom", "jsdom", "latest-major", "major", "https://registry.npmjs.org/jsdom", Checked, false, null, null,
            [new("31", "stable", "active", null, null, "31.3.0", null, null)]),
        new("testing-library-react", "Testing Library (React)", "latest-major", "major", "https://registry.npmjs.org/@testing-library/react", Checked, false, null, null,
            [new("16", "stable", "active", null, null, "16.3.3", null, null)]),
        new("testing-library-dom", "Testing Library (DOM)", "latest-major", "major", "https://registry.npmjs.org/@testing-library/dom", Checked, false, null, null,
            [new("10", "stable", "active", null, null, "10.4.2", null, null)]),
        new("testing-library-jest-dom", "jest-dom", "latest-major", "major", "https://registry.npmjs.org/@testing-library/jest-dom", Checked, false, null, null,
            [new("8", "stable", "active", null, null, "8.0.0", null, null)])
    ]);

    private void Architecture(params string[] stack) =>
        Write(".spock/arquitetura/arquitetura.md", "# Arquitetura\n\n**Estilo:** Monólito modular\n\nResumo.\n\n## Stack\n\n"
            + string.Concat(stack.Select(line => $"- {line}\n")) + "\n## Riscos\n\n- Risco. Mitigação: algo.\n");

    private void Write(string path, string content) => _project.Write($"{Folder}/{path}", content);

    private ProjectScaffold Read() => ScaffoldService.Read(new TestFilesFactory().Open(_root), Today, Catalog);

    private void FullStack() => Architecture(
        "**backend**: ASP.NET Core. Equipe .NET. Critério: pergunta 10.4 do catálogo, opção .NET, fatores F1.",
        "**frontend**: React com Vite e TypeScript. Painel interno.",
        "**dados**: PostgreSQL. Relacional.");

    [Fact]
    public void Sem_a_arquitetura_aprovada_nao_ha_plano()
    {
        var scaffold = Read();

        Assert.False(scaffold.Plan.Supported);
        Assert.Contains("Grave antes a especificação, a arquitetura e o backlog", Assert.Single(scaffold.Plan.Problems));
        Assert.Empty(scaffold.Plan.Steps);
        Assert.Empty(scaffold.Checks);
        Assert.False(scaffold.Done);
    }

    [Fact]
    public void Stack_dotnet_e_react_vira_comandos_oficiais_com_as_versoes_da_politica()
    {
        FullStack();
        var plan = Read().Plan;

        Assert.True(plan.Supported);
        Assert.Equal("LojaNova", plan.ProjectName);
        Assert.Equal([("dotnet", "10.0.15"), ("node", "26.13.1"), ("react", "19.3.1"), ("vite", "8.3.8"), ("axios", "1.21.1"), ("zod", "4.6.7"), ("tanstack-query", "5.108.4"),
                ("vitest", "5.1.2"), ("jsdom", "31.3.0"), ("testing-library-react", "16.3.3"), ("testing-library-dom", "10.4.2"), ("testing-library-jest-dom", "8.0.0")],
            plan.Technologies.Select(technology => (technology.Id, technology.Version)));
        Assert.Contains("a LTS ganha", plan.Technologies[0].Reason);
        Assert.Equal(["G1", "B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8",
            "H1", "H2", "H3", "H4", "H5", "H6", "H7", "H8", "H9", "H10", "H11", "H12", "H13", "H14", "H15", "H16", "H17", "H18", "H19", "H20", "H21", "T1", "T2", "T3", "T4", "T5", "S1", "A1", "A2", "F8b", "F9", "F10", "F11", "D1", "R1"],
            plan.Steps.Select(step => step.Id));
        var commands = plan.Steps.Where(step => step.Command is not null).ToDictionary(step => step.Id, step => (step.Directory, step.Command));
        Assert.Equal((".", "dotnet new sln -n LojaNova -o backend"), commands["B1"]);
        Assert.Equal(("backend", "dotnet new globaljson --sdk-version 10.0.100 --roll-forward latestFeature"), commands["B2"]);
        Assert.Equal(("backend", "dotnet new webapi -n LojaNova.Api -o src/LojaNova.Api -f net10.0"), commands["B3"]);
        Assert.Equal(("backend", "dotnet new xunit -n LojaNova.Api.Tests -o tests/LojaNova.Api.Tests -f net10.0"), commands["B4"]);
        Assert.Equal((".", "npm create vite@8 frontend -- --template react-ts"), commands["F1"]);
        Assert.Equal(("frontend", "npm install --save-exact react@19.3.1 react-dom@19.3.1"), commands["F4"]);
        Assert.Equal(("frontend", "npm install --save-exact --save-dev vite@8.3.8"), commands["F5"]);
        Assert.Equal(("frontend", "npm install --save-exact axios@1.21.1 zod@4.6.7 @tanstack/react-query@5.108.4"), commands["F6"]);
        var nvmrc = plan.Steps.Single(step => step.Id == "F2");
        Assert.Equal((".nvmrc", "26.13.1\n"), (nvmrc.File, nvmrc.Content));
        Assert.Equal(["dotnet build", "dotnet test", "npm run build", "npm run lint", "npm run test", "docker compose build"], plan.Verification.Select(step => step.Command));
        Assert.Contains(plan.Notes, note => note.StartsWith("dados: PostgreSQL não é criado aqui", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, note => note.StartsWith("TypeScript fica na versão que o template do Vite traz", StringComparison.Ordinal));
    }

    // Todo esqueleto sai pronto para rodar em contêiner: a imagem de cada parte vem da linha do plano e o compose sobe as duas.
    [Fact]
    public void Cada_parte_criada_traz_o_seu_dockerfile_e_o_compose_sobe_as_duas()
    {
        FullStack();
        var steps = Read().Plan.Steps.ToDictionary(step => step.Id);

        Assert.Contains("FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build", steps["B7"].Content);
        Assert.Contains("FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime", steps["B7"].Content);
        Assert.Contains("ENTRYPOINT [\"dotnet\", \"LojaNova.Api.dll\"]", steps["B7"].Content);
        Assert.Equal(("backend", "Dockerfile"), (steps["B7"].Directory, steps["B7"].File));
        Assert.Contains("FROM node:26-alpine AS build", steps["F9"].Content);
        Assert.Contains("ENV API_UPSTREAM=backend:8080", steps["F9"].Content);
        Assert.Contains("proxy_pass http://${API_UPSTREAM};", steps["F10"].Content);
        Assert.Contains("try_files $uri $uri/ /index.html;", steps["F10"].Content);
        Assert.Equal("""
            services:
              backend:
                build: ./backend
                environment:
                  ASPNETCORE_ENVIRONMENT: Production
                expose:
                  - "8080"
              frontend:
                build: ./frontend
                ports:
                  - "8080:80"
                environment:
                  API_UPSTREAM: backend:8080
                depends_on:
                  - backend

            """.ReplaceLineEndings("\n"), steps["D1"].Content);
    }

    [Fact]
    public void So_frontend_serve_estatico_sem_upstream_inexistente()
    {
        Architecture("**frontend**: React com Vite e TypeScript. Site de uma página.");
        var steps = Read().Plan.Steps.ToDictionary(step => step.Id);

        Assert.DoesNotContain("API_UPSTREAM", steps["F9"].Content);
        Assert.DoesNotContain("/api/", steps["F10"].Content);
        Assert.DoesNotContain("backend", steps["D1"].Content);
        Assert.Contains("frontend:", steps["D1"].Content);
    }

    [Fact]
    public void O_registro_diz_versao_motivo_fonte_e_data_de_cada_tecnologia()
    {
        FullStack();
        var record = JsonNode.Parse(Read().Plan.Record!)!;

        Assert.Equal("2026-11-19", record["catalogGeneratedAt"]!.GetValue<string>());
        var dotnet = record["technologies"]![0]!;
        Assert.Equal("10.0.15", dotnet["version"]!.GetValue<string>());
        Assert.Equal("lts", dotnet["channel"]!.GetValue<string>());
        Assert.Equal("https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json", dotnet["source"]!.GetValue<string>());
        Assert.Equal("2026-11-19", dotnet["checkedAt"]!.GetValue<string>());
        Assert.Contains("LTS ativa mais nova", dotnet["reason"]!.GetValue<string>());
    }

    [Fact]
    public void Mesma_stack_e_mesmo_catalogo_dao_o_mesmo_plano()
    {
        FullStack();
        var first = Read().Plan;
        var second = Read().Plan;

        Assert.Equal(first.Record, second.Record);
        Assert.Equal(first.Steps, second.Steps);
    }

    [Fact]
    public void So_frontend_cria_so_o_frontend()
    {
        Architecture("**frontend**: React com Vite e TypeScript. Site de uma página.", "**infra**: Hospedagem estática com CDN. Custo mínimo.");
        var plan = Read().Plan;

        Assert.True(plan.Supported);
        Assert.False(plan.Backend);
        Assert.Equal(["node", "react", "vite", "axios", "zod", "tanstack-query", "vitest", "jsdom", "testing-library-react", "testing-library-dom", "testing-library-jest-dom"],
            plan.Technologies.Select(technology => technology.Id));
        Assert.DoesNotContain(plan.Steps, step => step.Part == ScaffoldPlans.Backend);
    }

    private void Scope(string create, string? api = null)
    {
        var existing = api is null ? "" : $", \"existingApi\": {{\"kind\": \"openapi\", \"location\": \"{api}\"}}";
        Write(".spock/arquitetura/escopo.json", $"{{\"create\": \"{create}\"{existing}}}");
    }

    // O problema que motivou o escopo: o backend já existia e o esqueleto criava outro. O escopo manda, mesmo que a stack cite .NET.
    [Fact]
    public void Escopo_so_frontend_nao_cria_backend_e_aponta_o_nginx_para_a_api_existente()
    {
        FullStack();
        Scope("frontend", "https://api-pedidos.exemplo.com/swagger/v1/swagger.json");
        var plan = Read().Plan;

        Assert.True(plan.Supported);
        Assert.False(plan.Backend);
        Assert.True(plan.Frontend);
        Assert.Equal("frontend", plan.Scope!.Create);
        Assert.DoesNotContain(plan.Steps, step => step.Id.StartsWith('B'));
        Assert.DoesNotContain(plan.Technologies, technology => technology.Id == "dotnet");
        Assert.DoesNotContain(plan.Verification, step => step.Command!.StartsWith("dotnet", StringComparison.Ordinal));
        Assert.Contains(plan.Notes, note => note.Contains("o escopo é só o frontend e o backend já existe"));
        Assert.Contains(plan.Notes, note => note.Contains("DEV_API_PROXY") && note.Contains("API_UPSTREAM"));
        var steps = plan.Steps.ToDictionary(step => step.Id);
        Assert.DoesNotContain("API_UPSTREAM", steps["F9"].Content);
        Assert.Contains("proxy_pass http://${API_UPSTREAM};", steps["F10"].Content);
        Assert.Contains("DEV_API_PROXY", steps["F7"].Content);
        Assert.DoesNotContain("backend", steps["D1"].Content!.Replace("# host", ""));
        Assert.Contains("API_UPSTREAM: ${API_UPSTREAM:-}", steps["D1"].Content);
        Assert.DoesNotContain("depends_on", steps["D1"].Content);
    }

    [Fact]
    public void Escopo_so_backend_nao_cria_frontend()
    {
        FullStack();
        Scope("backend");
        var plan = Read().Plan;

        Assert.True(plan.Backend);
        Assert.False(plan.Frontend);
        Assert.DoesNotContain(plan.Steps, step => step.Id.StartsWith('F') && step.Id != "D1");
        Assert.DoesNotContain(plan.Technologies, technology => technology.Id is "react" or "axios");
        Assert.DoesNotContain("frontend:", plan.Steps.Single(step => step.Id == "D1").Content);
    }

    [Fact]
    public void Escopo_invalido_ou_sem_o_que_criar_nao_gera_plano()
    {
        FullStack();
        Write(".spock/arquitetura/escopo.json", """{"create": "frontend"}""");
        var withoutApi = Read().Plan;
        Write(".spock/arquitetura/escopo.json", "{");
        var broken = Read().Plan;

        Assert.False(withoutApi.Supported);
        Assert.Contains("informe o sistema ou a API que já existe", Assert.Single(withoutApi.Problems));
        Assert.False(broken.Supported);
        Assert.Contains("não é um JSON válido", Assert.Single(broken.Problems));
    }

    // Todo frontend nasce com a camada HTTP: fachada http (nunca axiosApi), interceptor de sessão e TanStack Query no main.tsx.
    [Fact]
    public void Todo_frontend_traz_a_camada_http_com_axios_e_o_provider_do_tanstack_query()
    {
        FullStack();
        var steps = Read().Plan.Steps.Where(step => step.File is not null && step.Directory == "frontend").ToDictionary(step => step.File!, step => step.Content!);

        Assert.Contains("export const http = {", steps["src/shared/api/http.ts"]);
        Assert.DoesNotContain(steps.Values, content => content.Contains("axiosApi"));
        Assert.Contains("export * from './http'", steps["src/shared/api/index.ts"]);
        Assert.Contains("paramsSerializer: { indexes: null }", steps["src/shared/api/axios-base.ts"]);
        Assert.Contains("registerAxiosAuthHandlers", steps["src/shared/api/axios-auth.ts"]);
        Assert.Contains("_retry", steps["src/shared/api/axios-auth.ts"]);
        Assert.Contains("VITE_API_BASE_URL=", steps[".env.example"]);
        Assert.Contains("<QueryClientProvider client={queryClient}>", steps["src/main.tsx"]);
        Assert.Contains("\"@/*\": [\"./src/*\"]", steps["tsconfig.app.json"]);
        Assert.Contains("'@': fileURLToPath", steps["vite.config.ts"]);
        Assert.DoesNotContain("DEV_API_PROXY", steps["vite.config.ts"]);
        Assert.All(ScaffoldFrontend.KeyFiles(new(FrontendAuthKind.Session)), file => Assert.True(steps.ContainsKey(file), file));
    }

    [Theory]
    [InlineData("**frontend**: Angular. Formulários pesados.", "Angular")]
    [InlineData("**backend**: Node com NestJS. Mesma linguagem.", "Node com NestJS")]
    [InlineData("**backend**: Python com FastAPI. ML.", "Python com FastAPI")]
    public void Stack_que_o_spock_ainda_nao_cria_e_recusada_com_o_motivo(string line, string choice)
    {
        Architecture("**frontend**: React com Vite. Painel.", line);
        var plan = Read().Plan;

        Assert.False(plan.Supported);
        Assert.Contains(plan.Problems, problem => problem.StartsWith($"{choice} (", StringComparison.Ordinal) && problem.Contains("ainda não é criado pelo Spock"));
        Assert.Empty(plan.Steps);
    }

    [Fact]
    public void TypeScript_como_linguagem_do_frontend_nao_e_outra_parte()
    {
        Architecture("**frontend**: React com Vite. Painel.", "**linguagem**: TypeScript. Tipagem no frontend.");

        Assert.True(Read().Plan.Supported);
    }

    [Theory]
    [InlineData("loja-nova", "LojaNova")]
    [InlineData("Barbearia São João", "BarbeariaSaoJoao")]
    [InlineData("2fa app", "App2faApp")]
    [InlineData("---", "App")]
    public void Nome_do_projeto_dotnet_vem_da_pasta(string folder, string expected) =>
        Assert.Equal(expected, ScaffoldPlans.ProjectName(folder));

    // O package.json que o agente teria depois dos passos de instalação, com as versões do plano.
    private static string PackageJson(ScaffoldPlan plan, bool withTests, bool kit = false)
    {
        string V(string id) => plan.Technologies.Single(technology => technology.Id == id).Version;
        var scripts = new JsonObject { ["dev"] = "vite", ["build"] = "tsc -b && vite build", ["lint"] = "eslint ." };
        var devDependencies = new JsonObject { ["vite"] = V("vite"), ["typescript"] = "~5.9.3" };
        if (withTests)
        {
            scripts["test"] = "vitest run";
            foreach (var (id, package) in ScaffoldFrontend.TestPackages) devDependencies[package] = V(id);
        }
        var dependencies = new JsonObject
        {
            ["react"] = V("react"), ["react-dom"] = V("react"), ["axios"] = V("axios"), ["zod"] = V("zod"), ["@tanstack/react-query"] = V("tanstack-query")
        };
        if (kit)
        {
            foreach (var (package, version) in new[] { ScaffoldKit.Runtime, ScaffoldKit.Support }.SelectMany(group => group)) dependencies[package] = version;
            foreach (var (package, version) in ScaffoldKit.Testing) devDependencies[package] = version;
            scripts[ScaffoldVisual.Script] = ScaffoldVisual.Command;
        }
        return new JsonObject { ["name"] = "frontend", ["scripts"] = scripts, ["dependencies"] = dependencies, ["devDependencies"] = devDependencies }.ToJsonString();
    }

    // O que o agente teria criado seguindo o plano; a conferência só olha estes arquivos.
    private void Scaffolded(ScaffoldPlan plan, bool withTests = true, bool kit = false)
    {
        if (plan.Backend)
        {
            Write("backend/global.json", """{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" } }""");
            Write("backend/LojaNova.slnx", "<Solution>\n  <Project Path=\"src/LojaNova.Api/LojaNova.Api.csproj\" />\n  <Project Path=\"tests/LojaNova.Api.Tests/LojaNova.Api.Tests.csproj\" />\n</Solution>\n");
            Write("backend/src/LojaNova.Api/LojaNova.Api.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
            Write("backend/tests/LojaNova.Api.Tests/LojaNova.Api.Tests.csproj",
                "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>" +
                "<ItemGroup><ProjectReference Include=\"..\\..\\src\\LojaNova.Api\\LojaNova.Api.csproj\" /></ItemGroup></Project>");
            Write("backend/Dockerfile", plan.Steps.Single(step => step.Id == "B7").Content!);
        }
        if (plan.Frontend)
        {
            string At(string path) => ScaffoldPlans.InFrontend(plan.FrontendDirectory, path);
            Write(At(".nvmrc"), "26.13.1\n");
            Write(At("package.json"), PackageJson(plan, withTests, kit));
            Write(At("package-lock.json"), "{}");
            Write(At("Dockerfile"), plan.Steps.Single(step => step.Id == "F9").Content!);
            Write(At("nginx.conf.template"), plan.Steps.Single(step => step.Id == "F10").Content!);
            foreach (var step in plan.Steps.Where(step => step.File is not null && (step.Part is ScaffoldFrontend.Part || step.Part is ScaffoldFrontend.TestPart && withTests || step.Part is ScaffoldKit.Part && kit)))
                Write(At(step.File!), step.Content!);
        }
        if (plan.Steps.SingleOrDefault(step => step.Id == "G1") is { } gitignore) Write(".gitignore", gitignore.Content!);
        Write("docker-compose.yml", plan.Steps.Single(step => step.Id == "D1").Content!);
        // Outra indentação e outra quebra de linha: o registro é comparado pelo conteúdo.
        Write("spock-versions.json", JsonNode.Parse(plan.Record!)!.ToJsonString().Replace("\n", "\r\n"));
    }

    [Fact]
    public void A_conferencia_compara_os_manifestos_com_o_plano()
    {
        FullStack();
        var empty = Read();
        Scaffolded(empty.Plan);
        var done = Read();
        Write("frontend/package.json", """{"scripts": {"build": "x", "lint": "y"}, "dependencies": {"react": "^19.3.1", "react-dom": "19.3.1"}, "devDependencies": {"vite": "8.3.8"}}""");
        Write("backend/src/LojaNova.Api/LojaNova.Api.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.Web\"><PropertyGroup><TargetFramework>net11.0</TargetFramework></PropertyGroup></Project>");
        Write("spock-versions.json", empty.Plan.Record!.Replace("10.0.15", "11.0.0"));
        var drifted = Read();

        Assert.Equal(["sdk", "api", "tests", "solution", "docker-backend", "node", "react", "vite", "scripts", "test-script", "lockfile", "docker-frontend",
            "http-deps", "http-layer", "auth", "alias", "query-provider", "test-deps", "test-files", "structure-barrels", "structure-test", "gitignore", "compose", "record"], empty.Checks.Select(check => check.Id));
        Assert.All(empty.Checks, check => Assert.False(check.Passed, check.Id));
        Assert.All(done.Checks, check => Assert.True(check.Passed, $"{check.Id}: {check.Detail}"));
        Assert.True(done.Done);
        Assert.Equal(["api", "react", "test-script", "http-deps", "test-deps", "record"], drifted.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.Equal("react ^19.3.1, react-dom 19.3.1", drifted.Checks.Single(check => check.Id == "react").Detail);
        Assert.Equal("Microsoft.NET.Sdk.Web net11.0", drifted.Checks.Single(check => check.Id == "api").Detail);
    }

    private const string KitDecision = """{"designSystem": {"choice": "kit", "package": "@mariliz/ui-kit", "reason": "Padrão da organização.", "requirements": ["NFR-02"]}, "accessibilityRequired": true}""";

    private void Decide(string json) => Write(".spock/arquitetura/interface.json", json);

    private void RawScope(string json) => Write(".spock/arquitetura/escopo.json", json);

    private const string Swagger = "https://api-admin.exemplo.com/swagger/v1/swagger.json";
    private const string RemoteRepository = """, "repository": {"where": "existing-remote", "url": "https://github.com/loja-nova/painel.git"}""";

    private static string FrontendOnlyScope(string? auth = null, string repository = "") =>
        $$"""{"create": "frontend", "existingApi": {"kind": "openapi", "location": "{{Swagger}}"{{(auth is null ? "" : $", \"auth\": {auth}")}} }{{repository}}}""";

    private const string ApiKeyAuth = """{"kind": "api-key-header", "header": "X-Admin-Api-Key"}""";

    private static Dictionary<string, string> Files(ScaffoldPlan plan) =>
        plan.Steps.Where(step => step.File is not null && step.Part is ScaffoldFrontend.Part or ScaffoldFrontend.TestPart)
            .ToDictionary(step => step.File!, step => step.Content!);

    // O esqueleto saía com build e lint e sem teste algum, embora a especificação peça testes dos fluxos principais.
    [Fact]
    public void O_plano_inclui_o_framework_de_testes_o_script_test_e_testes_minimos()
    {
        FullStack();
        var plan = Read().Plan;
        var steps = plan.Steps.ToDictionary(step => step.Id);

        Assert.Equal(("frontend", "npm install --save-exact --save-dev vitest@5.1.2 jsdom@31.3.0 @testing-library/react@16.3.3 @testing-library/dom@10.4.2 @testing-library/jest-dom@8.0.0"),
            (steps["T1"].Directory, steps["T1"].Command));
        Assert.Equal("npm pkg set scripts.test=\"vitest run\"", steps["T2"].Command);
        Assert.Equal("src/test/setup.ts", steps["T3"].File);
        Assert.Contains("@testing-library/jest-dom/vitest", steps["T3"].Content);
        Assert.Contains("afterEach(() => cleanup())", steps["T3"].Content);
        Assert.EndsWith(".test.ts", steps["T4"].File);
        Assert.Contains("parseApiError", steps["T4"].Content);
        Assert.EndsWith(".test.tsx", steps["T5"].File);
        Assert.Contains("toBeInTheDocument()", steps["T5"].Content);
        Assert.Contains("import { defineConfig } from 'vitest/config'", steps["F7"].Content);
        Assert.Contains("environment: 'jsdom'", steps["F7"].Content);
        Assert.Contains("setupFiles: ['./src/test/setup.ts']", steps["F7"].Content);
        var test = Assert.Single(plan.Verification, step => step.Command == "npm run test");
        Assert.Equal(("frontend", "testes"), (test.Directory, test.Part));
        Assert.Contains("\"id\": \"vitest\"", plan.Record);
    }

    [Fact]
    public void Com_o_proxy_de_desenvolvimento_a_configuracao_do_vite_tambem_traz_o_ambiente_de_testes()
    {
        FullStack();
        RawScope(FrontendOnlyScope());
        var config = Read().Plan.Steps.Single(step => step.Id == "F7").Content!;

        Assert.Contains("DEV_API_PROXY", config);
        Assert.Contains("import { loadEnv } from 'vite'", config);
        Assert.Contains("import { defineConfig } from 'vitest/config'", config);
        Assert.Contains("test: { environment: 'jsdom'", config);
    }

    [Fact]
    public void A_conferencia_reprova_o_esqueleto_sem_teste_e_aprova_com_ele()
    {
        FullStack();
        var plan = Read().Plan;
        Scaffolded(plan, withTests: false);
        var without = Read();
        Scaffolded(plan);
        var with = Read();
        foreach (var test in Directory.GetFiles(Path.Combine(_root, "frontend", "src"), "*.test.ts*", SearchOption.AllDirectories))
            File.Delete(test);
        var noTestFile = Read();

        Assert.False(without.Done);
        Assert.Equal(["test-script", "test-deps", "test-files", "structure-test"], without.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.Equal("sem o script test", without.Checks.Single(check => check.Id == "test-script").Detail);
        Assert.True(with.Done);
        Assert.Equal(["test-files", "structure-test"], noTestFile.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.False(noTestFile.Done);
    }

    [Fact]
    public void Script_test_que_nao_roda_o_vitest_nao_conta()
    {
        FullStack();
        Scaffolded(Read().Plan);
        Write("frontend/package.json", PackageJson(Read().Plan, withTests: true).Replace("vitest run", "echo sem teste"));

        Assert.Equal(["test-script"], Read().Checks.Where(check => !check.Passed).Select(check => check.Id));
    }

    // A API do desenho autentica por chave em cabeçalho (securitySchemes apiKey), sem renovação: a camada de sessão por cookie enganava.
    [Fact]
    public void Contrato_com_chave_em_cabecalho_gera_o_interceptor_da_chave_sem_renovacao_de_sessao()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth));
        FullStack();
        var plan = Read().Plan;
        var files = Files(plan);

        Assert.Contains("export const API_KEY_HEADER = 'X-Admin-Api-Key'", files["src/shared/api/axios-auth.ts"]);
        Assert.Contains("config.headers.set(API_KEY_HEADER, key)", files["src/shared/api/axios-auth.ts"]);
        Assert.DoesNotContain("refresh", string.Concat(files.Values), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("withCredentials", string.Concat(files.Values));
        Assert.DoesNotContain("_retry", files["src/shared/api/axios-auth.ts"]);
        Assert.All(new[] { "src/shared/auth/api-key-store.ts", "src/shared/auth/index.ts", "src/shared/api/axios-auth.test.ts" }, file => Assert.True(files.ContainsKey(file), file));
        Assert.All(new[] { "src/shared/auth/auth-session-api.ts", "src/shared/auth/auth-request-schema.ts", "src/shared/auth/auth-response-schema.ts" },
            file => Assert.False(files.ContainsKey(file), file));
        Assert.Contains(plan.Notes, note => note.Contains("chave no cabeçalho X-Admin-Api-Key") && note.Contains("não tem renovação de sessão"));
        Assert.All(ScaffoldFrontend.KeyFiles(ScaffoldPlans.Auth(plan)), file => Assert.True(files.ContainsKey(file), file));
    }

    [Fact]
    public void A_conferencia_exige_o_cabecalho_do_contrato_e_reprova_a_renovacao_que_o_contrato_nao_pede()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth));
        FullStack();
        var plan = Read().Plan;
        Scaffolded(plan);
        var ok = Read();
        Write("frontend/src/shared/auth/auth-session-api.ts", "export const refreshToken = () => {}");
        var withRefresh = Read();
        Write("frontend/src/shared/auth/auth-session-api.ts", "");
        File.Delete(Path.Combine(_root, "frontend", "src", "shared", "auth", "auth-session-api.ts"));
        Write("frontend/src/shared/api/axios-auth.ts", "export const API_KEY_HEADER = 'Authorization'");
        var wrongHeader = Read();

        Assert.True(ok.Done, string.Join("; ", ok.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Contains("A chave da API vai no cabeçalho X-Admin-Api-Key, sem renovação de sessão", ok.Checks.Single(check => check.Id == "auth").Label);
        Assert.Equal("há renovação de sessão que o contrato não pede", withRefresh.Checks.Single(check => check.Id == "auth").Detail);
        Assert.Equal("o cabeçalho do contrato não aparece", wrongHeader.Checks.Single(check => check.Id == "auth").Detail);
    }

    // Quando o contrato não diz como autentica, o esqueleto não inventa renovação de sessão e a conferência avisa.
    [Fact]
    public void Sem_contrato_de_autenticacao_nao_gera_a_camada_de_renovacao_e_a_conferencia_diz_isso()
    {
        RawScope(FrontendOnlyScope());
        FullStack();
        var plan = Read().Plan;
        var files = Files(plan);
        Scaffolded(plan);
        var done = Read();
        Write("frontend/src/shared/auth/auth-session-api.ts", "export const refreshToken = () => {}");
        var invented = Read();

        Assert.DoesNotContain(files.Keys, file => file.StartsWith("src/shared/auth/") || file.EndsWith("axios-auth.ts"));
        Assert.DoesNotContain("axios-auth", files["src/shared/api/http.ts"]);
        Assert.DoesNotContain("withCredentials", string.Concat(files.Values));
        Assert.Equal("export * from './axios-base'\nexport * from './http'\n", files["src/shared/api/index.ts"].ReplaceLineEndings("\n"));
        Assert.Contains(plan.Notes, note => note.Contains("não diz como o sistema existente autentica") && note.Contains("securitySchemes"));
        Assert.True(done.Done, string.Join("; ", done.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Contains("não foi declarada no escopo", done.Checks.Single(check => check.Id == "auth").Label);
        Assert.False(invented.Done);
        Assert.Equal("há interceptor ou renovação de sessão que o contrato não declarou", invented.Checks.Single(check => check.Id == "auth").Detail);
    }

    [Fact]
    public void Contrato_com_sessao_por_cookie_mantem_a_renovacao_e_sem_autenticacao_nao_traz_camada()
    {
        FullStack();
        RawScope(FrontendOnlyScope("""{"kind": "session-cookie"}"""));
        var session = Files(Read().Plan);
        RawScope(FrontendOnlyScope("""{"kind": "none"}"""));
        var plan = Read().Plan;
        var none = Files(plan);

        Assert.Contains("_retry", session["src/shared/api/axios-auth.ts"]);
        Assert.True(session.ContainsKey("src/shared/auth/auth-session-api.ts"));
        Assert.DoesNotContain(none.Keys, file => file.StartsWith("src/shared/auth/") || file.EndsWith("axios-auth.ts"));
        Assert.Contains(plan.Notes, note => note.Contains("não autentica"));
    }

    // O desenho tinha create=frontend e repositório que já existe: o app nasceu em frontend/, com compose e registro na raiz do mesmo repositório.
    [Fact]
    public void So_frontend_em_repositorio_dedicado_nasce_na_raiz()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth, RemoteRepository));
        FullStack();
        var plan = Read().Plan;
        var steps = plan.Steps.ToDictionary(step => step.Id);

        Assert.Equal(".", plan.FrontendDirectory);
        Assert.DoesNotContain(plan.Steps, step => step.Directory == "frontend");
        Assert.Equal((".", "npm create vite@8 spock-frontend-tmp -- --template react-ts"), (steps["F1"].Directory, steps["F1"].Command));
        Assert.StartsWith("node -e ", steps["F1b"].Command);
        Assert.Contains("if(!fs.existsSync(f))", steps["F1b"].Command);
        Assert.Contains("spock-frontend-tmp", steps["F1b"].Command);
        Assert.Equal("npm pkg set name=loja-nova", steps["F1c"].Command);
        Assert.Equal(".", steps["F2"].Directory);
        Assert.Equal(".", steps["T1"].Directory);
        Assert.Contains("build: .\n", steps["D1"].Content);
        Assert.DoesNotContain("./frontend", steps["D1"].Content);
        Assert.Contains(".spock", steps["F11"].Content);
        Assert.All(plan.Verification.Where(step => step.Part is "frontend" or "testes"), step => Assert.Equal(".", step.Directory));
        Assert.Contains(plan.Notes, note => note.StartsWith("O frontend nasce na raiz do repositório", StringComparison.Ordinal));
        Assert.Contains("não crie a pasta frontend/", ScaffoldGuide.For(plan, _root));
    }

    [Fact]
    public void A_conferencia_olha_a_raiz_quando_o_frontend_nasce_nela()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth, RemoteRepository));
        FullStack();
        var empty = Read();
        Scaffolded(empty.Plan);
        var done = Read();
        File.Delete(Path.Combine(_root, ".gitignore"));
        var withoutIgnore = Read();

        Assert.Contains("package.json fixa react e react-dom em 19.3.1", empty.Checks.Single(check => check.Id == "react").Label);
        Assert.DoesNotContain("frontend/", empty.Checks.Single(check => check.Id == "react").Label);
        Assert.Contains("gitignore", empty.Checks.Select(check => check.Id));
        Assert.True(done.Done, string.Join("; ", done.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Equal(".", done.Plan.FrontendDirectory);
        Assert.Equal(["gitignore"], withoutIgnore.Checks.Where(check => !check.Passed).Select(check => check.Id));
    }

    [Theory]
    [InlineData("""{"where": "existing-remote", "url": "https://github.com/loja-nova/painel.git", "layout": "monorepo"}""", "monorepo")]
    [InlineData("""{"where": "local"}""", null)]
    [InlineData("""{"where": "local", "layout": "monorepo"}""", "monorepo")]
    public void Monorepo_ou_repositorio_sem_dedicacao_declarada_mantem_o_frontend_em_subpasta(string repository, string? noteContains)
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth, $", \"repository\": {repository}"));
        FullStack();
        var plan = Read().Plan;

        Assert.Equal("frontend", plan.FrontendDirectory);
        Assert.Equal(("frontend", "npm install"), (plan.Steps.Single(step => step.Id == "F3").Directory, plan.Steps.Single(step => step.Id == "F3").Command));
        Assert.Equal((".", "npm create vite@8 frontend -- --template react-ts"), (plan.Steps.Single(step => step.Id == "F1").Directory, plan.Steps.Single(step => step.Id == "F1").Command));
        Assert.Contains("build: ./frontend", plan.Steps.Single(step => step.Id == "D1").Content);
        if (noteContains is not null) Assert.Contains(plan.Notes, note => note.Contains(noteContains));
    }

    [Fact]
    public void Repositorio_que_ja_tem_um_backend_na_raiz_e_monorepo_mesmo_sem_declarar()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth, RemoteRepository));
        FullStack();
        Write("backend/Program.cs", "// api");
        var plan = Read().Plan;

        Assert.Equal("frontend", plan.FrontendDirectory);
        Assert.Contains(plan.Notes, note => note.Contains("a raiz já tem outro projeto") && note.Contains("repository.layout"));
    }

    [Fact]
    public void Repositorio_dedicado_declarado_vale_mesmo_com_outro_projeto_na_raiz()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth, """, "repository": {"where": "local", "layout": "dedicated"}"""));
        FullStack();
        Write("backend/Program.cs", "// api");

        Assert.Equal(".", Read().Plan.FrontendDirectory);
    }

    [Fact]
    public void Com_os_dois_o_frontend_continua_em_pasta_irma_do_backend()
    {
        RawScope("""{"create": "both", "repository": {"where": "existing-remote", "url": "https://github.com/loja-nova/painel.git", "layout": "dedicated"}}""");
        FullStack();
        var plan = Read().Plan;

        Assert.Equal("frontend", plan.FrontendDirectory);
        Assert.Equal(("frontend", "npm install"), (plan.Steps.Single(step => step.Id == "F3").Directory, plan.Steps.Single(step => step.Id == "F3").Command));
    }

    private ProjectScaffoldTools Tools() =>
        new(() => _workspace, new TestFilesFactory(), _root, McpScope.Of(_projectId), new FakeClock { UtcNow = Now }, catalog: Catalog);

    private McpTool Tool(string name) => Tools().Tools().Single(tool => tool.Info.Name == name);

    private static async Task<string> Call(McpTool tool) => (await McpContracts.ReplyAsync(tool, new McpCall([], "teste", CancellationToken.None))).Text;

    [Fact]
    public async Task Preparar_entrega_versoes_comandos_e_registro_sem_rodar_nada()
    {
        var unsupported = await Call(Tool(ProjectScaffoldTools.PrepareTool));
        FullStack();
        var text = await Call(Tool(ProjectScaffoldTools.PrepareTool));

        Assert.Contains("Grave antes a especificação", unsupported);
        Assert.Contains($"Raiz do projeto: {_root}", text);
        Assert.Contains("- .NET 10.0.15 (linha 10.0, lts, suporte até 2028-11-14):", text);
        Assert.Contains("B3. Criar a API (pasta backend)\n   dotnet new webapi -n LojaNova.Api -o src/LojaNova.Api -f net10.0", text);
        Assert.Contains("F2. Fixar o Node (pasta frontend)\n   Grave .nvmrc com exatamente:\n```\n26.13.1\n```", text);
        Assert.Contains("\"version\": \"19.3.1\"", text);
        Assert.Contains("Não implemente funcionalidade", text);
        Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(_root), path => !path.EndsWith(".spock", StringComparison.Ordinal));
        Assert.All(Tools().Tools(), tool => Assert.False(tool.Info.OpenWorld));
    }

    [Fact]
    public async Task Conferir_diz_o_que_falta_e_pede_a_verificacao_quando_os_arquivos_conferem()
    {
        FullStack();
        var check = Tool(ProjectScaffoldTools.CheckTool);
        var nothing = await Call(check);
        Scaffolded(Read().Plan);
        var done = await Call(check);

        Assert.Contains("0 de 24 verificações passando", nothing);
        Assert.Contains("- frontend/.nvmrc fixa o Node 26.13.1 (arquivo ausente)", nothing);
        Assert.Contains("passa nas 24 verificações", done);
        Assert.Contains("Rode a verificação (backend: dotnet build; backend: dotnet test; frontend: npm run build; frontend: npm run lint; frontend: npm run test; .: docker compose build)", done);
    }

    private static string[] KitSteps(ScaffoldPlan plan) => [.. plan.Steps.Where(step => step.Part == ScaffoldKit.Part).Select(step => step.Id)];

    // O esqueleto de um projeto novo saía sem biblioteca de componentes, sem tema e sem tela: a interface nascia em HTML cru.
    [Fact]
    public void Decisao_do_kit_traz_o_kit_o_provider_o_tema_a_fonte_o_roteador_e_uma_tela_testada()
    {
        FullStack();
        Decide(KitDecision);
        var plan = Read().Plan;
        var steps = plan.Steps.ToDictionary(step => step.Id);
        var files = plan.Steps.Where(step => step.File is not null && step.Part == ScaffoldKit.Part).ToDictionary(step => step.File!, step => step.Content!);

        Assert.Equal(Enumerable.Range(1, 26).Select(number => $"K{number}"), KitSteps(plan));
        Assert.Equal(("frontend", "npm install --save-exact @mariliz/ui-kit@0.11.4 @mui/material@9.6.0 @mui/x-data-grid@9.19.0 @emotion/react@11.14.0 @emotion/styled@11.14.1 react-hook-form@7.93.0"),
            (steps["K1"].Directory, steps["K1"].Command));
        Assert.Equal("npm install --save-exact react-router-dom@7.18.8 @hookform/resolvers@7.0.22 @fontsource/lato@5.3.1", steps["K2"].Command);
        Assert.Equal("npm install --save-exact --save-dev axe-core@4.14.1 @testing-library/user-event@14.6.15 playwright-core@1.66.1", steps["K3"].Command);
        Assert.All(ScaffoldKit.All, item => Assert.DoesNotContain("^", item.Version));
        var main = steps["H16"].Content!;
        Assert.Equal("src/main.tsx", steps["H16"].File);
        Assert.Contains("<AppProvider>", main);
        Assert.Contains("<Provider theme={themes[mode]}>", files[ScaffoldKit.AppProviderFile]);
        Assert.Contains("@fontsource/lato/400.css", main);
        Assert.Contains("<BrowserRouter>", main);
        Assert.Contains("QueryClientProvider", main);
        Assert.Contains("LinkComponent: LinkBehavior", files[ScaffoldKit.ThemeFile]);
        Assert.Contains("colorScheme: mode", files[ScaffoldKit.ThemeFile]);
        Assert.Contains("contraste de", files[ScaffoldKit.ThemeTestFile]);
        Assert.Contains("title=\"Página não encontrada\"", files[ScaffoldKit.AppFile]);
        // A partida é do produto, não um formulário de exemplo.
        Assert.Contains("<PageHeader title={PRODUCT_NAME} />", files[ScaffoldKit.HomeFile]);
        Assert.Contains("EmptyState", files[ScaffoldKit.HomeFile]);
        Assert.DoesNotContain("FormProvider", files[ScaffoldKit.HomeFile]);
        Assert.Contains("accessibilityViolations(container)", files[ScaffoldKit.HomeTestFile]);
        Assert.Contains(plan.Notes, note => note.StartsWith("Interface: a decisão do projeto é o @mariliz/ui-kit.", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Steps.Where(step => step.File is not null), step => step.Content!.Contains("<button", StringComparison.Ordinal) || step.Content.Contains("<input", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("""{"designSystem": {"choice": "other", "identity": "Guia de marca da Loja", "reason": "Marca própria.", "requirements": []}}""", "outra identidade (Guia de marca da Loja)")]
    [InlineData("""{"designSystem": {"choice": "none", "reason": "Ferramenta interna mínima.", "requirements": []}}""", "não usar design system")]
    [InlineData(null, "não tem a decisão de design system")]
    public void Sem_a_decisao_do_kit_o_esqueleto_nao_traz_o_kit_e_diz_o_motivo(string? decision, string noteContains)
    {
        FullStack();
        if (decision is not null) Decide(decision);
        var plan = Read().Plan;

        Assert.Empty(KitSteps(plan));
        Assert.Contains(plan.Notes, note => note.StartsWith("Interface:", StringComparison.Ordinal) && note.Contains(noteContains, StringComparison.Ordinal));
        Assert.DoesNotContain("@mariliz/ui-kit", plan.Steps.Single(step => step.Id == "H16").Content);
    }

    [Fact]
    public void Backend_sozinho_nao_traz_o_kit_nem_a_nota_de_interface()
    {
        Architecture("**backend**: ASP.NET Core. Equipe .NET.");
        Decide(KitDecision);
        var plan = Read().Plan;

        Assert.Empty(KitSteps(plan));
        Assert.DoesNotContain(plan.Notes, note => note.StartsWith("Interface:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_conferencia_do_kit_exige_as_versoes_o_provider_com_a_fonte_e_o_teste_de_acessibilidade()
    {
        FullStack();
        Decide(KitDecision);
        var plan = Read().Plan;
        Scaffolded(plan);
        var withoutKit = Read();
        Scaffolded(plan, kit: true);
        var withKit = Read();
        Write("frontend/src/main.tsx", ScaffoldFrontend.Main);
        var noProvider = Read();
        Scaffolded(plan, kit: true);
        File.Delete(Path.Combine(_root, "frontend", "src", "features", "home", "index.test.tsx"));
        var noA11y = Read();

        Assert.Equal(["kit-deps", "kit-provider", "kit-a11y", "kit-experience", "kit-visual"], withoutKit.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.True(withKit.Done, string.Join("; ", withKit.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Equal(["kit-provider"], noProvider.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.Equal(["kit-a11y"], noA11y.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.Contains("falta o Provider", noProvider.Checks.Single(check => check.Id == "kit-provider").Detail);
    }

    // ---- A casca decidida pela análise do formato da interface ----

    private static string KitWithLayout(params Design.ResourceSignal[] resources)
    {
        var areas = resources.Select(resource => resource.Area).OfType<string>().Distinct().ToList();
        var layout = Design.InterfaceLayoutAnalyzer.Analyze(new Design.InterfaceSignals(resources, areas, 1, true, false, false, true, true, false, resources.Length * 3));
        return "{\"designSystem\": {\"choice\": \"kit\", \"package\": \"@mariliz/ui-kit\", \"reason\": \"Padrão da organização.\", \"requirements\": []}, \"accessibilityRequired\": true, \"layout\": " + layout.ToJson().ToJsonString() + "}";
    }

    private static Design.ResourceSignal Resource(string name, string? area = null, int fields = 4) =>
        new(name, Create: true, Update: true, Delete: true, Fields: fields, Filters: 2, Paginated: true, Area: area);

    private static Design.ResourceSignal[] Many() =>
        [.. new[] { "Vagas", "Candidatos", "Empresas", "Entrevistas", "Usuários", "Perfis", "Relatórios", "Planos" }.Select((name, index) => Resource(name, index < 4 ? "Recrutamento" : "Administração", index == 0 ? 10 : 4))];

    [Fact]
    public void Com_a_analise_gravada_o_esqueleto_traz_a_casca_com_menu_lateral_as_rotas_e_os_testes()
    {
        FullStack();
        Decide(KitWithLayout(Many()));
        var plan = Read().Plan;
        var files = plan.Steps.Where(step => step.File is not null && step.Part == ScaffoldKit.Part).ToDictionary(step => step.File!, step => step.Content!);

        Assert.Equal(Enumerable.Range(1, 51).Select(number => $"K{number}"), KitSteps(plan));
        var layout = files["src/shared/layout/app-layout.tsx"];
        Assert.Contains("<Menu items={items} open={expanded}", layout);
        Assert.Contains("useFocusTitle(pathname)", layout);
        Assert.Contains("aria-label=\"Navegação principal\"", layout);
        Assert.Contains("Pular para o conteúdo", layout);
        Assert.Contains("<Breadcrumb", layout);
        Assert.Contains("<Drawer", layout);
        // O recuo vem do que o Menu informa, e a proporção dos itens é a do kit.
        Assert.Contains("drawerWidthMain={setMenuWidth}", layout);
        Assert.DoesNotContain(".Mui", layout);
        var navigation = files["src/shared/layout/navigation.ts"];
        Assert.Contains("title: \"Recrutamento\"", navigation);
        Assert.Contains("path: \"/recrutamento\"", navigation);
        Assert.Contains("{ label: \"Usuários\", href: \"/administracao/usuarios\", icon: UserGroupIcon }", navigation);
        var app = files["src/app/App.tsx"];
        Assert.Contains("<Route element={<AppLayout />}>", app);
        Assert.Contains("<Route path={\"/recrutamento/vagas\"} element={<VagasPage />} />", app);
        var page = files["src/features/recrutamento/vagas/index.tsx"];
        // A tela já nasce funcionando, no formato decidido: cadastro grande leva à página de criação.
        Assert.Contains("href={\"/recrutamento/vagas/novo\"}", page);
        Assert.Contains("title={\"Vagas\"}", page);
        Assert.DoesNotContain("Tela em construção", page);
        Assert.Contains("variant=\"h4\" component=\"h1\" tabIndex={-1}", files[ScaffoldKit.PageModelFile]);
        Assert.Contains("accessibilityViolations", files["src/shared/layout/app-layout.test.tsx"]);
        Assert.Contains("src/app/App.test.tsx", files.Keys);
        Assert.DoesNotContain("<main>", files["src/features/home/index.tsx"]);
        // Com casca, a partida traz um atalho por destino do menu, e o breadcrumb tem rótulo para os endereços que o esqueleto cria.
        var home = files["src/features/home/index.tsx"];
        Assert.Contains("title={PRODUCT_NAME}", home);
        Assert.Contains("navigation.map((group)", home);
        Assert.DoesNotContain("Cumprimentar", home);
        Assert.Contains("\"/recrutamento/vagas/novo\": \"Criar\",", navigation);
        Assert.Contains("title: known?.label ?? pageLabels[url] ?? group?.title ?? readable(part)", layout);
        Assert.Contains("todo endereço fixo do App tem rótulo no breadcrumb", files["src/app/App.test.tsx"]);
        // Cada tela é carregada sob demanda, nunca importada de uma vez.
        Assert.Contains("const VagasPage = lazy(() => import('@/features/recrutamento/vagas').then((module) => ({ default: module.VagasPage })))", app);
        Assert.Contains("const HomePage = lazy(() => import('@/features/home').then((module) => ({ default: module.HomePage })))", app);
        Assert.DoesNotContain("import { VagasPage }", app);
        Assert.Contains("<RouteBoundary routeKey={pathname}>", files["src/shared/layout/app-layout.tsx"]);
        Assert.Contains("<ErrorBoundary", plan.Steps.Single(step => step.File == ScaffoldFrontend.MainFile).Content);
        Assert.DoesNotContain(files.Keys, path => path.StartsWith("src/pages/", StringComparison.Ordinal));
        // O exemplo do service nasce no primeiro domínio, um arquivo por responsabilidade, e a tela não chama a API.
        Assert.Equal(["index.ts", "vagas-api.ts", "vagas-keys.ts", "vagas-queries.ts", "vagas-request-schema.ts", "vagas-response-schema.ts"],
            files.Keys.Where(path => path.StartsWith("src/features/recrutamento/service/", StringComparison.Ordinal)).Select(path => path[(path.LastIndexOf('/') + 1)..]).Order(StringComparer.Ordinal));
        Assert.Contains("http.get<unknown>('/vagas'", files["src/features/recrutamento/service/vagas-api.ts"]);
        Assert.Contains("ListResponseSchema.parse(data)", files["src/features/recrutamento/service/vagas-api.ts"]);
        Assert.DoesNotContain("toast.", files["src/features/recrutamento/service/vagas-queries.ts"]);
        Assert.Contains("useVagasList", files["src/features/recrutamento/service/index.ts"]);
        Assert.Contains(plan.Steps, step => step.Id == "S1" && step.File == "src/test/architecture.test.ts");
        Assert.Contains(plan.Notes, note => note.StartsWith("Formato da interface: SPA autenticada", StringComparison.Ordinal) && note.Contains("traz a casca decidida", StringComparison.Ordinal));
    }

    [Fact]
    public void Poucos_destinos_geram_a_barra_superior_sem_o_recolher_do_menu()
    {
        FullStack();
        Decide(KitWithLayout(Resource("Clientes", fields: 3), Resource("Produtos", fields: 3)));
        var layout = Read().Plan.Steps.Single(step => step.File == "src/shared/layout/app-layout.tsx").Content!;

        Assert.Contains("component=\"header\"", layout);
        Assert.DoesNotContain("<Menu ", layout);
        Assert.DoesNotContain("<Breadcrumb", layout);
    }

    [Fact]
    public void O_texto_vindo_do_desenho_entra_na_casca_sempre_como_literal()
    {
        FullStack();
        Decide(KitWithLayout(Resource("Pedido \"*/ {x}", fields: 3), Resource("Itens", fields: 3)));
        var steps = Read().Plan.Steps.Where(step => step.File is not null && step.Part == ScaffoldKit.Part).ToList();

        var page = steps.Single(step => step.File!.StartsWith("src/features/pedido", StringComparison.Ordinal) && step.File.EndsWith("/index.tsx", StringComparison.Ordinal)).Content!;
        Assert.Contains("\"Pedido \\\"*/ {x}\"", page);
        Assert.DoesNotContain("de Pedido \"*/", page);
        Assert.Contains("\"Pedido \\\"*/ {x}\"", steps.Single(step => step.File == "src/shared/layout/navigation.ts").Content);
    }

    [Fact]
    public void Sem_recursos_e_sem_analise_gravada_o_esqueleto_do_kit_continua_o_de_antes()
    {
        FullStack();
        Decide(KitDecision);
        var plan = Read().Plan;

        Assert.Equal(Enumerable.Range(1, 26).Select(number => $"K{number}"), KitSteps(plan));
        Assert.DoesNotContain(plan.Steps, step => step.File == "src/shared/layout/app-layout.tsx");
        Assert.DoesNotContain(plan.Notes, note => note.StartsWith("Formato da interface:", StringComparison.Ordinal));
    }

    [Fact]
    public void A_conferencia_da_casca_exige_o_layout_as_rotas_de_cada_destino_e_os_testes()
    {
        FullStack();
        Decide(KitWithLayout(Many()));
        var plan = Read().Plan;
        Scaffolded(plan, kit: true);
        var done = Read();
        File.Delete(Path.Combine(_root, "frontend", "src", "features", "administracao", "planos", "index.tsx"));
        var noScreen = Read();
        Scaffolded(plan, kit: true);
        Write("frontend/src/shared/layout/app-layout.tsx", "export function AppLayout() { return null }");
        var noShell = Read();
        Scaffolded(plan, kit: true);
        File.Delete(Path.Combine(_root, "frontend", "src", "app", "App.test.tsx"));
        var noTests = Read();

        Assert.True(done.Done, string.Join("; ", done.Checks.Where(check => !check.Passed).Select(check => $"{check.Id}: {check.Detail}")));
        Assert.Equal(["layout-routes"], noScreen.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.Contains("planos/index.tsx", noScreen.Checks.Single(check => check.Id == "layout-routes").Detail);
        Assert.Equal(["kit-experience", "layout-shell"], noShell.Checks.Where(check => !check.Passed).Select(check => check.Id));
        Assert.Equal(["layout-tests"], noTests.Checks.Where(check => !check.Passed).Select(check => check.Id));
    }

    [Fact]
    public async Task O_roteiro_do_agente_diz_para_usar_o_kit_so_quando_a_decisao_e_o_kit()
    {
        FullStack();
        var without = await Call(Tool(ProjectScaffoldTools.PrepareTool));
        Decide(KitDecision);
        var with = await Call(Tool(ProjectScaffoldTools.PrepareTool));

        Assert.DoesNotContain("nunca button, input, select", without);
        Assert.Contains("nunca button, input, select, textarea ou table crus", with);
        Assert.Contains("K1. Instalar o @mariliz/ui-kit", with);
    }

    // O Spock não pode cobrar do agente o que o próprio esqueleto descumpre: nada solto na raiz, cada teste ao lado da unidade e nenhum nome de rodada.
    [Theory]
    [InlineData("casca")]
    [InlineData("kit sem formato")]
    [InlineData("sem kit")]
    [InlineData("chave em cabeçalho")]
    public void O_esqueleto_gerado_passa_nas_proprias_regras_de_organizacao(string variant)
    {
        FullStack();
        if (variant == "casca") Decide(KitWithLayout(Many()));
        else if (variant == "kit sem formato") Decide(KitDecision);
        else if (variant == "chave em cabeçalho")
        {
            Architecture("**frontend**: React com Vite e TypeScript. Painel interno.");
            RawScope(FrontendOnlyScope("""{"kind": "api-key-header", "header": "X-Api-Key"}"""));
        }
        var plan = Read().Plan;
        var written = plan.Steps.Where(step => step.File?.StartsWith("src/", StringComparison.Ordinal) == true).ToList();
        // No plano sem o kit o App também vem do Spock: o do template sairia na raiz de src.
        Assert.Contains(written, step => step.File == ScaffoldKit.AppFile);
        Assert.Contains(plan.Steps, step => step.Command?.Contains("'src/App.tsx'", StringComparison.Ordinal) == true);

        var changes = written.Select(step => new ChangedFile(step.File!, null, FileStatuses.Added,
            step.Content!.Split('\n').Length, 0,
            [new DiffHunk(1, null, step.Content.Split('\n').Select((line, index) => new DiffLine('+', null, index + 1, line)).ToList())], null)).ToList();
        var structure = CodeStructureAnalyzer.Recommend(UiFrameworks.React, []);
        var drafts = new List<FindingDraft>();
        SourceLayoutDetectors.Run(new ChangeSet("working_tree", null, null, null, null, changes, [], 0, false, [], "git"), structure, new TestFilesFactory().Open(_root), drafts);

        Assert.Empty(drafts.Select(draft => $"{draft.RuleId} {draft.Path}"));
    }

    // A interface lê a mesma fixture no Zod.
    [Fact]
    public void Contrato_da_criacao_do_projeto_tem_fixture_gerada_pelo_motor()
    {
        FullStack();
        Decide(KitDecision);
        Write("frontend/.nvmrc", "26.13.1\n");
        var session = new EngineSession("test", scaffold: new ScaffoldService(_workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, Catalog));
        var response = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.ProjectScaffold,
            ["params"] = new JsonObject { ["projectId"] = _projectId }
        }.ToJsonString()).Response;
        var result = response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());

        var pretty = result.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", "scaffold.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "project.scaffold: o resultado mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    private Dictionary<string, string> Written(ScaffoldPlan plan) => plan.Steps.Where(step => step.File is not null && step.Directory != ScaffoldPlans.BackendFolder).ToDictionary(step => step.File!, step => step.Content!);

    private const string KeyContract = """{"openapi": "3.0.4", "components": {"securitySchemes": {"AdminApiKey": {"type": "apiKey", "in": "header", "name": "X-Admin-Api-Key"}}}, "paths": {}}""";

    // Com chave e kit, o acesso já vem pronto: sem ele o agente escrevia uma tela solta, a casca ficava sem Sair e a conferência visual não passava dela.
    [Fact]
    public void Kit_com_chave_traz_a_tela_de_acesso_o_nome_do_produto_o_sair_e_o_roteiro_que_entra()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth));
        FullStack();
        Decide(KitWithLayout(Many()));
        Write(".spock/arquitetura/especificacao.md", "# Painel <Interno> & Cia\n\nTexto.\n");

        var files = Written(Read().Plan);

        Assert.Contains("export const PRODUCT_NAME = \"Painel <Interno> & Cia\"", files["src/shared/product.ts"]);
        Assert.Contains("<title>Painel &lt;Interno&gt; &amp; Cia</title>", files["index.html"]);
        Assert.Contains("<html lang=\"pt-BR\">", files["index.html"]);
        Assert.Contains("setApiKey(chave)", files["src/features/access/index.tsx"]);
        Assert.Contains("placeItems: 'center'", files["src/features/access/index.tsx"]);
        Assert.Contains("const key = useApiKey()", files["src/app/App.tsx"]);
        Assert.Contains("<AccessPage />", files["src/app/App.tsx"]);
        Assert.Contains("{PRODUCT_NAME}", files["src/shared/layout/app-layout.tsx"]);
        Assert.Contains("onClick={clearApiKey}", files["src/shared/layout/app-layout.tsx"]);
        Assert.Contains("setApiKey('chave-de-teste')", files["src/app/App.test.tsx"]);
        Assert.Contains("{ label: 'Chave de acesso', value: 'chave-de-exemplo' }", files["scripts/visual-screens.mjs"]);
        Assert.Contains("{ name: 'acesso', route: '/', public: true }", files["scripts/visual-screens.mjs"]);
        Assert.Contains("await enter(page)", files["scripts/visual-check.mjs"]);
    }

    [Fact]
    public void Kit_sem_casca_e_com_chave_tambem_poe_o_app_atras_do_acesso()
    {
        RawScope(FrontendOnlyScope(ApiKeyAuth));
        FullStack();
        Decide(KitDecision);

        var files = Written(Read().Plan);

        Assert.Contains("<AccessPage />", files["src/app/App.tsx"]);
        Assert.True(files.ContainsKey("src/features/access/index.tsx"));
        Assert.True(files.ContainsKey("src/shared/product.ts"));
        Assert.Contains("export const PRODUCT_NAME = \"loja-nova\"", files["src/shared/product.ts"]);
    }

    [Fact]
    public void Sem_chave_nao_ha_tela_de_acesso_nem_sair()
    {
        FullStack();
        Decide(KitWithLayout(Many()));

        var files = Written(Read().Plan);

        Assert.DoesNotContain(files.Keys, file => file.StartsWith("src/features/access/", StringComparison.Ordinal));
        Assert.DoesNotContain("LogoutIcon", files["src/shared/layout/app-layout.tsx"]);
        Assert.Contains("export const access = []", files["scripts/visual-screens.mjs"]);
    }

    // Com um nome de 31 caracteres o título quebrava em duas linhas e espremia o botão do menu no celular.
    [Fact]
    public void Nome_de_produto_longo_nao_espreme_o_botao_do_menu()
    {
        FullStack();
        Decide(KitWithLayout(Many()));
        Write(".spock/arquitetura/especificacao.md", "# Console do Integrador de Marketplaces\n\nTexto.\n");

        var files = Written(Read().Plan);
        var layout = files["src/shared/layout/app-layout.tsx"];
        var button = layout.Split('\n').Single(line => line.Contains("aria-label=\"Abrir menu de navegação\"", StringComparison.Ordinal));

        Assert.Contains("flexShrink: 0", button);
        Assert.Contains("minWidth: 0", layout);
    }

    // Texto longo da API: na linha de altura fixa ele se sobrepunha, e no celular as ações ficavam fora da tela.
    [Fact]
    public void A_tabela_tem_linha_da_altura_do_conteudo_e_no_celular_so_as_colunas_que_cabem()
    {
        FullStack();
        Decide(KitWithLayout(Many()));

        var files = Written(Read().Plan);

        Assert.Contains("getRowHeight: () => 'auto'", files["src/shared/ui/theme.ts"]);
        Assert.Contains("export function usePhoneColumns", files[ScaffoldKit.ColumnsFile]);
    }

    // O DataTable com labelRowsPerPage troca a tradução inteira da tabela e o resto volta em inglês.
    [Fact]
    public void A_paginacao_fica_em_portugues_pelo_tema()
    {
        FullStack();
        Decide(KitWithLayout(Many()));

        var files = Written(Read().Plan);

        Assert.DoesNotContain(files, file => file.Value.Contains("labelRowsPerPage=", StringComparison.Ordinal));
        Assert.Contains("localeText: { paginationRowsPerPage: 'Por página' }", files["src/shared/ui/theme.ts"]);
    }

    [Fact]
    public void Escopo_sem_auth_segue_a_chave_que_o_contrato_do_repositorio_declara()
    {
        RawScope(FrontendOnlyScope());
        FullStack();
        Write("contracts/swagger.json", KeyContract);

        var plan = Read().Plan;

        Assert.Contains("export const API_KEY_HEADER = 'X-Admin-Api-Key'", Written(plan)["src/shared/api/axios-auth.ts"]);
        Assert.Contains(plan.Notes, note => note.Contains("o contrato do repositório declara chave no cabeçalho X-Admin-Api-Key"));
    }

    [Theory]
    // Dois esquemas: quem decide é a pessoa.
    [InlineData("""{"components": {"securitySchemes": {"a": {"type": "apiKey", "in": "header", "name": "X-Key"}, "b": {"type": "http", "scheme": "bearer"}}}, "paths": {}}""")]
    // Chave na query não vira cabeçalho.
    [InlineData("""{"components": {"securitySchemes": {"a": {"type": "apiKey", "in": "query", "name": "key"}}}, "paths": {}}""")]
    // Nome que não é de cabeçalho não entra no código gerado.
    [InlineData("""{"components": {"securitySchemes": {"a": {"type": "apiKey", "in": "header", "name": "x'; alert(1)//"}}}, "paths": {}}""")]
    public void Contrato_ambiguo_ou_estranho_deixa_a_autenticacao_sem_declaracao(string contract)
    {
        RawScope(FrontendOnlyScope());
        FullStack();
        Write("contracts/swagger.json", contract);

        var plan = Read().Plan;

        Assert.False(Written(plan).ContainsKey("src/shared/auth/api-key-store.ts"));
        Assert.Contains(plan.Notes, note => note.Contains("o escopo não diz como o sistema existente autentica"));
    }
}
