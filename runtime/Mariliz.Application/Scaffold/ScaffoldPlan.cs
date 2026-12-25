using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Design;
using Mariliz.Application.GitIgnore;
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
/// <param name="FrontendDirectory">Onde o frontend nasce: "frontend", ou "." quando ele é o repositório inteiro.</param>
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
    ProjectScope? Scope = null,
    string FrontendDirectory = ScaffoldPlans.FrontendFolder);

// Da arquitetura aprovada em Da ideia ao projeto ao projeto criado. O plano é determinístico: a stack vem do documento
// aprovado, as versões da política de versões (catálogo embutido e data), os comandos são os oficiais de cada ecossistema com a
// versão fixada. Quem executa é o agente da sessão; o motor não roda processo nem acessa a rede.
public static partial class ScaffoldPlans
{
    public const string RecordFile = "spock-versions.json";
    public const string BackendFolder = "backend";
    public const string FrontendFolder = "frontend";
    public const string RootDirectory = ".";
    // O create-vite recusa pasta que não está vazia, e a raiz já tem o .spock: ele cria numa pasta de passagem e o conteúdo sobe.
    private const string ViteStagingFolder = "spock-frontend-tmp";
    private static readonly string[] MonorepoSigns = ["backend", "pom.xml", "go.mod", "build.gradle", "build.gradle.kts"];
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
        scope = WithContractAuth(files, scope, notes);

        var (backend, frontend) = Parts(documents.Stack, scope, problems, notes);
        if (problems.Count > 0) return Unsupported(name, problems);

        var ids = new List<string>();
        if (backend) ids.Add("dotnet");
        if (frontend) ids.AddRange(["node", "react", "vite", "axios", "zod", "tanstack-query", .. ScaffoldFrontend.TestTechnologies]);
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
            notes.Add($"O frontend chama /api no sistema existente ({scope!.ExistingApi!.Location}): em desenvolvimento, defina DEV_API_PROXY no .env; no contêiner, API_UPSTREAM com host:porta. O Spock não inventa o endereço nem os caminhos: o esqueleto não traz tela de exemplo com dados, e as chamadas saem do contrato.");
        var auth = Auth(backend, frontend, scope);
        var directory = frontend ? FrontendDirectoryFor(files, backend, scope, notes) : FrontendFolder;
        if (frontend) AddAuthNote(notes, auth, api);
        var design = frontend ? InterfaceDecision.Read(files) : null;
        var kit = design is { UsesKit: true };
        if (frontend) notes.Add(InterfaceNote(design));
        if (kit && design!.Theme is null)
            notes.Add("Tema: a pessoa ainda não escolheu cores, raio e densidade. O esqueleto usa o padrão do kit num único arquivo (src/shared/ui/theme.ts); peça a escolha em Da ideia ao projeto, etapa Arquitetura.");
        // O formato da interface (menu lateral ou barra superior, uma rota por destino) vira a casca do esqueleto quando o kit é o design system.
        var layout = kit ? ShellLayout(files) : null;
        if (frontend && InterfaceLayouts.Resolve(files) is { } resolved && (resolved.Stored || resolved.Layout.Signals.Resources > 0)) notes.Add(LayoutNote(resolved, layout is not null));
        // O .gitignore vem antes de qualquer arquivo gerado: o primeiro commit já nasce sem bin, obj, node_modules, dist nem .env.
        AddGitIgnore(steps, notes, files, backend, frontend);
        if (backend) AddBackend(steps, verification, name, byId["dotnet"]);
        // O contrato diz o que toda tela de dados vai precisar: o identificador que as leituras exigem e os códigos que viram rótulo.
        var contract = layout is null ? null : InterfaceSignalReader.FindContract(files);
        var required = OpenApiSurface.RequiredContext(contract);
        var context = required is null ? null : new ScaffoldContextParameter(required.Parameter, ScaffoldContext.Label(required.Parameter), required.Resources);
        var codes = OpenApiSurface.Codes(contract);
        if (context is not null)
            notes.Add($"Contexto: as leituras do contrato exigem {context.Parameter} e nenhuma rota lista os valores. O esqueleto traz o pedido do identificador, a troca no cabeçalho e a guarda (src/shared/context); as chamadas o levam com getContextId().");
        if (codes.Count > 0)
            notes.Add($"Códigos do contrato: {codes.Count} valor(es) de enum em src/shared/labels/code-labels.ts, sem rótulo. Preencha o nome em português de cada um antes de mostrá-lo na tela.");
        if (frontend) AddFrontend(steps, verification, api, auth, directory, folderName, ProductName(files, folderName), byId, kit, design?.Theme, layout, context, codes);
        steps.Add(new("D1", ScaffoldDocker.Part, "Gravar o docker-compose.yml que sobe o projeto", ".", null, ScaffoldDocker.ComposeFile, ScaffoldDocker.Compose(backend, frontend, api, directory)));
        verification.Add(new("V6", ScaffoldDocker.Part, "Construir as imagens (só se o Docker estiver instalado)", ".", "docker compose build", null, null));
        var record = Record(technologies, notes, catalog.GeneratedAt);
        steps.Add(new("R1", "registro", "Gravar o registro das versões", ".", null, RecordFile, record));
        return new(true, [], notes, name, backend, frontend, technologies, steps, verification, RecordFile, record, scope, directory);
    }

    /// <summary>Como o frontend se autentica: o backend criado traz sessão por cookie; com um sistema existente, vale o contrato declarado.</summary>
    internal static FrontendAuth Auth(bool backend, bool frontend, ProjectScope? scope)
    {
        if (backend) return new(FrontendAuthKind.Session);
        if (!frontend || scope?.ExistingApi is not { } existing) return new(FrontendAuthKind.Anonymous);
        return existing.Auth switch
        {
            { Kind: ApiAuthKinds.ApiKeyHeader } auth => new(FrontendAuthKind.ApiKeyHeader, auth.Header),
            { Kind: ApiAuthKinds.SessionCookie } => new(FrontendAuthKind.Session),
            { Kind: ApiAuthKinds.None } => new(FrontendAuthKind.Anonymous),
            _ => new(FrontendAuthKind.Undeclared)
        };
    }

    internal static FrontendAuth Auth(ScaffoldPlan plan) => Auth(plan.Backend, plan.Frontend, plan.Scope);

    private static string InterfaceNote(InterfaceDecision? design) => design switch
    {
        { UsesKit: true } => $"Interface: a decisão do projeto é o {DesignSystemChoices.KitPackage}. O esqueleto traz o kit, o Provider com o tema, a fonte Lato, o roteador ligado ao tema, o formulário com validação e uma tela com o teste de acessibilidade. As versões do kit e das peers são fixadas pelo Spock (o catálogo de lançamentos ainda não as traz).",
        { Choice: DesignSystemChoices.Other } => $"Interface: a decisão do projeto é outra identidade ({design.Identity}). O esqueleto não traz o kit: siga essa identidade e mantenha um teste de acessibilidade por tela.",
        { Choice: DesignSystemChoices.None } => "Interface: a decisão do projeto é não usar design system. O esqueleto não traz biblioteca de componentes: use HTML semântico e mantenha um teste de acessibilidade por tela.",
        _ => "Interface: o projeto não tem a decisão de design system (.spock/arquitetura/interface.json), então o esqueleto sai sem biblioteca de componentes. Decida em Da ideia ao projeto antes de criar telas."
    };

    private static void AddAuthNote(List<string> notes, FrontendAuth auth, FrontendApi api)
    {
        switch (auth.Kind)
        {
            case FrontendAuthKind.ApiKeyHeader:
                notes.Add($"Autenticação: o contrato do sistema existente usa chave no cabeçalho {auth.Header}. O frontend leva a chave nesse cabeçalho (src/shared/auth guarda a chave só na memória da página) e não tem renovação de sessão.");
                break;
            case FrontendAuthKind.Undeclared:
                notes.Add("Autenticação: o escopo não diz como o sistema existente autentica (existingApi.auth), então o esqueleto não traz renovação de sessão nem interceptor de 401. Confira o contrato (securitySchemes do OpenAPI) e, se a API exigir autenticação, declare auth no escopo para o plano gerar a camada certa.");
                break;
            case FrontendAuthKind.Anonymous when api == FrontendApi.Existing:
                notes.Add("Autenticação: o escopo diz que o sistema existente não autentica, então o esqueleto não traz interceptor nem renovação de sessão.");
                break;
        }
    }

    // Só o frontend num repositório só deste projeto: o app é o repositório e nasce na raiz. Monorepo, ou um repositório que já
    // tem outro projeto, mantém a subpasta. Com o backend criado junto, as duas partes ficam em pastas irmãs.
    private static string FrontendDirectoryFor(IProjectFiles files, bool backend, ProjectScope? scope, List<string> notes)
    {
        if (backend || scope is not { CreatesFrontend: true, CreatesBackend: false }) return FrontendFolder;
        var layout = scope.Repository?.Layout;
        if (layout == RepositoryLayouts.Monorepo)
        {
            notes.Add($"O frontend fica em {FrontendFolder}/ porque o escopo diz que o repositório é um monorepo.");
            return FrontendFolder;
        }
        var dedicated = layout == RepositoryLayouts.Dedicated
                        || scope.Repository is { Where: RepositoryPlaces.ExistingRemote or RepositoryPlaces.NewRemote } && layout is null;
        if (!dedicated) return FrontendFolder;
        if (layout is null && HasOtherProject(files))
        {
            notes.Add($"O frontend fica em {FrontendFolder}/ porque a raiz já tem outro projeto. Se o repositório é só deste frontend, declare repository.layout como dedicated no escopo para ele nascer na raiz.");
            return FrontendFolder;
        }
        notes.Add("O frontend nasce na raiz do repositório: o escopo é só o frontend e o repositório é só deste projeto. Num monorepo, declare repository.layout como monorepo no escopo para ele ficar em frontend/.");
        return RootDirectory;
    }

    private static bool HasOtherProject(IProjectFiles files) =>
        MonorepoSigns.Any(sign => files.DirectoryExists(sign) || files.FileExists(sign))
        || files.EnumerateFiles("", 0).Any(path => path.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase));

    /// <summary>Caminho de um arquivo do frontend a partir da raiz do projeto.</summary>
    public static string InFrontend(string directory, string path) => directory == RootDirectory ? path : $"{directory}/{path}";

    // O nome do pacote npm: "Loja Nova" vira "loja-nova"; um nome que não serve fica com "frontend".
    private static string PackageName(string folderName)
    {
        var plain = new string(folderName.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var name = string.Join('-', Words().Matches(plain.ToLowerInvariant()).Select(word => word.Value));
        return name.Length == 0 || name.Length > 214 ? FrontendFolder : name;
    }

    // O escopo sem auth não quer dizer API sem autenticação: o contrato versionado no repositório já diz como ela autentica.
    private static ProjectScope? WithContractAuth(IProjectFiles files, ProjectScope? scope, List<string> notes)
    {
        if (scope is not { CreatesFrontend: true, CreatesBackend: false, ExistingApi: { Auth: null } api }) return scope;
        if (InterfaceSignalReader.FindContract(files) is not { } contract || OpenApiSurface.ApiKeyHeader(contract) is not { } header) return scope;
        notes.Add($"Autenticação: o escopo não declarava existingApi.auth e o contrato do repositório declara chave no cabeçalho {header}; o plano segue o contrato.");
        return scope with { ExistingApi = api with { Auth = new(ApiAuthKinds.ApiKeyHeader, header) } };
    }

    // O título da especificação é o nome que a pessoa deu ao produto; sem ele, o nome da pasta.
    private static string ProductName(IProjectFiles files, string folderName)
    {
        var title = files.ReadText(IdeaDocuments.SpecificationFile(files.Naming()))?
            .Split('\n').FirstOrDefault(line => line.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim();
        return string.IsNullOrEmpty(title) || title.Length > 80 ? folderName : title;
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

    public const string GitIgnorePart = ".gitignore";

    // Um arquivo só, na raiz, que vale para backend/ e frontend/: o padrão sem barra casa em qualquer pasta. Se a raiz já tem .gitignore,
    // o conteúdo do passo é o arquivo dela com o bloco do Spock no fim (o que ela escreveu fica), e o agente o grava inteiro.
    private static void AddGitIgnore(List<ScaffoldStep> steps, List<string> notes, IProjectFiles files, bool backend, bool frontend)
    {
        string[] stacks = [.. backend ? [GitIgnoreCatalog.DotNet] : (string[])[], .. frontend ? [GitIgnoreCatalog.Node] : (string[])[]];
        var proposal = GitIgnorePlanner.Propose(files, stacks);
        if (proposal.Text is null)
        {
            if (proposal.State == GitIgnoreStates.Blocked) notes.Add($".gitignore: {proposal.Message}");
            return;
        }
        steps.Add(new("G1", GitIgnorePart, proposal.State == GitIgnoreStates.Create ? "Gravar o .gitignore da raiz" : "Complementar o .gitignore da raiz (o que já está nele fica)",
            ".", null, GitIgnorePlanner.Path, proposal.Text.TrimStart('\uFEFF')));
    }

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

    private static void AddFrontend(List<ScaffoldStep> steps, List<ScaffoldStep> verification, FrontendApi api, FrontendAuth auth, string directory,
        string folderName, string productName, Dictionary<string, ScaffoldTechnology> byId, bool kit, InterfaceTheme? theme, InterfaceLayout? layout,
        ScaffoldContextParameter? context, IReadOnlyList<string> codes)
    {
        ScaffoldTechnology node = byId["node"], react = byId["react"], vite = byId["vite"], axios = byId["axios"], zod = byId["zod"], query = byId["tanstack-query"];
        var root = directory == RootDirectory;
        if (root)
        {
            steps.Add(new("F1", Frontend, "Criar o frontend numa pasta de passagem", ".", $"npm create vite@{vite.Cycle} {ViteStagingFolder} -- --template react-ts", null, null));
            steps.Add(new("F1b", Frontend, "Subir o conteúdo para a raiz (arquivos que a raiz já tem, como README e .gitignore, ficam como estão)", ".",
                $"node -e \"const fs=require('fs');for(const f of fs.readdirSync('{ViteStagingFolder}')){{if(!fs.existsSync(f))fs.cpSync('{ViteStagingFolder}/'+f,f,{{recursive:true}})}}fs.rmSync('{ViteStagingFolder}',{{recursive:true,force:true}})\"", null, null));
            steps.Add(new("F1c", Frontend, "Dar ao pacote o nome do repositório", ".", $"npm pkg set name={PackageName(folderName)}", null, null));
        }
        else steps.Add(new("F1", Frontend, "Criar o frontend", ".", $"npm create vite@{vite.Cycle} {FrontendFolder} -- --template react-ts", null, null));
        steps.Add(new("F2", Frontend, "Fixar o Node", directory, null, ".nvmrc", node.Version + "\n"));
        steps.Add(new("F3", Frontend, "Instalar as dependências", directory, "npm install", null, null));
        steps.Add(new("F4", Frontend, "Fixar o React", directory, $"npm install --save-exact react@{react.Version} react-dom@{react.Version}", null, null));
        steps.Add(new("F5", Frontend, "Fixar o Vite", directory, $"npm install --save-exact --save-dev vite@{vite.Version}", null, null));
        steps.Add(new("F6", ScaffoldFrontend.Part, "Instalar axios, zod e TanStack Query nas versões do plano", directory,
            $"npm install --save-exact axios@{axios.Version} zod@{zod.Version} @tanstack/react-query@{query.Version}", null, null));
        steps.Add(new("F7", ScaffoldFrontend.Part, "Gravar a configuração do Vite com o alias @/ e o ambiente de testes", directory, null, ScaffoldFrontend.ViteConfigFile, ScaffoldFrontend.ViteConfig(api == FrontendApi.Existing)));
        steps.Add(new("F8", ScaffoldFrontend.Part, "Gravar o tsconfig.app.json com o alias @/", directory, null, ScaffoldFrontend.TsConfigFile, ScaffoldFrontend.TsConfigApp));
        AddHttpLayer(steps, auth, directory, kit);
        AddTests(steps, auth, directory, byId, structure: layout is null || ScaffoldStructure.Of(layout).UsesFeatureFolders);
        if (kit) AddKit(steps, directory, layout, theme, new(productName, auth.Kind == FrontendAuthKind.ApiKeyHeader, api == FrontendApi.Existing, context, codes));
        else
        {
            steps.Add(new("A1", Frontend, "Remover a tela de exemplo do template do Vite", directory, ScaffoldFrontend.RemoveTemplateApp, null, null));
            steps.Add(new("A2", Frontend, "Gravar o App na pasta da casca (src/app)", directory, null, ScaffoldKit.AppFile, ScaffoldFrontend.PlainApp));
        }
        // O index.html do template nasce em inglês e com o nome da pasta de passagem na aba.
        steps.Add(new("F8b", ScaffoldFrontend.Part, "Gravar o index.html em português, com o nome do produto na aba", directory, null, ScaffoldFrontend.IndexHtmlFile, ScaffoldFrontend.IndexHtml(productName)));
        steps.Add(new("F9", ScaffoldDocker.Part, "Gravar o Dockerfile do frontend", directory, null, "Dockerfile", ScaffoldDocker.FrontendDockerfile(ScaffoldDocker.NodeMajor(node.Version), api)));
        steps.Add(new("F10", ScaffoldDocker.Part, "Gravar a configuração do nginx do frontend", directory, null, "nginx.conf.template", ScaffoldDocker.FrontendNginx(api != FrontendApi.None)));
        steps.Add(new("F11", ScaffoldDocker.Part, "Gravar o .dockerignore do frontend", directory, null, ".dockerignore", ScaffoldDocker.FrontendIgnore(directory)));
        verification.Add(new("V3", Frontend, "Compilar o frontend", directory, "npm run build", null, null));
        verification.Add(new("V4", Frontend, "Rodar o lint do frontend", directory, "npm run lint", null, null));
        verification.Add(new("V5", ScaffoldFrontend.TestPart, "Rodar os testes do frontend", directory, "npm run test", null, null));
        if (kit) verification.Add(new("V6", ScaffoldKit.Part, "Conferir as telas num navegador, em largura de celular, intermediária e de computador", directory, $"npm run {ScaffoldVisual.Script}", null, null));
    }

    // O template do Vite não traz teste algum: Vitest com jsdom e Testing Library, versões exatas, o script test e dois testes
    // que provam o ambiente (a leitura do erro da API e um componente com o TanStack Query). Com chave em cabeçalho, a camada
    // de autenticação também sai testada.
    private static void AddTests(List<ScaffoldStep> steps, FrontendAuth auth, string directory, Dictionary<string, ScaffoldTechnology> byId, bool structure)
    {
        var packages = ScaffoldFrontend.TestPackages.Select(package => $"{package.Package}@{byId[package.Id].Version}");
        steps.Add(new("T1", ScaffoldFrontend.TestPart, "Instalar o Vitest, o jsdom e o Testing Library nas versões do plano", directory,
            $"npm install --save-exact --save-dev {string.Join(' ', packages)}", null, null));
        steps.Add(new("T2", ScaffoldFrontend.TestPart, "Criar o script test (roda uma vez, sem ficar observando)", directory, $"npm pkg set scripts.test=\"{ScaffoldFrontend.TestScript}\"", null, null));
        steps.Add(new("T3", ScaffoldFrontend.TestPart, "Gravar o setup dos testes", directory, null, ScaffoldFrontend.TestSetupFile, ScaffoldFrontend.TestSetup));
        steps.Add(new("T4", ScaffoldFrontend.TestPart, "Gravar o teste da leitura do erro da API", directory, null, ScaffoldFrontend.ParseApiErrorTestFile, ScaffoldFrontend.ParseApiErrorTest));
        steps.Add(new("T5", ScaffoldFrontend.TestPart, "Gravar o teste do ambiente (componente com TanStack Query)", directory, null, ScaffoldFrontend.EnvironmentTestFile, ScaffoldFrontend.EnvironmentTest));
        if (auth.Kind == FrontendAuthKind.ApiKeyHeader)
            steps.Add(new("T6", ScaffoldFrontend.TestPart, "Gravar o teste do cabeçalho da chave", directory, null, ScaffoldFrontend.ApiKeyTestFile, ScaffoldFrontend.ApiKeyTest));
        // O teste de arquitetura confere a estrutura de pastas decidida (features, service e shared); o agente o mantém verde.
        if (structure)
            steps.Add(new("S1", ScaffoldFrontend.TestPart, "Gravar o teste de arquitetura: features sem importação cruzada, service puro, shared com barrel e testes no lugar", directory, null, ScaffoldStructure.ArchitectureTestFile, ScaffoldStructure.ArchitectureTest));
    }

    // O design system do projeto é o kit: bibliotecas em versão exata, tema, roteador ligado ao tema, tela de partida e o teste que a prova.
    // Com a análise do formato da interface, o App ganha a casca decidida (menu lateral ou barra superior), uma rota por destino e os testes de navegação.
    private static void AddKit(List<ScaffoldStep> steps, string directory, InterfaceLayout? layout, InterfaceTheme? theme, ScaffoldShell shell)
    {
        steps.Add(new("K1", ScaffoldKit.Part, "Instalar o @mariliz/ui-kit e as peers que ele pede, nas versões do plano", directory, ScaffoldKit.Install(ScaffoldKit.Runtime), null, null));
        steps.Add(new("K2", ScaffoldKit.Part, "Instalar o roteador, o resolvedor do formulário e a fonte Lato", directory, ScaffoldKit.Install(ScaffoldKit.Support), null, null));
        steps.Add(new("K3", ScaffoldKit.Part, "Instalar o axe-core, o user-event e o driver da conferência visual", directory, ScaffoldKit.Install(ScaffoldKit.Testing, dev: true), null, null));
        steps.Add(new("K4", ScaffoldKit.Part, "Remover os estilos e a tela de exemplo do template do Vite", directory, ScaffoldKit.RemoveTemplateStyles, null, null));
        IReadOnlyList<(string File, string Title, string Content)> files = layout is not null
            ? ScaffoldLayout.Files(layout, theme, shell)
            :
            [
                (ScaffoldKit.LinkBehaviorFile, "Gravar a ligação do href do kit ao roteador", ScaffoldKit.LinkBehavior),
                (ScaffoldKit.ThemeFile, "Gravar o tema escolhido no desenho, com o roteador ligado", ScaffoldKit.Theme(theme)),
                (ScaffoldKit.AppProviderFile, "Gravar o Provider do app, com o tema claro e o escuro", ScaffoldKit.AppProvider),
                (ScaffoldKit.PageModelFile, "Gravar o modelo de página: largura, cabeçalho, linha de controles e seção", ScaffoldKit.PageModel),
                (ScaffoldKit.ColumnsFile, "Gravar as colunas de tabela por tipo de dado", ScaffoldKit.Columns),
                (ScaffoldKit.ThemeTestFile, "Gravar o teste do tema: contraste nos dois modos e cor numa única fonte", ScaffoldKit.ThemeTest),
                (ScaffoldKit.AppFile, "Gravar o App com as rotas", shell.KeyGate ? ScaffoldKit.AppBehindKey(features: true) : ScaffoldKit.App),
                (ScaffoldAccess.ProductFile, "Gravar o nome do produto", ScaffoldAccess.Product(shell.ProductName)),
                .. shell.KeyGate ? ScaffoldAccess.Files(features: true) : [],
                (ScaffoldKit.HomeFile, "Gravar a tela de partida com o kit", ScaffoldKit.Home),
                (ScaffoldKit.AxeFile, "Gravar o auxiliar de acessibilidade dos testes", ScaffoldKit.Axe),
                (ScaffoldKit.HomeTestFile, "Gravar o teste da tela de partida, com acessibilidade", ScaffoldKit.HomeTest),
                .. ScaffoldExperience.Files,
                .. ScaffoldVisual.Files(null, shell.KeyGate)
            ];
        for (var index = 0; index < files.Count; index++)
            steps.Add(new($"K{index + 5}", ScaffoldKit.Part, files[index].Title, directory, null, files[index].File, files[index].Content));
        steps.Add(new($"K{files.Count + 5}", ScaffoldKit.Part, "Criar o script check:visual (conferência das telas no navegador)", directory, $"npm pkg set scripts.{ScaffoldVisual.Script}=\"{ScaffoldVisual.Command}\"", null, null));
    }

    // Só a análise gravada com o desenho, ou a que o Spock calcula de um desenho que já traz recursos, vira casca: sem sinais, o esqueleto é o de sempre.
    private static InterfaceLayout? ShellLayout(IProjectFiles files)
    {
        var resolved = InterfaceLayouts.Resolve(files);
        return resolved.Stored || resolved.Layout.Signals.Resources > 0 ? resolved.Layout : null;
    }

    private static string LayoutNote(ResolvedLayout resolved, bool shell)
    {
        var layout = resolved.Layout;
        var text = $"Formato da interface: {InterfaceKinds.Label(layout.Kind)}, {NavigationKinds.Label(layout.Navigation.Kind).ToLowerInvariant()}, {layout.Resources.Count} recurso(s)" +
                   (layout.Questions.Count > 0 ? $", {layout.Questions.Count} pergunta(s) em aberto para a pessoa (veja interface.json)" : "") + ". ";
        return text + (shell
            ? "O esqueleto traz a casca decidida (layout com a navegação, uma rota por destino com a tela de partida e os testes de navegação e de acessibilidade). Cada tela segue o padrão do recurso no desenho."
            : "O esqueleto não traz a casca (só com o @mariliz/ui-kit como design system): monte a navegação e as telas seguindo esse formato.");
    }

    // Toda chamada HTTP do frontend passa por src/shared/api (http); os dados vêm do TanStack Query e o erro do backend vira DomainError.
    // A autenticação segue o contrato: sessão por cookie com renovação, chave em cabeçalho, ou nenhuma (sem interceptor).
    private static void AddHttpLayer(List<ScaffoldStep> steps, FrontendAuth auth, string directory, bool kit)
    {
        var files = new List<(string File, string Title, string Content)>
        {
            ("src/shared/api/axios-base.ts", "Gravar o cliente base do axios", ScaffoldFrontend.AxiosBase(auth)),
            (ScaffoldFrontend.HttpFile, "Gravar a fachada http", ScaffoldFrontend.Http(auth))
        };
        switch (auth.Kind)
        {
            case FrontendAuthKind.Session:
                files.Add(("src/shared/api/axios-auth.ts", "Gravar o interceptor de sessão (401 com renovação única)", ScaffoldFrontend.AxiosAuth(auth)));
                files.Add(("src/shared/api/index.ts", "Gravar o índice da camada de API", ScaffoldFrontend.ApiIndex(auth)));
                files.Add(("src/shared/auth/auth-request-schema.ts", "Gravar o schema do pedido de renovação", ScaffoldFrontend.AuthRequestSchema));
                files.Add(("src/shared/auth/auth-response-schema.ts", "Gravar o schema da sessão", ScaffoldFrontend.AuthResponseSchema));
                files.Add(("src/shared/auth/auth-session-api.ts", "Gravar a renovação e o encerramento da sessão", ScaffoldFrontend.AuthSessionApi));
                files.Add(("src/shared/auth/index.ts", "Gravar o índice da sessão", ScaffoldFrontend.AuthIndex));
                break;
            case FrontendAuthKind.ApiKeyHeader:
                files.Add(("src/shared/api/axios-auth.ts", $"Gravar o interceptor da chave no cabeçalho {auth.Header} (sem renovação)", ScaffoldFrontend.AxiosAuth(auth)));
                files.Add(("src/shared/api/index.ts", "Gravar o índice da camada de API", ScaffoldFrontend.ApiIndex(auth)));
                files.Add(("src/shared/auth/api-key-store.ts", "Gravar a guarda da chave, só na memória", ScaffoldFrontend.ApiKeyStore));
                files.Add(("src/shared/auth/index.ts", "Gravar o índice da autenticação", ScaffoldFrontend.ApiKeyAuthIndex));
                break;
            default:
                files.Add(("src/shared/api/index.ts", "Gravar o índice da camada de API", ScaffoldFrontend.ApiIndex(auth)));
                break;
        }
        if (auth.HasInterceptor)
        {
            files.Add((ScaffoldFrontend.SessionCacheFile, "Gravar a limpeza dos dados guardados quando a sessão acaba", ScaffoldFrontend.SessionCache));
            files.Add((ScaffoldFrontend.SessionCacheTestFile, "Gravar o teste da limpeza dos dados da sessão", ScaffoldFrontend.SessionCacheTest));
        }
        files.AddRange(
        [
            ("src/shared/schema/domain-error-schema.ts", "Gravar o schema do erro de domínio", ScaffoldFrontend.DomainErrorSchema),
            ("src/shared/utils/parse-api-error.ts", "Gravar a leitura do erro da API", ScaffoldFrontend.ParseApiError),
            (ScaffoldScreens.FieldErrorsFile, "Gravar a leitura dos erros do servidor por campo", ScaffoldScreens.FieldErrors),
            ("src/shared/hooks/use-query-api-error.ts", "Gravar o hook do erro do TanStack Query", ScaffoldFrontend.UseQueryApiError),
            (ScaffoldFrontend.QueryClientFile, "Gravar o cliente do TanStack Query", ScaffoldFrontend.QueryClient),
            (ScaffoldFrontend.MainFile, kit ? "Gravar o main.tsx com o Provider do kit, a fonte Lato, o QueryClientProvider e o roteador" : "Gravar o main.tsx com o QueryClientProvider", kit ? ScaffoldKit.Main : ScaffoldFrontend.Main),
            (".env.example", "Gravar o .env.example", ScaffoldFrontend.EnvExample),
            ("src/env.d.ts", "Gravar a tipagem de import.meta.env", ScaffoldFrontend.EnvTypes),
            // Os barrels das pastas de shared: quem usa importa da pasta, nunca do arquivo interno.
            .. ScaffoldStructure.SharedBarrels
        ]);
        for (var index = 0; index < files.Count; index++)
            steps.Add(new($"H{index + 1}", ScaffoldFrontend.Part, files[index].Title, directory, null, files[index].File, files[index].Content));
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

    /// <summary>
    /// O que a stack manda criar, e em <paramref name="problems"/> o que o Spock não sabe criar. O plano e a conferência do desenho
    /// perguntam aqui: o desenho não pode passar com o que o plano vai recusar.
    /// </summary>
    internal static (bool Backend, bool Frontend) Parts(IReadOnlyList<PlannedStack> stack, ProjectScope? scope, List<string> problems, List<string> notes)
    {
        var backend = false;
        var frontend = false;
        foreach (var item in stack)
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
        return (backend, frontend);
    }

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
