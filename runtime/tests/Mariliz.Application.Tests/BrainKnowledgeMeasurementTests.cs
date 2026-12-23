using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Management;
using Mariliz.Application.Mcp;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// O custo de spock_brain_find_rule e spock_brain_knowledge de ponta a ponta, com o motor e o Python de verdade, sobre uma pasta (o repositório, ou
// MARILIZ_MEASURE_PROJECT). O Registro é semeado aqui, sobre arquivos reais da pasta, em dois tamanhos: um de uso comum e o teto de 500 registros, que é
// onde a leitura das âncoras pesa (cada chamada lê e confere o hash de cada arquivo ancorado). Só roda quando pedido (MARILIZ_MEASURE_KNOWLEDGE=1);
// MARILIZ_MEASURE_OUT guarda o relatório num arquivo.
public sealed class BrainKnowledgeMeasurementTests(ITestOutputHelper output)
{
    public const string Variable = "MARILIZ_MEASURE_KNOWLEDGE";
    private const int Repeats = 5;
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly string[] Subjects = ["frete", "pedido", "estoque", "pagamento", "cadastro", "imposto", "entrega", "desconto", "contrato", "fatura"];
    private readonly StringBuilder _report = new();

    private void Say(string line)
    {
        output.WriteLine(line);
        _report.AppendLine(line);
    }

    [Fact]
    public async Task O_custo_das_duas_ferramentas_com_o_registro_comum_e_no_teto()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable(Variable) == "1", $"Medição longa: defina {Variable}=1 para rodar.");

        var root = Environment.GetEnvironmentVariable("MARILIZ_MEASURE_PROJECT") is { Length: > 0 } given ? given : ContractFiles.Root;
        var data = Directory.CreateTempSubdirectory("mariliz-data-").FullName;
        var engine = LocalEngine.Create(data, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(root).Project!.ProjectId;
        var runtime = new LoopbackAiRuntime();
        var refreshStore = new FileKnowledgeRefreshStore(data);
        var clock = new FakeClock { UtcNow = Now };
        var service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime, refreshStore, data, clock, refreshStore);
        var registryStore = new FileKnowledgeStore(data);
        var decisions = new FileDecisionStore(data);
        try
        {
            // Um servidor por chamada: o limite de chamadas por minuto é do servidor e não é o que se mede aqui.
            (double Ms, int Text, int Json, JsonObject Structured) Call(string tool, JsonObject arguments, bool withMap = true)
            {
                var server = new McpServer("1.2.3", new ProjectContextTools(
                    () => engine.Workspace, engine.Files, clock, new FileTechnologyProfileStore(data), decisions, root,
                    McpScope.For(root), withMap ? runtime : null, data, new MemoryAudit(), registry: registryStore).Tools());
                var watch = Stopwatch.StartNew();
                var result = McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
                    McpWire.Request(1, "tools/call", new JsonObject { ["name"] = tool, ["arguments"] = arguments.DeepClone() }))[^1]["result"]!.AsObject();
                var elapsed = watch.Elapsed.TotalMilliseconds;
                Assert.False(result["isError"]!.GetValue<bool>(), result["content"]![0]!["text"]!.GetValue<string>());
                McpContracts.AssertValid(tool, result["structuredContent"]);
                return (elapsed, result["content"]![0]!["text"]!.GetValue<string>().Length, result["structuredContent"]!.ToJsonString().Length, result["structuredContent"]!.AsObject());
            }

            void Measure(string label, string tool, JsonObject arguments, bool withMap = true)
            {
                var first = Call(tool, arguments, withMap);
                var rest = Enumerable.Range(0, Repeats).Select(_ => Call(tool, arguments, withMap).Ms).Order().ToList();
                var result = first.Structured["result"]!;
                var shown = new[] { "rules", "knowledge", "decisions", "retired", "candidates", "needsReview" }.Sum(list => (result[list] as JsonArray)?.Count ?? 0);
                Say($"  {label}: primeira {first.Ms:N0} ms, mediana das {Repeats} seguintes {rest[Repeats / 2]:N0} ms, máximo {rest[^1]:N0} ms; texto {first.Text} caracteres, " +
                    $"JSON {first.Json / 1024.0:N1} KB, {shown} itens, cut {first.Structured["cut"]!.ToJsonString()}, revisão {first.Structured["graphRevision"]?.ToJsonString() ?? "Sem dado"}");
            }

            void Round(string title)
            {
                Say("");
                Say($"[conhecimento] {title}");
                Measure("find_rule, assunto", BrainKnowledgeTools.FindRuleName, new JsonObject { ["query"] = "prazo de entrega do frete" });
                Measure("find_rule, assunto e escopo", BrainKnowledgeTools.FindRuleName, new JsonObject { ["query"] = "frete", ["scope"] = "runtime/Mariliz.Application/Mcp" });
                Measure("find_rule, sem achar", BrainKnowledgeTools.FindRuleName, new JsonObject { ["query"] = "termo inexistente xyzw" });
                Measure("find_rule, limit 10 e todos os tipos", BrainKnowledgeTools.FindRuleName,
                    new JsonObject { ["query"] = "frete pedido estoque", ["limit"] = 10, ["kinds"] = new JsonArray([.. KnowledgeKinds.All.Select(kind => (JsonNode)kind)]) });
                Measure("knowledge, padrão", BrainKnowledgeTools.KnowledgeName, new JsonObject());
                Measure("knowledge, assunto", BrainKnowledgeTools.KnowledgeName, new JsonObject { ["topic"] = "pagamento" });
                Measure("knowledge, todos os estados e limit 30", BrainKnowledgeTools.KnowledgeName,
                    new JsonObject { ["limit"] = 30, ["states"] = new JsonArray([.. BrainKnowledgeTools.States.Select(state => (JsonNode)state)]) });
                Measure("knowledge, padrão, sem o mapa", BrainKnowledgeTools.KnowledgeName, new JsonObject(), withMap: false);
            }

            Round("antes do índice, Registro vazio (o estado do Spock hoje: nenhum registro e nenhuma decisão)");

            var indexing = Stopwatch.StartNew();
            var refresh = await service.RefreshAsync(projectId, CancellationToken.None, KnowledgeRefreshMode.Reconcile);
            Say("");
            Say($"[conhecimento] indexação: {indexing.Elapsed.TotalSeconds:N1} s, {refresh.Sources} fontes, {refresh.Pending} pendentes");
            Assert.True(refresh.Valid);
            var summary = await new ProjectStructureMap(runtime, data).SummaryAsync(projectId, CancellationToken.None);
            Say($"[conhecimento] mapa: {summary?.Files} arquivos, {summary?.Imports} importações, {summary?.Uses} usos, {summary?.Tests} testes");
            Round("com o índice, Registro vazio");

            var files = Directory.EnumerateFiles(Path.Combine(root, "runtime", "Mariliz.Application"), "*.cs", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
                .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/")).Order(StringComparer.Ordinal).ToList();
            var disk = engine.Files.Open(root);
            var seeded = 0;

            // Grava direto no disco do Registro, com o hash de agora: é o que a aprovação deixaria, sem passar 500 vezes pela regra de conflito.
            void Seed(int count)
            {
                for (var i = 0; i < count; i++, seeded++)
                {
                    var subject = Subjects[seeded % Subjects.Length];
                    var kind = KnowledgeKinds.All[seeded % KnowledgeKinds.All.Count];
                    var state = (seeded % 10) switch { 7 => KnowledgeStates.Candidate, 8 => KnowledgeStates.Superseded, 9 => KnowledgeStates.Invalidated, _ => KnowledgeStates.Valid };
                    var anchors = new[] { files[seeded * 2 % files.Count], files[(seeded * 2 + 1) % files.Count] }
                        .Select(path => new KnowledgeAnchor(path, Hashing.Sha256(disk.ReadBytes(path)!))).ToList();
                    var text = $"Registro {seeded}: a regra de {subject} vale para todo {Subjects[(seeded + 3) % Subjects.Length]} e o prazo de entrega segue a tabela vigente. " +
                               string.Join(' ', Enumerable.Repeat($"Detalhe do {subject} número {seeded}.", 12));
                    registryStore.Save(new KnowledgeEntry(
                        Ids.New("kn-"), projectId, kind, $"Regra de {subject} {seeded}", text, state,
                        state == KnowledgeStates.Candidate ? ContextClassifications.Inferred : ContextClassifications.Approved, anchors, null, null, [],
                        new KnowledgeOrigin(state == KnowledgeStates.Candidate ? "ide" : "person", null, null), Now.AddMinutes(-seeded), Now.AddMinutes(-seeded),
                        state == KnowledgeStates.Candidate ? null : Now.AddMinutes(-seeded), null, false));
                }
            }

            for (var i = 0; i < 20; i++)
                decisions.Save(new ManagementDecision(Ids.New("dec-"), projectId, Now.AddHours(-i), $"Decisão sobre {Subjects[i % Subjects.Length]} {i}",
                    $"O {Subjects[i % Subjects.Length]} segue a regra única da equipe.", "Havia três formas diferentes.", [], [], [], DecisionOrigins.Manual));

            Seed(60);
            Round($"com o índice, {seeded} registros (2 âncoras cada) e 20 decisões");
            Seed(KnowledgeRegistryService.MaxPerProject - seeded);
            Round($"com o índice, {seeded} registros (o teto do projeto, 2 âncoras cada) e 20 decisões");

            if (Environment.GetEnvironmentVariable("MARILIZ_MEASURE_OUT") is { Length: > 0 } outPath) File.WriteAllText(outPath, _report.ToString());
        }
        finally
        {
            await runtime.ShutdownAsync();
            try
            {
                Directory.Delete(data, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
