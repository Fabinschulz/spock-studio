using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Quem pontua é o pontuador Python, que não depende de quem escreveu a resposta: python intelligence/evaluations/management.py score <arquivo>. Só roda com a chave do provedor definida no terminal (LiveFactAttribute); a chave não passa por arquivo, conversa nem relatório, e o teste confere que ela não está no arquivo de resultados. MARILIZ_LIVE_EVAL_OUT escolhe a pasta.
public class ManagementEvalLiveTests(ITestOutputHelper output)
{
    private const string OutputFolder = "MARILIZ_LIVE_EVAL_OUT";

    // Ids de caso separados por vírgula: roda só esses (refazer o que um gateway instável derrubou). Vazio roda todos.
    private const string CasesFilter = "MARILIZ_LIVE_EVAL_CASES";

    // Cada chamada ao modelo pode levar até o prazo do chat (120 s) e uma investigação faz várias; com modelos de topo ela passa dos
    // 150 s do produto. Aqui o que se mede é a qualidade da resposta, então o caso tem folga; a duração de cada um sai no relatório.
    // A folga tem teto: o runtime aplica o menor entre o pedido e MAX_MILLISECONDS_MODEL (intelligence/workflows/investigation/graph.py),
    // então pedir mais que isso só faria o teste dizer um orçamento que não vale.
    private const int RuntimeModelCeilingMilliseconds = 300_000;
    private const int CaseBudgetMilliseconds = RuntimeModelCeilingMilliseconds;

    // O runtime só confere o tempo depois de cada nó: uma chamada ao modelo que começa no fim do orçamento ainda leva o prazo do chat
    // inteiro, e o Python espera o motor um pouco além dele. Sem essa conta o caso era cancelado em vez de devolver o ack com LIMIT_TIME.
    private static readonly TimeSpan CaseDeadline = TimeSpan.FromMilliseconds(CaseBudgetMilliseconds) + ModelTimeouts.Client + TimeSpan.FromSeconds(15);

    [LiveFact(LiveKeys.OpenAi)]
    public Task Evals_de_gestao_com_a_OpenAI() => RunAsync(ModelProviders.OpenAi.Id, LiveKeys.Read(LiveKeys.OpenAi));

    [LiveFact(LiveKeys.Anthropic)]
    public Task Evals_de_gestao_com_a_Anthropic() => RunAsync(ModelProviders.Anthropic.Id, LiveKeys.Read(LiveKeys.Anthropic));

    // chat troca o provedor (os testes sem rede usam um roteirizado).
    private async Task<string> RunAsync(string provider, string key, IModelChatTransport? chat = null)
    {
        var dataset = JsonNode.Parse(File.ReadAllText(DatasetPath()))!.AsObject();
        var scenarios = dataset["scenarios"]!.AsObject();
        using var network = chat is null ? new HttpsModelTransport() : null;
        var gateway = new ModelGateway(new EnvModelSettings(provider, key), network ?? (IModelTransport)new NoopTransport(), timeout: TimeSpan.FromSeconds(60), chat: chat ?? network);
        using var access = new LocalModelAccess(new ModelBroker(gateway));
        var python = new LoopbackAiRuntime();
        var acks = new JsonObject();
        var calls = 0;
        var tokens = 0;
        try
        {
            var only = (Environment.GetEnvironmentVariable(CasesFilter) ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.Ordinal);
            foreach (var item in dataset["cases"]!.AsArray())
            {
                var testCase = item!.AsObject();
                if (only.Count > 0 && !only.Contains(testCase["id"]!.GetValue<string>())) continue;
                var executionId = "ex-" + Guid.NewGuid().ToString("N")[..12];
                var grant = access.Open(executionId, ModelPurposes.Assistant);
                var facts = scenarios[testCase["scenario"]!.GetValue<string>()]!.DeepClone().AsArray();
                var request = new JsonObject
                {
                    ["schema"] = "ai.investigation.start.v2",
                    ["investigationId"] = "inv-" + Guid.NewGuid().ToString("N")[..12],
                    ["executionId"] = executionId,
                    ["projectId"] = "p-" + Guid.NewGuid().ToString("N")[..12],
                    ["question"] = testCase["question"]!.GetValue<string>(),
                    ["facts"] = facts,
                    ["groups"] = GroupsFor(facts),
                    ["policy"] = new JsonObject { ["modelAllowed"] = true },
                    ["limits"] = new JsonObject { ["maxIterations"] = 12, ["maxMilliseconds"] = CaseBudgetMilliseconds, ["maxTokens"] = grant.TokenBudget },
                    ["broker"] = new JsonObject { ["url"] = grant.Url, ["token"] = grant.Token }
                };
                JsonObject ack;
                ModelUsage usage;
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try
                {
                    using var deadline = new CancellationTokenSource(CaseDeadline);
                    ack = await python.InvestigateAsync(request, _ => { }, deadline.Token);
                }
                finally
                {
                    usage = access.Close(executionId);
                }
                calls += usage.Calls;
                tokens += usage.InputTokens + usage.OutputTokens;
                acks[testCase["id"]!.GetValue<string>()] = ack;
                output.WriteLine($"[evals de gestão] {provider} {testCase["id"]}: {ack["status"]}; rodadas: {ack["rounds"]}; chamadas: {usage.Calls}; tokens: {usage.InputTokens}+{usage.OutputTokens}; duração: {watch.Elapsed.TotalSeconds:0}s");
                Assert.Equal("ai.investigation.ack.v1", ack["schema"]!.GetValue<string>());
            }
        }
        finally
        {
            await python.ShutdownAsync();
        }

        var folder = Environment.GetEnvironmentVariable(OutputFolder) is { Length: > 0 } custom ? custom : Path.GetTempPath();
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, $"management-eval-{provider}.json");
        var text = acks.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.DoesNotContain(key, text, StringComparison.Ordinal);
        File.WriteAllText(file, text);
        output.WriteLine($"[evals de gestão] {provider}: {acks.Count} casos, {calls} chamadas, {tokens} tokens. Resultados em: {file}");
        output.WriteLine($"[evals de gestão] Pontue com: python intelligence/evaluations/management.py score \"{file}\"");
        return file;
    }

    private sealed class NoopTransport : IModelTransport
    {
        public Task<ModelTransportResult> SendAsync(Uri endpoint, string key, string prompt, int maxTokens, CancellationToken ct) =>
            Task.FromResult(new ModelTransportResult("", 0));
    }

    // Cada pergunta do dataset recebe, na ordem, as respostas de referência do próprio caso.
    private sealed class ReferenceProvider(JsonArray cases) : IModelChatTransport
    {
        private readonly Dictionary<string, Queue<string>> _replies = cases.OfType<JsonObject>().ToDictionary(
            item => item["question"]!.GetValue<string>(),
            item => new Queue<string>(item["reference"]!.AsArray().Select(reply => reply!.ToJsonString())),
            StringComparer.Ordinal);

        public Task<ChatTransportResult> SendChatAsync(Uri endpoint, string key, string model, ChatRequest request, CancellationToken ct)
        {
            var prompt = request.Messages[^1].Content;
            var queue = _replies.First(pair => prompt.Contains(pair.Key, StringComparison.Ordinal)).Value;
            return Task.FromResult(new ChatTransportResult(queue.Count > 0 ? queue.Dequeue() : "{}", "modelo-roteirizado", 500, 120));
        }
    }

    [Fact]
    public async Task O_harness_roda_o_dataset_de_ponta_a_ponta_e_o_pontuador_python_aprova_as_respostas_de_referencia()
    {
        var dataset = JsonNode.Parse(File.ReadAllText(DatasetPath()))!.AsObject();
        var folder = Path.Combine(Path.GetTempPath(), "mgmt-eval-" + Guid.NewGuid().ToString("N")[..8]);
        Environment.SetEnvironmentVariable(OutputFolder, folder);
        try
        {
            var file = await RunAsync(ModelProviders.OpenAi.Id, "sk-chave-que-nao-vai-para-o-arquivo-77aa", new ReferenceProvider(dataset["cases"]!.AsArray()));

            var acks = JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            Assert.Equal(dataset["cases"]!.AsArray().Count, acks.Count);
            Assert.All(acks, pair => Assert.Contains(pair.Value!["status"]!.GetValue<string>(), new[] { "completed", "completed_with_limitations" }));

            var script = Path.Combine(Path.GetDirectoryName(DatasetPath())!, "..", "management.py");
            var python = Environment.GetEnvironmentVariable("MARILIZ_PYTHON") is { Length: > 0 } custom ? custom : "python";
            var info = new System.Diagnostics.ProcessStartInfo(python) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, StandardOutputEncoding = System.Text.Encoding.UTF8 };
            info.ArgumentList.Add("-I");
            info.ArgumentList.Add(script);
            info.ArgumentList.Add("score");
            info.ArgumentList.Add(file);
            using var process = System.Diagnostics.Process.Start(info)!;
            var report = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();

            output.WriteLine(report);
            Assert.True(process.ExitCode == 0, report);
            Assert.Contains("resultado: passou", report);
        }
        finally
        {
            Environment.SetEnvironmentVariable(OutputFolder, null);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    // Os testes com chave não rodam sem ela; a conta do orçamento e do prazo deles é conferida aqui, sem rede.
    [Fact]
    public void O_orcamento_pedido_ao_runtime_e_o_que_o_runtime_aplica()
    {
        var ceiling = RuntimeModelCeiling();

        Assert.Equal(RuntimeModelCeilingMilliseconds, ceiling);
        Assert.InRange(CaseBudgetMilliseconds, 1, ceiling);
    }

    [Fact]
    public void O_prazo_do_caso_cobre_a_chamada_ao_modelo_que_comeca_no_fim_do_orcamento()
    {
        var lastCallReturns = TimeSpan.FromMilliseconds(Math.Min(CaseBudgetMilliseconds, RuntimeModelCeiling())) + ModelTimeouts.Client;

        Assert.True(CaseDeadline > lastCallReturns,
            $"O prazo do caso ({CaseDeadline.TotalSeconds:0} s) acaba antes de a última chamada ao modelo poder voltar ({lastCallReturns.TotalSeconds:0} s): o caso seria cancelado em vez de devolver LIMIT_TIME.");
    }

    // O teto de tempo da investigação com modelo, lido de onde o runtime o define.
    private static int RuntimeModelCeiling()
    {
        var graph = File.ReadAllText(IntelligencePath("workflows", "investigation", "graph.py"));
        var match = System.Text.RegularExpressions.Regex.Match(graph, @"^MAX_MILLISECONDS_MODEL\s*=\s*(?<value>[\d_]+)", System.Text.RegularExpressions.RegexOptions.Multiline);
        Assert.True(match.Success, "MAX_MILLISECONDS_MODEL não foi encontrado no grafo da investigação.");
        return int.Parse(match.Groups["value"].Value.Replace("_", ""), System.Globalization.CultureInfo.InvariantCulture);
    }

    // O dataset mora ao lado do runtime Python.
    private static string DatasetPath() => IntelligencePath("evaluations", "datasets", "management.json");

    private static string IntelligencePath(params string[] parts)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine([directory.FullName, "intelligence", .. parts]);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException($"{string.Join('/', parts)} do runtime Python não foi encontrado a partir da pasta dos testes.");
    }

    private static JsonArray GroupsFor(JsonArray facts)
    {
        var present = facts.Select(fact => fact!["group"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        return new JsonArray(Mariliz.Application.Management.Assistant.FactGroups.All.Where(group => present.Contains(group.Name)).Select(group => (JsonNode)new JsonObject
        {
            ["name"] = group.Name,
            ["roles"] = new JsonArray(group.Roles.Select(role => (JsonNode)role).ToArray()),
            ["keywords"] = new JsonArray(group.Keywords.Select(keyword => (JsonNode)keyword).ToArray())
        }).ToArray());
    }
}
