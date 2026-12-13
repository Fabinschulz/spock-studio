using System.Text.Json.Nodes;
using Mariliz.Application.Protocol;

namespace Mariliz.Runtime.IntegrationTests;

// O mesmo contrato do ActorAuthenticationTests, agora com o motor de verdade em outro processo: o agente que sobe o próprio motor
// (sem ser o host) não tem a credencial da sessão e cai no canal "agent"; a pessoa, que sobe com a credencial, passa.
// Os valores de credencial aqui são de teste, gerados por processo, e nenhum pode aparecer no que o motor escreve.
public sealed class ActorAuthenticationProcessTests : IAsyncLifetime
{
    private const string BodySentinel = "SENTINELA-corpo-do-pedido-nao-pode-vazar";

    private static readonly (string Prefix, string Reason)[] NotCalled =
    [
        ("engine.shutdown", "encerra o motor"),
        ("iac.runtime.install", "baixa o Terraform da internet"),
        ("cloud.", "fala com a nuvem com o perfil da pessoa"),
    ];

    private readonly List<EngineClient> _engines = [];
    private readonly List<string> _folders = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        foreach (var engine in _engines) await engine.DisposeAsync();
        foreach (var folder in _folders)
        {
            for (var attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(200);
                }
            }
        }
    }

    private string NewData()
    {
        var folder = Directory.CreateTempSubdirectory("spock-canal-dados-").FullName;
        _folders.Add(folder);
        return folder;
    }

    private EngineClient Track(EngineClient engine)
    {
        _engines.Add(engine);
        return engine;
    }

    private static string Code(JsonObject response) => response["error"]?["code"]?.GetValue<string>() ?? "(sem erro)";

    private static JsonObject Forged(string actor) => new()
    {
        ["projectId"] = "prj-01M7GTEK00ABCDEFGHJKMNPQRS", ["actor"] = actor, ["body"] = BodySentinel, ["taskId"] = "tarefa-x",
        ["confirmationId"] = "prc-" + new string('0', 32), ["contentHash"] = new string('a', 64)
    };

    private static List<string> PersonMethods(JsonObject hello)
    {
        var served = hello["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        return [.. MethodRoles.Methods(MethodRoles.Person).Where(served.Contains)
            .Where(method => NotCalled.All(rule => !method.StartsWith(rule.Prefix, StringComparison.Ordinal)))];
    }

    private static string AuditText(string data)
    {
        var file = Path.Combine(data, "audit.ndjson");
        return File.Exists(file) ? File.ReadAllText(file) : "";
    }

    [Fact]
    public async Task Um_motor_subido_sem_a_credencial_e_agente_e_recusa_todo_metodo_da_pessoa_ate_com_actor_person_forjado()
    {
        var data = NewData();
        var engine = Track(EngineClient.StartUnattested(data));
        var hello = await engine.HelloAsync();
        Assert.Equal("agent", hello["channel"]?["role"]?.GetValue<string>());

        var methods = PersonMethods(hello);
        Assert.True(methods.Count > 50, $"A lista de métodos da pessoa veio curta: {methods.Count}.");
        var findings = new List<string>();
        foreach (var method in methods)
        {
            foreach (var actor in new[] { "person", "agent" })
            {
                var code = Code(await engine.CallAsync(method, Forged(actor), EngineClient.Step));
                if (code != ProtocolErrorCodes.ActorNotPermitted) findings.Add($"{method} [actor={actor}]: {code}");
            }
        }
        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings.Take(40)));
        Assert.False(engine.HasExited, "A recusa derrubou o motor.");

        var audit = AuditText(data);
        Assert.Contains("channel.denied", audit, StringComparison.Ordinal);
        Assert.DoesNotContain(BodySentinel, audit, StringComparison.Ordinal);
        Assert.DoesNotContain(BodySentinel, engine.Stderr, StringComparison.Ordinal);
        Assert.DoesNotContain(BodySentinel, string.Join("\n", engine.StdoutLines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Credencial_errada_de_outra_sessao_ou_sem_o_aperto_de_mao_nao_abre_o_canal_da_pessoa()
    {
        var data = NewData();
        var engine = Track(EngineClient.Start(data));
        var hello = await engine.HelloAsync();
        Assert.Equal("person", hello["channel"]?["role"]?.GetValue<string>());

        var otherSession = Track(EngineClient.Start(NewData()));
        await otherSession.HelloAsync();
        var elsewhere = otherSession.Credential;
        var attempts = new Dictionary<string, string?>
        {
            ["sem credencial"] = null,
            ["credencial errada"] = EngineClient.NewCredential(),
            ["credencial de outra sessão"] = elsewhere,
            ["curta demais"] = "curta",
        };
        var findings = new List<string>();
        foreach (var (label, auth) in attempts)
        {
            foreach (var method in new[] { "pipeline.task.create", "learning.lesson.propose", "management.pullrequest.confirm", "pipeline.decision.approve" })
            {
                var code = Code(await engine.CallAsync(method, Forged("person"), EngineClient.Step, auth));
                if (code != ProtocolErrorCodes.ActorNotPermitted) findings.Add($"{method} [{label}]: {code}");
            }
        }
        Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));

        // A credencial certa com um actor que diverge do canal também é recusada, e a certa com o actor da pessoa passa do portão.
        Assert.Equal(ProtocolErrorCodes.ActorNotPermitted, Code(await engine.CallAsync("pipeline.task.create", Forged("agent"))));
        Assert.NotEqual(ProtocolErrorCodes.ActorNotPermitted, Code(await engine.CallAsync("pipeline.task.create", Forged("person"))));

        var audit = AuditText(data);
        Assert.Contains("channel.denied", audit, StringComparison.Ordinal);
        Assert.DoesNotContain(engine.Credential!, audit, StringComparison.Ordinal);
        Assert.DoesNotContain(elsewhere!, audit, StringComparison.Ordinal);
        Assert.DoesNotContain(BodySentinel, audit, StringComparison.Ordinal);
        Assert.DoesNotContain(engine.Credential!, engine.Stderr + string.Join("\n", engine.StdoutLines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_interface_legitima_passa_o_portao_e_os_metodos_abertos_respondem_sem_credencial()
    {
        var engine = Track(EngineClient.Start(NewData()));
        var hello = await engine.HelloAsync();
        Assert.Equal("person", hello["channel"]?["role"]?.GetValue<string>());

        // Passou do portão: o erro, se houver, é de parâmetro ou de domínio, nunca de canal.
        var passed = new List<string>();
        foreach (var method in PersonMethods(hello).Where(method => method.StartsWith("pipeline.", StringComparison.Ordinal) || method.StartsWith("learning.", StringComparison.Ordinal)))
        {
            if (Code(await engine.CallAsync(method, Forged("person"), EngineClient.Step)) == ProtocolErrorCodes.ActorNotPermitted) passed.Add(method);
        }
        Assert.True(passed.Count == 0, "Recusados no canal da pessoa: " + string.Join(", ", passed));

        // Leitura é do agente também: a mesma rota responde sem a credencial.
        var read = await engine.CallAsync("run.list", new JsonObject(), EngineClient.Step, null);
        Assert.NotEqual(ProtocolErrorCodes.ActorNotPermitted, Code(read));
    }
}
