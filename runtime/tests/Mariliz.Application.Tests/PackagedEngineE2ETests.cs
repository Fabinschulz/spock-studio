using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O mais perto do app instalado que dá para chegar sem a janela. Só roda na CI do instalador, com MARILIZ_PACKAGED_ENGINE e MARILIZ_PACKAGED_RESOURCES apontando para o instalador aberto por scripts/smoke-installer.py.
public class PackagedEngineE2ETests
{
    private const int FirstRunSeconds = 240;

    private sealed class Engine : IDisposable
    {
        private readonly Process _process;
        private readonly List<JsonObject> _messages = [];
        private readonly Queue<string> _errors = new();
        private readonly List<string> _timeline = [];
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly string _credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        private int _id;

        public Engine(string engine, string resources, string dataDir)
        {
            var python = OperatingSystem.IsWindows() ? Path.Combine(resources, "python", "python.exe") : Path.Combine(resources, "python", "bin", "python3");
            PythonPath = python;
            var psi = new ProcessStartInfo(engine)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            // O que o host faz em engine/process.rs: aponta o motor para o interpretador e a inteligência empacotados.
            psi.Environment["MARILIZ_AI"] = Path.Combine(resources, "intelligence", "server.py");
            psi.Environment["MARILIZ_PYTHON"] = python;
            psi.Environment["MARILIZ_DATA_DIR"] = dataDir;
            _process = Process.Start(psi) ?? throw new InvalidOperationException("O motor não iniciou.");
            // O stderr do motor e do Python vira diagnóstico do teste: sem ele, um prazo estourado na CI não diz nada.
            _process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lock (_errors)
                {
                    _errors.Enqueue(e.Data);
                    while (_errors.Count > 40) _errors.Dequeue();
                }
            };
            _process.BeginErrorReadLine();
            new Thread(ReadLines) { IsBackground = true }.Start();
        }

        public string PythonPath { get; }
        public Process Process => _process;

        private void ReadLines()
        {
            while (_process.StandardOutput.ReadLine() is { } line)
            {
                try
                {
                    if (System.Text.Json.Nodes.JsonNode.Parse(line) is not JsonObject item) continue;
                    lock (_messages)
                    {
                        _messages.Add(item);
                        if (_timeline.Count < 80) _timeline.Add($"{_clock.Elapsed.TotalSeconds,6:F1} s  {Describe(item)}");
                    }
                }
                catch (System.Text.Json.JsonException) { }
            }
        }

        // Só o tipo e o estado, nunca o conteúdo: o resumo vai para a mensagem de falha do teste.
        private static string Describe(JsonObject item)
        {
            var kind = item["kind"]?.GetValue<string>();
            var data = item["data"] as JsonObject;
            return kind switch
            {
                "event" => $"event {item["type"]} {data?["state"]} {data?["detail"]}".TrimEnd(),
                "response" => $"response {item["id"]} {(item["error"] is JsonObject error ? "erro " + error["code"] : "ok")}",
                _ => kind ?? "?"
            };
        }

        // abort corta a espera quando a mensagem esperada não vem mais: uma execução que já terminou não manda a aprovação, e esperar o prazo inteiro só esconde o motivo.
        public JsonObject Wait(Func<JsonObject, bool> predicate, int seconds = 90, Func<JsonObject, bool>? abort = null, string? waitingFor = null, bool probe = true)
        {
            var deadline = DateTime.UtcNow.AddSeconds(seconds);
            JsonObject? aborted = null;
            while (DateTime.UtcNow < deadline && aborted is null)
            {
                lock (_messages)
                {
                    if (_messages.FirstOrDefault(predicate) is { } match) return match;
                    aborted = abort is null ? null : _messages.FirstOrDefault(abort);
                }
                if (_process.HasExited) break;
                Thread.Sleep(50);
            }
            throw new TimeoutException(Explain(aborted, seconds, waitingFor, probe));
        }

        private string Explain(JsonObject? aborted, int seconds, string? waitingFor, bool probe)
        {
            string tail;
            lock (_errors) tail = string.Join(Environment.NewLine, _errors);
            var what = waitingFor ?? "a mensagem esperada";
            var head = _process.HasExited
                ? $"O motor instalado saiu com código {_process.ExitCode}."
                : aborted is not null
                    ? $"A execução terminou ({Describe(aborted)}) sem mandar {what}."
                    : $"{char.ToUpperInvariant(what[0])}{what[1..]} não chegou do motor instalado em {seconds} s.";
            return head
                + $"{Environment.NewLine}Decorrido desde que o motor subiu: {_clock.Elapsed.TotalSeconds:F1} s; processos do Python do instalador: {PythonProcesses(PythonPath).Count}."
                + Environment.NewLine + Timeline()
                + (probe ? Environment.NewLine + ProbeEngine() : "")
                + (tail.Length == 0 ? "" : Environment.NewLine + "Últimas linhas do stderr:" + Environment.NewLine + tail);
        }

        public JsonObject Request(string method, JsonObject? parameters = null, int seconds = 90, bool probe = true)
        {
            var id = "e" + Interlocked.Increment(ref _id);
            // O motor instalado exige a credencial da sessão (como o host): sem ela, workspace.authorize e workflow.* voltam ACTOR_NOT_PERMITTED.
            var line = new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = id, ["method"] = method, ["auth"] = _credential, ["params"] = parameters ?? new JsonObject() };
            _process.StandardInput.WriteLine(line.ToJsonString());
            _process.StandardInput.Flush();
            var response = Wait(m => m["kind"]?.GetValue<string>() == "response" && m["id"]?.GetValue<string>() == id, seconds, waitingFor: $"a resposta de {method}", probe: probe);
            // Sem isto, um erro do motor aparece como NullReferenceException na linha seguinte e some o código que ele devolveu.
            if (response["error"] is JsonObject error)
                throw new InvalidOperationException($"{method} voltou com erro {error["code"]}: {error["message"]}{Environment.NewLine}{Timeline()}");
            return response;
        }

        private string Timeline()
        {
            lock (_messages)
                return _timeline.Count == 0 ? "O motor não mandou nenhuma mensagem." : "Mensagens recebidas (segundos desde que o motor subiu):" + Environment.NewLine + string.Join(Environment.NewLine, _timeline);
        }

        // Um motor que responde ao runtime.health mas não manda a aprovação travou na execução; um que não responde travou inteiro.
        private string ProbeEngine()
        {
            if (_process.HasExited) return "";
            try
            {
                var health = Request("runtime.health", seconds: 5, probe: false)["result"];
                return $"O motor ainda responde: engine={health?["engine"]}, aiRuntime={health?["aiRuntime"]}.";
            }
            catch (Exception ex) when (ex is TimeoutException or InvalidOperationException or IOException)
            {
                return "O motor não respondeu ao runtime.health em 5 s.";
            }
        }

        public void Shutdown()
        {
            var line = new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "e-shutdown", ["method"] = "engine.shutdown", ["auth"] = _credential
            };
            _process.StandardInput.WriteLine(line.ToJsonString());
            _process.StandardInput.Flush();
        }

        public JsonObject Event(string type, string runId, int seconds = 90) =>
            Wait(m => IsEvent(m, type, runId), seconds, m => EndsWithoutIt(m, type, runId), $"o evento {type}");

        // O run.completed de uma execução bem-sucedida vem antes do workflow.completed; só uma execução que não chegou ao fim, ou que já terminou sem pausar, não manda mais o evento.
        private static bool EndsWithoutIt(JsonObject m, string type, string runId) =>
            type != "run.completed" && IsEvent(m, "run.completed", runId)
            && (type == "approval.required" || m["data"]?["state"]?.GetValue<string>()?.StartsWith("completed", StringComparison.Ordinal) != true);

        private static bool IsEvent(JsonObject m, string type, string runId) =>
            m["kind"]?.GetValue<string>() == "event" && m["type"]?.GetValue<string>() == type && m["runId"]?.GetValue<string>() == runId;

        public void Dispose()
        {
            try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            _process.Dispose();
        }
    }

    // Pelo caminho do executável, não pelo nome: só o do instalador conta.
    private static List<int> PythonProcesses(string pythonPath) =>
        Process.GetProcesses().Where(p =>
        {
            try { return string.Equals(p.MainModule?.FileName, pythonPath, StringComparison.OrdinalIgnoreCase); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
        }).Select(p => p.Id).ToList();

    private static (string Engine, string Resources) Paths()
    {
        var engine = Environment.GetEnvironmentVariable(PackagedEngineFactAttribute.EngineVariable);
        var resources = Environment.GetEnvironmentVariable(PackagedFactAttribute.ResourcesVariable);
        if (string.IsNullOrWhiteSpace(engine) || string.IsNullOrWhiteSpace(resources))
            Assert.Fail($"{PackagedEngineFactAttribute.EngineVariable} e {PackagedFactAttribute.ResourcesVariable} são obrigatórias nesta execução.");
        Assert.True(File.Exists(engine), "O motor instalado não existe: " + engine);
        return (engine, resources);
    }

    private static async Task<bool> GoneAsync(string pythonPath, int seconds)
    {
        for (var i = 0; i < seconds * 10; i++)
        {
            if (PythonProcesses(pythonPath).Count == 0) return true;
            await Task.Delay(100);
        }
        return false;
    }

    private static JsonObject Handshake(Engine engine)
    {
        var hello = engine.Request("engine.hello", new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "e2e" });
        Assert.Equal(1, hello["result"]!["protocol"]!.GetValue<int>());
        return hello;
    }

    [PackagedEngineFact]
    public async Task O_motor_instalado_conduz_uma_execucao_inteira_e_encerra_sem_deixar_o_python()
    {
        var (enginePath, resources) = Paths();
        using var project = TempProject.Dotnet();
        project.Write("docs/cobranca.md", "# Cobrança\n\nO módulo de cobrança recorrente fatura assinaturas todos os meses.\n");
        using var engine = new Engine(enginePath, resources, project.DataDir);
        Handshake(engine);

        var projectId = engine.Request("workspace.authorize", new JsonObject { ["path"] = project.Root })["result"]!["projectId"]!.GetValue<string>();
        var health = engine.Request("runtime.health")["result"]!;
        Assert.Equal("ready", health["engine"]!.GetValue<string>());
        Assert.NotEqual("unavailable", health["aiRuntime"]!.GetValue<string>());

        var runId = engine.Request("workflow.start", new JsonObject
        {
            ["projectId"] = projectId,
            ["input"] = new JsonObject { ["goal"] = "avaliar o módulo de cobrança recorrente", ["impact"] = true, ["requiresApproval"] = true }
        })["result"]!["runId"]!.GetValue<string>();

        // A primeira execução sobe o Python instalado e importa o LangGraph a frio; num runner Windows novo isso passa de 90 s.
        var approval = engine.Event("approval.required", runId, FirstRunSeconds)["data"]!;
        var action = approval["actions"]!.AsArray().Single()!;
        Assert.Equal("file.write", action["kind"]!.GetValue<string>());
        // Antes da aprovação, o Python instalado já está rodando o grafo, e o projeto está intacto.
        Assert.NotEmpty(PythonProcesses(engine.PythonPath));
        Assert.False(Directory.Exists(Path.Combine(project.Root, ".spock", "decisions")));

        engine.Request("workflow.resume", new JsonObject
        {
            ["projectId"] = projectId,
            ["runId"] = runId,
            ["approvalId"] = approval["approvalId"]!.GetValue<string>(),
            ["actionIds"] = new JsonArray(action["id"]!.GetValue<string>())
        });
        engine.Event("workflow.completed", runId);

        var snapshot = engine.Request("run.snapshot", new JsonObject { ["runId"] = runId })["result"]!;
        Assert.Equal("completed_with_limitations", snapshot["state"]!.GetValue<string>());
        Assert.Contains("docs/cobranca.md", snapshot["result"]!["evidence"]!.ToJsonString());
        var record = Directory.GetFiles(Path.Combine(project.Root, ".spock", "decisions"), "*-impacto.md").Single();
        Assert.Contains("# Decisão de arquitetura", File.ReadAllText(record));

        // Fim ordenado, como o host o pede: o motor sai e leva o Python junto.
        engine.Shutdown();
        engine.Process.StandardInput.Flush();
        Assert.True(engine.Process.WaitForExit(20_000), "O motor não encerrou depois de engine.shutdown.");
        Assert.True(await GoneAsync(engine.PythonPath, 15), "O Python do instalador continuou vivo depois do motor.");
    }

    [PackagedEngineFact]
    public async Task Motor_instalado_finalizado_a_forca_nao_deixa_o_python_orfao()
    {
        var (enginePath, resources) = Paths();
        using var project = TempProject.Dotnet();
        project.Write("docs/cobranca.md", "# Cobrança\n\nO módulo de cobrança recorrente fatura assinaturas todos os meses.\n");
        using var engine = new Engine(enginePath, resources, project.DataDir);
        Handshake(engine);
        var projectId = engine.Request("workspace.authorize", new JsonObject { ["path"] = project.Root })["result"]!["projectId"]!.GetValue<string>();
        var runId = engine.Request("workflow.start", new JsonObject
        {
            ["projectId"] = projectId,
            ["input"] = new JsonObject { ["goal"] = "avaliar o módulo de cobrança recorrente", ["impact"] = true, ["requiresApproval"] = true }
        })["result"]!["runId"]!.GetValue<string>();
        engine.Event("approval.required", runId, FirstRunSeconds);
        Assert.NotEmpty(PythonProcesses(engine.PythonPath));

        // O host espera o prazo do desligamento e mata o motor. Só o motor: o Python não recebe sinal nenhum.
        engine.Process.Kill(entireProcessTree: false);
        // Com prazo: o WaitForExit sem argumento espera o fim dos canais de saída, que um Python órfão manteria abertos para sempre.
        Assert.True(engine.Process.WaitForExit(10_000), "O motor não terminou depois de finalizado.");

        Assert.True(await GoneAsync(engine.PythonPath, 20), "O Python do instalador ficou órfão depois que o motor foi finalizado.");
    }
}
