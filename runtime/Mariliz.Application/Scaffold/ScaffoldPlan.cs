using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Discovery;
using Mariliz.Application.Harness;
using Mariliz.Application.Ideas;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Scaffold;

/// <param name="CheckedAt">Quando o gerador do catálogo leu a fonte oficial: a data do registro.</param>
public sealed record ScaffoldTechnology(
    string Id,
    string Name,
    string Cycle,
    string Version,
    string Channel,
    string? Eol,
    string? Language,
    string Reason,
    string? Source,
    DateTimeOffset? CheckedAt);

/// <param name="Directory">Pasta, a partir da raiz do projeto, onde o comando roda ("." é a raiz).</param>
/// <param name="Content">Para os passos que gravam um arquivo, o conteúdo exato; nulo quando o passo é um comando.</param>
public sealed record ScaffoldStep(string Id, string Part, string Title, string Directory, string? Command, string? File, string? Content);

/// <param name="Problems">O que impede criar o projeto; com algum, o plano não traz passos.</param>
/// <param name="Verification">Comandos que o agente roda depois dos passos: build e testes de cada parte.</param>
public sealed record ScaffoldPlan(
    bool Supported,
    IReadOnlyList<string> Problems,
    IReadOnlyList<string> Notes,
    string ProjectName,
    bool Backend,
    bool Frontend,
    IReadOnlyList<ScaffoldTechnology> Technologies,
    IReadOnlyList<ScaffoldStep> Steps,
    IReadOnlyList<ScaffoldStep> Verification,
    string RecordPath,
    string? Record,
    ProjectScope? Scope = null);

// MV-6: da arquitetura aprovada em Da ideia ao projeto ao projeto criado. O plano é determinístico: a stack vem do documento
// aprovado, as versões da política do MV-5 (catálogo embutido e data), os comandos são os oficiais de cada ecossistema com a
// versão fixada. Quem executa é o agente da sessão; o motor não roda processo nem acessa a rede.
public static partial class ScaffoldPlans
{
    public const string RecordFile = "spock-versions.json";
    public const string BackendFolder = "backend";
    public const string FrontendFolder = "frontend";
    public const string Backend = "backend";
    public const string Frontend = "frontend";

    // O ciclo LTS ou STS só fixa a banda de recursos: "10.0.100" com latestFeature aceita qualquer SDK 10.0 corrigido.
    private const string SdkFeatureBand = ".100";
    private const string TypeScriptNote =
        "TypeScript fica na versão que o template do Vite traz: o catálogo ainda não tem a faixa que o typescript-eslint do template aceita, e a versão mais nova pode não ser aceita por ele.";

    public static ScaffoldPlan Plan(IProjectFiles files, string folderName, ReleaseCatalog catalog, DateOnly today)
    {
        var name = ProjectName(folderName);
        var documents = ArchitectureDocuments.Read(files);
        if (!documents.Present.Contains(documents.ArchitectureFile))
            return Unsupported(name, ["Grave antes a especificação, a arquitetura e o backlog em Da ideia ao projeto: o plano parte da stack aprovada."]);

        var problems = new List<string>();
        var notes = new List<string>();
        var scope = ReadScope(files, problems);
        if (problems.Count > 0) return Unsupported(name, problems);

        var backend = false;
        var frontend = false;
        foreach (var item in documents.Stack)
        {
            switch (Part(item))
            {
                case Backend when scope is { CreatesBackend: false }:
                    notes.Add($"{item.Area}: {item.Choice} não é criado: o escopo é só o frontend e o backend já existe.");
                    break;
                case Frontend when scope is { CreatesFrontend: false }:
                    notes.Add($"{item.Area}: {item.Choice} não é criado: o escopo é só o backend.");
                    break;
                case Backend: backend = true; break;
                case Frontend: frontend = true; break;
                case null when item.StackId is not null || item.Language:
                    problems.Add($"{item.Choice} ({item.Area}) ainda não é criado pelo Spock: esta versão cria API .NET e frontend React com Vite.");
                    break;
                default:
                    notes.Add($"{item.Area}: {item.Choice} não é criado aqui; fica para o projeto seguir a arquitetura.");
                    break;
            }
        }
        if (!backend && !frontend)
            problems.Add(scope is null
                ? "A stack aprovada não tem .NET nem React: esta versão cria API .NET e frontend React com Vite."
                : $"O escopo pede {ScopeText.CreateLabel(scope.Create)}, mas a stack aprovada não tem {(scope.CreatesFrontend ? "React" : ".NET")}: esta versão cria API .NET e frontend React com Vite.");
        if (problems.Count > 0) return Unsupported(name, problems);

        var ids = new List<string>();
        if (backend) ids.Add("dotnet");
        if (frontend) ids.AddRange(["node", "react", "vite", "axios", "zod", "tanstack-query"]);
        var report = VersionPolicy.Recommend(ids, VersionGoals.Production, catalog, today);
        var technologies = new List<ScaffoldTechnology>();
        foreach (var recommendation in report.Technologies)
        {
            if (recommendation.Choice is not { Version: not null } choice)
            {
                problems.Add($"O catálogo não tem uma versão recomendável de {recommendation.Name}.");
                continue;
            }
            technologies.Add(new(recommendation.TechnologyId, recommendation.Name, choice.Cycle, choice.Version, choice.Channel, choice.Eol,
                choice.Language, choice.Reason, recommendation.Source, recommendation.CheckedAt));
            notes.AddRange(recommendation.Notes.Select(note => $"{recommendation.Name}: {note}"));
        }
        if (problems.Count > 0) return Unsupported(name, problems);
        if (frontend) notes.Add(TypeScriptNote);

        var byId = technologies.ToDictionary(technology => technology.Id);
        var steps = new List<ScaffoldStep>();
        var verification = new List<ScaffoldStep>();
        var api = backend ? FrontendApi.Created : frontend && scope?.ExistingApi is not null ? FrontendApi.Existing : FrontendApi.None;
        if (api == FrontendApi.Existing)
            notes.Add($"O frontend chama /api no sistema existente ({scope!.ExistingApi!.Location}): em desenvolvimento, defina DEV_API_PROXY no .env; no contêiner, API_UPSTREAM com host:porta. O Spock não inventa o endereço.");
        if (backend) AddBackend(steps, verification, name, byId["dotnet"]);
        if (frontend) AddFrontend(steps, verification, api, byId);
        steps.Add(new("D1", ScaffoldDocker.Part, "Gravar o docker-compose.yml que sobe o projeto", ".", null, ScaffoldDocker.ComposeFile, ScaffoldDocker.Compose(backend, frontend, api)));
        verification.Add(new("V5", ScaffoldDocker.Part, "Construir as imagens (só se o Docker estiver instalado)", ".", "docker compose build", null, null));
        var record = Record(technologies, notes, catalog.GeneratedAt);
        steps.Add(new("R1", "registro", "Gravar o registro das versões", ".", null, RecordFile, record));
        return new(true, [], notes, name, backend, frontend, technologies, steps, verification, RecordFile, record, scope);
    }

    // O escopo gravado junto dos documentos (.spock/arquitetura/escopo.json) diz o que criar; sem ele, vale a stack, como antes.
    private static ProjectScope? ReadScope(IProjectFiles files, List<string> problems)
    {
        var path = IdeaDocuments.ScopeFile(files.Naming());
        var text = files.ReadText(path);
        if (text is null) return null;
        try
        {
            var (scope, scopeProblems) = ProjectScope.Parse(JsonNode.Parse(text));
            problems.AddRange(scopeProblems.Select(problem => $"{path}: {problem}"));
            return scope;
        }
        catch (JsonException)
        {
            problems.Add($"{path} não é um JSON válido: grave o escopo de novo em Da ideia ao projeto.");
            return null;
        }
    }

    public static string TargetFramework(string cycle) => "net" + cycle;

    public static string SdkVersion(string cycle) => cycle + SdkFeatureBand;

    public static string ApiProject(string name) => name + ".Api";

    public static string TestProject(string name) => name + ".Api.Tests";

    private static void AddBackend(List<ScaffoldStep> steps, List<ScaffoldStep> verification, string name, ScaffoldTechnology dotnet)
    {
        var framework = TargetFramework(dotnet.Cycle);
        var api = ApiProject(name);
        var tests = TestProject(name);
        steps.Add(new("B1", Backend, "Criar a solução", ".", $"dotnet new sln -n {name} -o {BackendFolder}", null, null));
        steps.Add(new("B2", Backend, "Fixar o SDK", BackendFolder, $"dotnet new globaljson --sdk-version {SdkVersion(dotnet.Cycle)} --roll-forward latestFeature", null, null));
        steps.Add(new("B3", Backend, "Criar a API", BackendFolder, $"dotnet new webapi -n {api} -o src/{api} -f {framework}", null, null));
        steps.Add(new("B4", Backend, "Criar o projeto de testes", BackendFolder, $"dotnet new xunit -n {tests} -o tests/{tests} -f {framework}", null, null));
        steps.Add(new("B5", Backend, "Ligar os testes à API", BackendFolder, $"dotnet add tests/{tests} reference src/{api}", null, null));
        steps.Add(new("B6", Backend, "Pôr os projetos na solução", BackendFolder, $"dotnet sln add src/{api} tests/{tests}", null, null));
        steps.Add(new("B7", ScaffoldDocker.Part, "Gravar o Dockerfile do backend", BackendFolder, null, "Dockerfile", ScaffoldDocker.BackendDockerfile(api, dotnet.Cycle)));
        steps.Add(new("B8", ScaffoldDocker.Part, "Gravar o .dockerignore do backend", BackendFolder, null, ".dockerignore", ScaffoldDocker.BackendIgnore));
        verification.Add(new("V1", Backend, "Compilar o backend", BackendFolder, "dotnet build", null, null));
        verification.Add(new("V2", Backend, "Rodar os testes do backend", BackendFolder, "dotnet test", null, null));
    }

    private static void AddFrontend(List<ScaffoldStep> steps, List<ScaffoldStep> verification, FrontendApi api, Dictionary<string, ScaffoldTechnology> byId)
    {
        ScaffoldTechnology node = byId["node"], react = byId["react"], vite = byId["vite"], axios = byId["axios"], zod = byId["zod"], query = byId["tanstack-query"];
        steps.Add(new("F1", Frontend, "Criar o frontend", ".", $"npm create vite@{vite.Cycle} {FrontendFolder} -- --template react-ts", null, null));
        steps.Add(new("F2", Frontend, "Fixar o Node", FrontendFolder, null, ".nvmrc", node.Version + "\n"));
        steps.Add(new("F3", Frontend, "Instalar as dependências", FrontendFolder, "npm install", null, null));
        steps.Add(new("F4", Frontend, "Fixar o React", FrontendFolder, $"npm install --save-exact react@{react.Version} react-dom@{react.Version}", null, null));
        steps.Add(new("F5", Frontend, "Fixar o Vite", FrontendFolder, $"npm install --save-exact --save-dev vite@{vite.Version}", null, null));
        steps.Add(new("F6", ScaffoldFrontend.Part, "Instalar axios, zod e TanStack Query nas versões do plano", FrontendFolder,
            $"npm install --save-exact axios@{axios.Version} zod@{zod.Version} @tanstack/react-query@{query.Version}", null, null));
        steps.Add(new("F7", ScaffoldFrontend.Part, "Gravar a configuração do Vite com o alias @/", FrontendFolder, null, ScaffoldFrontend.ViteConfigFile, ScaffoldFrontend.ViteConfig(api == FrontendApi.Existing)));
        steps.Add(new("F8", ScaffoldFrontend.Part, "Gravar o tsconfig.app.json com o alias @/", FrontendFolder, null, ScaffoldFrontend.TsConfigFile, ScaffoldFrontend.TsConfigApp));
        AddHttpLayer(steps);
        steps.Add(new("F9", ScaffoldDocker.Part, "Gravar o Dockerfile do frontend", FrontendFolder, null, "Dockerfile", ScaffoldDocker.FrontendDockerfile(ScaffoldDocker.NodeMajor(node.Version), api)));
        steps.Add(new("F10", ScaffoldDocker.Part, "Gravar a configuração do nginx do frontend", FrontendFolder, null, "nginx.conf.template", ScaffoldDocker.FrontendNginx(api != FrontendApi.None)));
        steps.Add(new("F11", ScaffoldDocker.Part, "Gravar o .dockerignore do frontend", FrontendFolder, null, ".dockerignore", ScaffoldDocker.FrontendIgnore));
        verification.Add(new("V3", Frontend, "Compilar o frontend", FrontendFolder, "npm run build", null, null));
        verification.Add(new("V4", Frontend, "Rodar o lint do frontend", FrontendFolder, "npm run lint", null, null));
    }

    // Toda chamada HTTP do frontend passa por src/shared/api (http); os dados vêm do TanStack Query e o erro do backend vira DomainError.
    private static void AddHttpLayer(List<ScaffoldStep> steps)
    {
        (string File, string Title, string Content)[] files =
        [
            ("src/shared/api/axios-base.ts", "Gravar o cliente base do axios", ScaffoldFrontend.AxiosBase),
            (ScaffoldFrontend.HttpFile, "Gravar a fachada http", ScaffoldFrontend.Http),
            ("src/shared/api/axios-auth.ts", "Gravar o interceptor de sessão (401 com renovação única)", ScaffoldFrontend.AxiosAuth),
            ("src/shared/api/index.ts", "Gravar o índice da camada de API", ScaffoldFrontend.ApiIndex),
            ("src/shared/auth/auth-request-schema.ts", "Gravar o schema do pedido de renovação", ScaffoldFrontend.AuthRequestSchema),
            ("src/shared/auth/auth-response-schema.ts", "Gravar o schema da sessão", ScaffoldFrontend.AuthResponseSchema),
            ("src/shared/auth/auth-session-api.ts", "Gravar a renovação e o encerramento da sessão", ScaffoldFrontend.AuthSessionApi),
            ("src/shared/auth/index.ts", "Gravar o índice da sessão", ScaffoldFrontend.AuthIndex),
            ("src/shared/schema/domain-error-schema.ts", "Gravar o schema do erro de domínio", ScaffoldFrontend.DomainErrorSchema),
            ("src/shared/utils/parse-api-error.ts", "Gravar a leitura do erro da API", ScaffoldFrontend.ParseApiError),
            ("src/shared/hooks/use-query-api-error.ts", "Gravar o hook do erro do TanStack Query", ScaffoldFrontend.UseQueryApiError),
            (ScaffoldFrontend.QueryClientFile, "Gravar o cliente do TanStack Query", ScaffoldFrontend.QueryClient),
            (ScaffoldFrontend.MainFile, "Gravar o main.tsx com o QueryClientProvider", ScaffoldFrontend.Main),
            (".env.example", "Gravar o .env.example", ScaffoldFrontend.EnvExample),
            ("src/env.d.ts", "Gravar a tipagem de import.meta.env", ScaffoldFrontend.EnvTypes)
        ];
        for (var index = 0; index < files.Length; index++)
            steps.Add(new($"H{index + 1}", ScaffoldFrontend.Part, files[index].Title, FrontendFolder, null, files[index].File, files[index].Content));
    }

    // O registro é do Spock, não do agente: o conteúdo sai pronto e a conferência compara com ele.
    private static string Record(IReadOnlyList<ScaffoldTechnology> technologies, IReadOnlyList<string> notes, DateTimeOffset catalogDate)
    {
        var json = new JsonObject
        {
            ["schemaVersion"] = 1,
            ["generatedBy"] = "Spock Studio",
            ["catalogGeneratedAt"] = Date(catalogDate),
            ["technologies"] = new JsonArray(technologies.Select(technology => (JsonNode)new JsonObject
            {
                ["id"] = technology.Id,
                ["name"] = technology.Name,
                ["cycle"] = technology.Cycle,
                ["version"] = technology.Version,
                ["channel"] = technology.Channel,
                ["eol"] = technology.Eol,
                ["language"] = technology.Language,
                ["reason"] = technology.Reason,
                ["source"] = technology.Source,
                ["checkedAt"] = technology.CheckedAt is { } checkedAt ? Date(checkedAt) : null
            }).ToArray()),
            ["notes"] = new JsonArray(notes.Select(note => (JsonNode)JsonValue.Create(note)!).ToArray())
        };
        return json.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n") + "\n";
    }

    private static string Date(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Backend .NET e frontend React criam; Node como linguagem do frontend (TypeScript) não é outra parte.
    private static string? Part(PlannedStack item) => item.StackId switch
    {
        "dotnet" => Backend,
        "react" => Frontend,
        "node" when !item.Area.Equals("backend", StringComparison.OrdinalIgnoreCase) && NodeIsLanguage().IsMatch(item.Choice) => Frontend,
        _ => null
    };

    private static ScaffoldPlan Unsupported(string name, IReadOnlyList<string> problems) =>
        new(false, problems, [], name, false, false, [], [], [], RecordFile, null);

    // "loja-nova" vira "LojaNova": o nome da solução e dos projetos .NET.
    public static string ProjectName(string folderName)
    {
        var plain = new string(folderName.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var name = string.Concat(Words().Matches(plain).Select(word => char.ToUpperInvariant(word.Value[0]) + word.Value[1..]));
        if (name.Length == 0) return "App";
        return char.IsDigit(name[0]) ? "App" + name : name;
    }

    [GeneratedRegex(@"[A-Za-z0-9]+")]
    private static partial Regex Words();

    [GeneratedRegex(@"^\s*(typescript|javascript)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NodeIsLanguage();
}
