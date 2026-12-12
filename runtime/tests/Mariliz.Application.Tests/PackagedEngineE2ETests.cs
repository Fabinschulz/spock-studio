using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// O mais perto do app instalado que dÃ¡ para chegar sem a janela. SÃ³ roda na CI do instalador, com MARILIZ_PACKAGED_ENGINE e MARILIZ_PACKAGED_RESOURCES apontando para o instalador aberto por scripts/smoke-installer.py.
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
            // O que o host faz em engine/process.rs: aponta o motor para o interpretador e a inteligÃªncia empacotados.
            psi.Environment["MARILIZ_AI"] = Path.Combine(resources, "intelligence", "server.py");
            psi.Environment["MARILIZ_PYTHON"] = python;
            psi.Environment["MARILIZ_DATA_DIR"] = dataDir;
            _process = Process.Start(psi) ?? throw new InvalidOperationException("O motor nÃ£o iniciou.");
            // O stderr do motor e do Python vira diagnÃ³stico do teste: sem ele, um prazo estourado na CI nÃ£o diz nada.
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

        // SÃ³ o tipo e o estado, nunca o conteÃºdo: o resumo vai para a mensagem de falha do teste.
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

        // abort corta a espera quando a mensagem esperada nÃ£o vem mais: uma execuÃ§Ã£o que jÃ¡ terminou nÃ£o manda a aprovaÃ§Ã£o, e esperar o prazo inteiro sÃ³ esconde o motivo.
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
            var timeline = Timeline();
            var head = _process.HasExited
                ? $"O motor instalado saiu com cÃ³digo {_process.ExitCode}."
                : aborted is not null
                    ? $"A execuÃ§Ã£o terminou ({Describe(aborted)}) sem mandar {waitingFor ?? "a mensagem esperada"}."
                    : $"{char.ToUpperInvariant((waitingFor ?? "a mensagem esperada")[0])}{(waitingFor ?? "a mensagem esperada")[1..]} nÃ£o chegou do motor instalado em {seconds} s.";
            return head
                + $"{Environment.NewLine}Decorrido desde que o motor subiu: {_clock.Elapsed.TotalSeconds:F1} s; processos do Python do instalador: {PythonProcesses(PythonPath).Count}."
                + Environment.NewLine + timeline
                + (probe ? Environment.NewLine + ProbeEngine() : "")
                + (tail.Length == 0 ? "" : Environment.NewLine + "Ãšltimas linhas do stderr:" + Environment.NewLine + tail);
        }

        public JsonObject Request(string method, JsonObject? parameters = null, int seconds = 90, bool probe = true)
        {
            var id = "e" + Interlocked.Increment(ref _id);
            var line = new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = id, ["method"] = method, ["params"] = parameters ?? new JsonObject() };
            _process.StandardInput.WriteLine(line.ToJsonString());
            _process.StandardInput.Flush();
            var response = Wait(m => m["kind"]?.GetValue<string>() == "response" && m["id"]?.GetValue<string>() == id, seconds, waitingFor: $"a resposta de {method}", probe: probe);
            // Sem isto, um erro do motor aparece como NullReferenceException na linha seguinte e some o cÃ³digo que ele devolveu.
            if (response["error"] is JsonObject error)
                throw new InvalidOperationException($"{method} voltou com erro {error["code"]}: {error["message"]}{Environment.NewLine}{Timeline()}");
            return response;
        }

        private string Timeline()
        {
            lock (_messages)
                return _timeline.Count == 0 ? "O motor nÃ£o mandou nenhuma mensagem." : "Mensagens recebidas (segundos desde que o motor subiu):" + Environment.NewLine + string.Join(Environment.NewLine, _timeline);
        }

        // Um motor que responde ao runtime.health mas nÃ£o manda a aprovaÃ§Ã£o travou na execuÃ§Ã£o; um que nÃ£o responde travou inteiro.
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
                return "O motor nÃ£o respondeu ao runtime.health em 5 s.";
            }
        }

        public JsonObject Event(string type, string runId, int seconds = 90) =>
            Wait(m => IsEvent(m, type, runId), seconds,
                m => type != "run.completed" && IsEvent(m, "run.completed", runId), $"o evento {type}");

        private static bool IsEvent(JsonObject m, string type, string runId) =>
            m["kind"]?.GetValue<string>() == "event" && m["type"]?.GetValue<string>() == type && m["runId"]?.GetValue<string>() == runId;

        public void Dispose()
        {
            try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            _process.Dispose();
        }
    }

    // Pelo caminho do executÃ¡vel, nÃ£o pelo nome: sÃ³ o do instalador conta.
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
            Assert.Fail($"{PackagedEngineFactAttribute.EngineVariable} e {PackagedFactAttribute.ResourcesVariable} sÃ£o obrigatÃ³rias nesta execuÃ§Ã£o.");
        Assert.True(File.Exists(engine), "O motor instalado nÃ£o existe: " + engine);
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
        project.Write("docs/cobranca.md", "# CobranÃ§a\n\nO mÃ³dulo de cobranÃ§a recorrente fatura assinaturas todos os meses.\n");
        using var engine = new Engine(enginePath, resources, project.DataDir);
        Handshake(engine);

        var projectId = engine.Request("workspace.authorize", new JsonObject { ["path"] = project.Root })["result"]!["projectId"]!.GetValue<string>();
        var health = engine.Request("runtime.health")["result"]!;
        Assert.Equal("ready", health["engine"]!.GetValue<string>());
        Assert.NotEqual("unavailable", health["aiRuntime"]!.GetValue<string>());

        var runId = engine.Request("workflow.start", new JsonObject
        {
            ["projectId"] = projectId,
            ["input"] = new JsonObject { ["goal"] = "avaliar o mÃ³dulo de cobranÃ§a recorrente", ["impact"] = true, ["requiresApproval"] = true }
        })["result"]!["runId"]!.GetValue<string>();

        // A primeira execuÃ§Ã£o sobe o Python instalado e importa o LangGraph a frio; num runner Windows novo isso passa de 90 s.
        var approval = engine.Event("approval.required", runId, FirstRunSeconds)["data"]!;
        var action = approval["actions"]!.AsArray().Single()!;
        Assert.Equal("file.write", action["kind"]!.GetValue<string>());
        // Antes da aprovaÃ§Ã£o, o Python instalado jÃ¡ estÃ¡ rodando o grafo, e o projeto estÃ¡ intacto.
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
        Assert.Contains("# DecisÃ£o de arquitetura", File.ReadAllText(record));

        // Fim ordenado, como o host o pede: o motor sai e leva o Python junto.
        engine.Process.StandardInput.WriteLine("{\"v\":1,\"kind\":\"request\",\"id\":\"e-shutdown\",\"method\":\"engine.shutdown\"}");
        engine.Process.StandardInput.Flush();
        Assert.True(engine.Process.WaitForExit(20_000), "O motor nÃ£o encerrou depois de engine.shutdown.");
        Assert.True(await GoneAsync(engine.PythonPath, 15), "O Python do instalador continuou vivo depois do motor.");
    }

    [PackagedEngineFact]
    public async Task Motor_instalado_finalizado_a_forca_nao_deixa_o_python_orfao()
    {
        var (enginePath, resources) = Paths();
        using var project = TempProject.Dotnet();
        project.Write("docs/cobranca.md", "# CobranÃ§a\n\nO mÃ³dulo de cobranÃ§a recorrente fatura assinaturas todos os meses.\n");
        using var engine = new Engine(enginePath, resources, project.DataDir);
        Handshake(engine);
        var projectId = engine.Request("workspace.authorize", new JsonObject { ["path"] = project.Root })["result"]!["projectId"]!.GetValue<string>();
        var runId = engine.Request("workflow.start", new JsonObject
        {
            ["projectId"] = projectId,
            ["input"] = new JsonObject { ["goal"] = "avaliar o mÃ³dulo de cobranÃ§a recorrente", ["impact"] = true, ["requiresApproval"] = true }
        })["result"]!["runId"]!.GetValue<string>();
        engine.Event("approval.required", runId, FirstRunSeconds);
        Assert.NotEmpty(PythonProcesses(engine.PythonPath));

        // O host espera o prazo do desligamento e mata o motor. SÃ³ o motor: o Python nÃ£o recebe sinal nenhum.
        engine.Process.Kill(entireProcessTree: false);
        // Com prazo: o WaitForExit sem argumento espera o fim dos canais de saÃ­da, que um Python Ã³rfÃ£o manteria abertos para sempre.
        Assert.True(engine.Process.WaitForExit(10_000), "O motor nÃ£o terminou depois de finalizado.");

        Assert.True(await GoneAsync(engine.PythonPath, 20), "O Python do instalador ficou Ã³rfÃ£o depois que o motor foi finalizado.");
    }
}
