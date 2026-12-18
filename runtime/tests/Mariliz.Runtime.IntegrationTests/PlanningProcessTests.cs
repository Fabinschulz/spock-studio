using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Mariliz.Runtime.IntegrationTests;

// O planejamento de várias tarefas (planning.*) com o processo real do motor: NDJSON no stdin/stdout, pasta de dados em disco e um repositório
// git de verdade. O formato das respostas, a validação dos parâmetros e as regras de versão e hash estão provados em memória (PlanningContractTests,
// PlanningServiceTests e as fixtures de ouro); aqui entra o que só o processo prova: os cinco métodos ligados no Program.cs e anunciados no hello
// com o prazo certo, o papel de cada um no canal real (a pessoa decide, o agente só lê), o código de erro que chega ao cliente, o plano em disco só
// dentro da pasta de dados e o stdout limpo de qualquer coisa que não seja protocolo.
// Sem modelo e sem tracker: o planejamento é determinístico, então nenhuma parte dele precisa de provedor real.
public sealed class PlanningProcessTests : IAsyncLifetime
{
    private const string Criteria = "Descrição suficiente para o planejamento.\n\nCritérios de aceite:\n- a nota sai com o total certo\n- o total é conferido";

    private readonly List<EngineClient> _engines = [];
    private readonly List<string> _folders = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var engine in _engines) await engine.DisposeAsync();
        foreach (var folder in _folders) Delete(folder);
    }

    private static void Delete(string folder)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    // Os objetos do git são somente leitura no Windows.
                    foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) File.SetAttributes(file, FileAttributes.Normal);
                    Directory.Delete(folder, recursive: true);
                }
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    private string NewFolder(string prefix)
    {
        var folder = Directory.CreateTempSubdirectory(prefix).FullName;
        _folders.Add(folder);
        return folder;
    }

    private static void Git(string root, params string[] arguments)
    {
        var psi = new ProcessStartInfo("git") { WorkingDirectory = root, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in new[] { "-c", "user.name=teste", "-c", "user.email=teste@example.test", "-c", "commit.gpgsign=false" }.Concat(arguments)) psi.ArgumentList.Add(argument);
        using var process = Process.Start(psi)!;
        process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} falhou: {error}");
    }

    private static void Write(string root, string relative, string content)
    {
        var full = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content, new UTF8Encoding(false));
    }

    // Um repositório com os dois arquivos que as tarefas do cenário citam: é a partir deles que o planejamento acha sobreposição.
    private string NewRepository()
    {
        var root = NewFolder("spock-planejamento-projeto-");
        Git(root, "init", "-q", "-b", "main");
        Write(root, "src/Billing/Invoice.cs", "class Invoice {}\n");
        Write(root, "web/Checkout/Cart.tsx", "export const Cart = 1;\n");
        Git(root, "add", "-A");
        Git(root, "commit", "-q", "-m", "inicio");
        return root;
    }

    private async Task<(EngineClient Engine, string ProjectId, string Data)> StartAsync(string project)
    {
        var data = NewFolder("spock-planejamento-dados-");
        var engine = EngineClient.Start(data);
        _engines.Add(engine);
        await engine.HelloAsync();
        return (engine, await engine.AuthorizeAsync(project), data);
    }

    // Nomes e conteúdo de tudo, menos o .git (o git reescreve o índice ao ler o estado): se o planejamento tocar num arquivo do projeto, muda.
    private static string Fingerprint(string root) => string.Concat(Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .Where(file => !Path.GetRelativePath(root, file).StartsWith(".git" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        .Order(StringComparer.Ordinal)
        .Select(file => $"{Path.GetRelativePath(root, file)}={Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))}\n"));

    // Os arquivos de plano em disco, relativos à pasta de dados.
    private static List<string> PlanFiles(string data, string projectId)
    {
        var folder = Path.Combine(data, "projects", projectId, "planning");
        return Directory.Exists(folder)
            ? [.. Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(data, file)).Order(StringComparer.Ordinal)]
            : [];
    }

    private static JsonObject Item(string key, string text = Criteria, JsonArray? links = null) => new()
    {
        ["key"] = key, ["title"] = $"Tarefa {key}", ["type"] = "Task", ["priority"] = "Medium", ["status"] = "To Do",
        ["statusCategory"] = "todo", ["text"] = text, ["links"] = links ?? []
    };

    private static JsonObject Link(string type, string direction, string key) => new() { ["type"] = type, ["direction"] = direction, ["key"] = key };

    private static JsonObject Selection(string projectId) => new()
    {
        ["projectId"] = projectId,
        ["items"] = new JsonArray(
            Item("ABC-1", Criteria + "\nMexe em src/Billing/Invoice.cs.", [Link("blocks", "outward", "ABC-3")]),
            Item("ABC-2", Criteria + "\nMexe em web/Checkout/Cart.tsx."),
            Item("ABC-3", links: [Link("blocks", "inward", "ABC-1")]),
            Item("ABC-4", "curto"),
            Item("ABC-5", Criteria + "\nTambém em web/Checkout/Cart.tsx.")),
        ["options"] = new JsonObject { ["maxParallel"] = 2 }
    };

    private static JsonObject Ids(string projectId, string planId, int? version = null, string? hash = null)
    {
        var parameters = new JsonObject { ["projectId"] = projectId, ["planId"] = planId };
        if (version is not null) parameters["version"] = version;
        if (hash is not null) parameters["contentHash"] = hash;
        return parameters;
    }

    private static string Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>() ?? $"(sem erro: {response.ToJsonString()})";

    private static List<string> Statuses(JsonObject versions) => [.. versions["versions"]!.AsArray().Select(node => node!["status"]!.GetValue<string>())];

    [Fact]
    public async Task Hello_anuncia_os_cinco_metodos_e_so_a_analise_e_o_ajuste_tem_prazo_proprio()
    {
        var engine = EngineClient.Start(NewFolder("spock-planejamento-dados-"));
        _engines.Add(engine);

        var hello = await engine.HelloAsync();
        await engine.ShutdownAsync();

        var capabilities = hello["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        foreach (var method in new[] { "planning.analyze", "planning.adjust", "planning.get", "planning.versions", "planning.approve" }) Assert.Contains(method, capabilities);
        // Analisar e ajustar leem o projeto e o índice: o prazo é o do motor (5 min), não os 120 s padrão do host.
        Assert.Equal(300, hello["deadlines"]!["planning.analyze"]!.GetValue<int>());
        Assert.Equal(300, hello["deadlines"]!["planning.adjust"]!.GetValue<int>());
        // Ler, listar e aprovar são rápidos: ficam no prazo padrão.
        foreach (var method in new[] { "planning.get", "planning.versions", "planning.approve" }) Assert.Null(hello["deadlines"]![method]);
    }

    [Fact]
    public async Task O_fluxo_analisar_ajustar_e_aprovar_funciona_pelo_canal_da_pessoa_e_so_grava_na_pasta_de_dados()
    {
        var root = NewRepository();
        var (engine, projectId, data) = await StartAsync(root);
        var before = Fingerprint(root);

        var analyzed = await engine.ResultAsync("planning.analyze", Selection(projectId));
        var plan = analyzed["plan"]!.AsObject();
        var planId = plan["planId"]!.GetValue<string>();
        Assert.True(analyzed["created"]!.GetValue<bool>());
        Assert.Equal("planning.plan.v1", plan["contract"]!.GetValue<string>());
        Assert.Equal(1, plan["version"]!.GetValue<int>());
        Assert.Equal("proposed", plan["status"]!.GetValue<string>());
        // As classificações saem do repositório de verdade: ABC-2 e ABC-5 citam o mesmo arquivo, ABC-4 não tem critérios.
        var items = plan["content"]!["items"]!.AsArray().ToDictionary(node => node!["key"]!.GetValue<string>(), node => node!["classification"]!.GetValue<string>());
        Assert.Equal("blocked", items["ABC-4"]);
        Assert.Equal("dependent", items["ABC-3"]);
        Assert.Equal("conflicting", items["ABC-2"]);
        Assert.Equal("independent", items["ABC-1"]);

        // O mesmo pedido de novo devolve o mesmo plano: o disco decide, não a memória do processo.
        var again = await engine.ResultAsync("planning.analyze", Selection(projectId));
        Assert.False(again["created"]!.GetValue<bool>());
        Assert.Equal(planId, again["plan"]!["planId"]!.GetValue<string>());

        var adjusted = await engine.ResultAsync("planning.adjust", new JsonObject { ["projectId"] = projectId, ["planId"] = planId, ["baseVersion"] = 1, ["remove"] = new JsonArray("ABC-4") });
        Assert.Equal(2, adjusted["plan"]!["version"]!.GetValue<int>());
        Assert.Equal(1, adjusted["plan"]!["parentVersion"]!.GetValue<int>());
        Assert.Equal(["superseded", "proposed"], Statuses(await engine.ResultAsync("planning.versions", Ids(projectId, planId))));

        // A versão 1 foi superada: aprová-la com o hash dela é recusado com o código do domínio, não com erro genérico.
        var stale = await engine.CallAsync("planning.approve", Ids(projectId, planId, 1, plan["contentHash"]!.GetValue<string>()));
        Assert.Equal("PLAN_SUPERSEDED", Code(stale));
        Assert.Equal("proposed", (await engine.ResultAsync("planning.get", Ids(projectId, planId)))["plan"]!["status"]!.GetValue<string>());

        var approved = await engine.ResultAsync("planning.approve", Ids(projectId, planId, 2, adjusted["plan"]!["contentHash"]!.GetValue<string>()));
        Assert.Equal("approved", approved["plan"]!["status"]!.GetValue<string>());
        Assert.Equal(["superseded", "approved"], Statuses(await engine.ResultAsync("planning.versions", Ids(projectId, planId))));

        // Só duas versões em disco, ambas na pasta de dados do projeto; o repositório do projeto não foi tocado.
        Assert.Equal(
            [Path.Combine("projects", projectId, "planning", planId, "v0001.json"), Path.Combine("projects", projectId, "planning", planId, "v0002.json")],
            PlanFiles(data, projectId).Where(file => file.EndsWith(".json", StringComparison.Ordinal)).ToList());
        Assert.Equal(before, Fingerprint(root));
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task Aprovar_o_plano_abre_pelo_processo_uma_tarefa_do_ciclo_por_item_selecionado()
    {
        var root = NewRepository();
        var (engine, projectId, _) = await StartAsync(root);
        var analyzed = await engine.ResultAsync("planning.analyze", new JsonObject
        {
            ["projectId"] = projectId, ["items"] = new JsonArray(Item("ABC-1", Criteria + "\nMexe em src/Billing/Invoice.cs."), Item("ABC-2", Criteria + "\nMexe em web/Checkout/Cart.tsx."))
        });
        var planId = analyzed["plan"]!["planId"]!.GetValue<string>();

        await engine.ResultAsync("planning.approve", Ids(projectId, planId, 1, analyzed["plan"]!["contentHash"]!.GetValue<string>()));

        // A aprovação vale mesmo que o ciclo falhe; aqui o ciclo roda de verdade e as tarefas aparecem na lista da pessoa.
        var tasks = (await engine.ResultAsync("pipeline.task.list", new JsonObject { ["projectId"] = projectId }))["tasks"]!.AsArray();
        Assert.Equal(["ABC-1", "ABC-2"], tasks.Select(node => node!["key"]!.GetValue<string>()).Order(StringComparer.Ordinal).ToList());
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task O_agente_sem_credencial_le_o_plano_mas_e_recusado_em_analisar_ajustar_e_aprovar_sem_gravar_nada()
    {
        var root = NewRepository();
        var data = NewFolder("spock-planejamento-dados-");
        var person = EngineClient.Start(data);
        _engines.Add(person);
        await person.HelloAsync();
        var projectId = await person.AuthorizeAsync(root);
        var analyzed = await person.ResultAsync("planning.analyze", Selection(projectId));
        var planId = analyzed["plan"]!["planId"]!.GetValue<string>();
        var hash = analyzed["plan"]!["contentHash"]!.GetValue<string>();
        await person.ShutdownAsync();
        var onDisk = PlanFiles(data, projectId);
        Assert.Single(onDisk);

        // Outro motor sobre os mesmos dados, sem a credencial da pessoa: é o canal do agente.
        var agent = EngineClient.StartUnattested(data);
        _engines.Add(agent);
        var hello = await agent.HelloAsync();
        Assert.Equal("agent", hello["channel"]!["role"]!.GetValue<string>());

        // Ler é aberto: o agente vê o plano que a pessoa propôs.
        Assert.Equal("proposed", (await agent.ResultAsync("planning.get", Ids(projectId, planId)))["plan"]!["status"]!.GetValue<string>());
        Assert.Equal(planId, (await agent.ResultAsync("planning.versions", new JsonObject { ["projectId"] = projectId }))["versions"]![0]!["planId"]!.GetValue<string>());

        // Decidir é da pessoa: o agente não analisa, não ajusta e não aprova, nem declarando-se pessoa.
        var attempts = new Dictionary<string, JsonObject>
        {
            ["planning.analyze"] = Selection(projectId),
            ["planning.adjust"] = new JsonObject { ["projectId"] = projectId, ["planId"] = planId, ["baseVersion"] = 1, ["remove"] = new JsonArray("ABC-4") },
            ["planning.approve"] = Ids(projectId, planId, 1, hash)
        };
        var findings = new List<string>();
        foreach (var (method, parameters) in attempts)
        {
            foreach (var actor in new[] { null, "person", "agent" })
            {
                var body = (JsonObject)parameters.DeepClone();
                if (actor is not null) body["actor"] = actor;
                var code = Code(await agent.CallAsync(method, body));
                if (code != "ACTOR_NOT_PERMITTED") findings.Add($"{method} [actor={actor ?? "(nenhum)"}]: {code}");
            }
        }
        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
        Assert.False(agent.HasExited, "A recusa derrubou o motor.");

        // Nada mudou: o plano segue proposto, com a mesma versão, e nenhum arquivo novo apareceu.
        Assert.Equal(["proposed"], Statuses(await agent.ResultAsync("planning.versions", Ids(projectId, planId))));
        Assert.Equal(onDisk, PlanFiles(data, projectId));
        await agent.ShutdownAsync();
    }

    [Fact]
    public async Task Pedidos_errados_chegam_ao_cliente_com_o_codigo_certo_e_nao_gravam_plano()
    {
        var root = NewRepository();
        var (engine, projectId, data) = await StartAsync(root);
        var unknownPlan = "pln-" + new string('0', 12);

        // Parâmetro inválido: INVALID_PARAMS, com o motivo no texto.
        var noItems = await engine.CallAsync("planning.analyze", new JsonObject { ["projectId"] = projectId });
        Assert.Equal("INVALID_PARAMS", Code(noItems));
        Assert.Contains("items", noItems["error"]!["message"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("INVALID_PARAMS", Code(await engine.CallAsync("planning.analyze", new JsonObject { ["projectId"] = projectId, ["items"] = new JsonArray(Item("../x")) })));
        Assert.Equal("INVALID_PARAMS", Code(await engine.CallAsync("planning.adjust", new JsonObject { ["projectId"] = projectId, ["planId"] = unknownPlan, ["remove"] = new JsonArray("ABC-1") })));
        Assert.Equal("INVALID_PARAMS", Code(await engine.CallAsync("planning.approve", new JsonObject { ["projectId"] = projectId, ["planId"] = unknownPlan, ["contentHash"] = "x" })));
        Assert.Equal("INVALID_PARAMS", Code(await engine.CallAsync("planning.get", Ids(projectId, "../../etc"))));
        Assert.Equal("INVALID_PARAMS", Code(await engine.CallAsync("planning.get", Ids(projectId, unknownPlan, 0))));
        Assert.Equal("INVALID_PARAMS", Code(await engine.CallAsync("planning.get", new JsonObject { ["projectId"] = projectId })));

        // Domínio: plano que não existe.
        Assert.Equal("PLAN_NOT_FOUND", Code(await engine.CallAsync("planning.get", Ids(projectId, unknownPlan))));
        Assert.Empty((await engine.ResultAsync("planning.versions", new JsonObject { ["projectId"] = projectId }))["versions"]!.AsArray());

        // Projeto que a pessoa nunca autorizou: o planejamento não lê pasta nenhuma.
        var unknownProject = await engine.CallAsync("planning.analyze", Selection("prj-01M7GTEK00ABCDEFGHJKMNPQRS"));
        Assert.True(unknownProject["error"] is not null, unknownProject.ToJsonString());
        Assert.NotEqual("INTERNAL_ERROR", Code(unknownProject));

        Assert.Empty(PlanFiles(data, projectId));
        Assert.False(engine.HasExited, "Um pedido errado derrubou o motor.");
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task Aprovar_com_o_hash_errado_e_recusado_e_o_plano_continua_proposto()
    {
        var root = NewRepository();
        var (engine, projectId, _) = await StartAsync(root);
        var analyzed = await engine.ResultAsync("planning.analyze", Selection(projectId));
        var planId = analyzed["plan"]!["planId"]!.GetValue<string>();

        Assert.Equal("PLAN_HASH_MISMATCH", Code(await engine.CallAsync("planning.approve", Ids(projectId, planId, 1, new string('0', 64)))));
        Assert.Equal("PLAN_NOT_FOUND", Code(await engine.CallAsync("planning.approve", Ids(projectId, planId, 9, analyzed["plan"]!["contentHash"]!.GetValue<string>()))));
        Assert.Equal("proposed", (await engine.ResultAsync("planning.get", Ids(projectId, planId)))["plan"]!["status"]!.GetValue<string>());
        // Recusada a aprovação, nenhuma tarefa do ciclo foi aberta.
        Assert.Empty((await engine.ResultAsync("pipeline.task.list", new JsonObject { ["projectId"] = projectId }))["tasks"]!.AsArray());
        await engine.ShutdownAsync();
    }

    [Fact]
    public async Task Com_o_indice_montado_pelo_proprio_motor_o_plano_traz_os_arquivos_provaveis_e_nao_toca_o_projeto()
    {
        var root = NewFolder("spock-planejamento-indice-");
        Git(root, "init", "-q", "-b", "main");
        Write(root, "src/Frete/Calculo.cs", "public class Calculo\n{\n    // calculo de frete do carrinho\n}\n");
        Write(root, "web/Home.tsx", "export const Home = 1;\n");
        Git(root, "add", "-A");
        Git(root, "commit", "-q", "-m", "inicio");
        var (engine, projectId, data) = await StartAsync(root);
        var before = Fingerprint(root);
        // O texto não cita caminho nenhum: só a busca no índice pode apontar o arquivo.
        JsonObject Selected() => new()
        {
            ["projectId"] = projectId,
            ["items"] = new JsonArray(Item("ABC-9", "calculo de frete do carrinho\n\n" + Criteria)),
            ["options"] = new JsonObject { ["maxParallel"] = 2 }
        };

        // Sem índice o plano diz que não há arquivos prováveis, em vez de inventar.
        var without = (await engine.ResultAsync("planning.analyze", Selected()))["plan"]!;
        Assert.False(without["content"]!["code"]!["indexed"]!.GetValue<bool>());
        Assert.Empty(without["content"]!["items"]![0]!["files"]!["probable"]!.AsArray());

        // O índice é o que o aplicativo mantém: o próprio motor o monta (o Python da inteligência roda de verdade).
        var refreshed = await engine.ResultAsync("engineering.knowledge.refresh", new JsonObject { ["projectId"] = projectId }, TimeSpan.FromMinutes(4));
        Assert.True(File.Exists(Path.Combine(data, "projects", projectId, "knowledge", "index.sqlite")), refreshed.ToJsonString());

        // Com o índice, o mesmo pedido gera uma versão nova: os arquivos prováveis entram no conteúdo do plano.
        var plan = (await engine.ResultAsync("planning.analyze", Selected()))["plan"]!;
        Assert.True(plan["content"]!["code"]!["indexed"]!.GetValue<bool>(), plan["content"]!["code"]!.ToJsonString());
        var probable = plan["content"]!["items"]![0]!["files"]!["probable"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        Assert.Contains("src/Frete/Calculo.cs", probable);
        Assert.DoesNotContain("web/Home.tsx", probable);

        // O índice mora na pasta de dados: nada foi gravado no projeto.
        Assert.Equal(before, Fingerprint(root));
        await engine.ShutdownAsync();
    }
}
