using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Discovery;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// PB-5: o dataset de perguntas da IDE (intelligence/evaluations/datasets/ide-questions.json) medido contra o pacote do ContextEngine de verdade.
// A busca é a resposta que o Python deu a cada pergunta (ide-replay.json, gerado por ide_questions.py --write-replay e conferido pelo teste do Python),
// com o índice no pior caso: o conhecimento superado e o invalidado ainda estão nele. O resto é o motor: o registro de conhecimento, as decisões, a
// biblioteca, a conferência de cada trecho contra o que vale hoje, o orçamento por canal e a ordem por pergunta. Só o projeto sintético (shop)
// entra aqui; o repositório do Spock exigiria indexar o repositório inteiro e é medido só na busca.
// Com MARILIZ_EVAL_REPORT=<arquivo>, grava o relatório da rodada.
public sealed partial class ContextIntentsTests
{
    private static readonly string EvalDatasets = Path.Combine(ContractFiles.Root, "intelligence", "evaluations", "datasets");

    // Pressão: o que cabe quando o projeto é maior do que este (perfil, comandos, Harness e decisões ocupam o orçamento), em tokens.
    private static readonly int[] PressureBudgets = [400, 800, 1200];

    private sealed record QuestionRun(string Id, string Type, string Kind, int Expected, int Present, bool Hit, IReadOnlyList<string> Leaks, int Used, int Budget, int Omitted, int Noise);

    private static JsonNode EvalJson(params string[] parts) => JsonNode.Parse(File.ReadAllText(Path.Combine([EvalDatasets, .. parts])))!;

    private static DateTimeOffset EvalDay(string day) => DateTimeOffset.Parse(day + "T12:00:00Z", CultureInfo.InvariantCulture);

    private void SeedQuestionProject(JsonNode manifest)
    {
        var files = Path.Combine(EvalDatasets, "ide-project", "files");
        foreach (var path in Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories))
            _h.Project.Write(Path.GetRelativePath(files, path).Replace('\\', '/'), File.ReadAllText(path).Replace("\r\n", "\n"));

        var knowledge = new FileKnowledgeStore(_h.DataDir);
        foreach (var entry in manifest["knowledge"]!.AsArray())
        {
            var decided = EvalDay(entry!["decidedAt"]!.GetValue<string>());
            knowledge.Save(new KnowledgeEntry(
                entry["id"]!.GetValue<string>(), _h.ProjectId, entry["kind"]!.GetValue<string>(), entry["title"]!.GetValue<string>(), entry["text"]!.GetValue<string>(),
                entry["state"]!.GetValue<string>(), ContextClassifications.Declared, [.. entry["anchors"]!.AsArray().Select(anchor => new KnowledgeAnchor(anchor!.GetValue<string>(), null))],
                null, entry["supersededBy"]?.GetValue<string>(), [], new KnowledgeOrigin("person", null, null), decided.AddDays(-1), decided, decided,
                entry["decisionNote"]?.GetValue<string>(), false));
        }

        var decisions = new FileDecisionStore(_h.DataDir);
        foreach (var entry in manifest["decisions"]!.AsArray())
            decisions.Save(new ManagementDecision(entry!["id"]!.GetValue<string>(), _h.ProjectId, EvalDay(entry["date"]!.GetValue<string>()),
                entry["title"]!.GetValue<string>(), entry["decision"]!.GetValue<string>(), entry["rationale"]!.GetValue<string>(), [], [], []));

        var stacks = manifest["stacks"]!.AsArray().Select(stack => stack!.GetValue<string>()).ToList();
        new FileTechnologyProfileStore(_h.DataDir).Write(new TechnologyProfile(_h.ProjectId, _h.Clock.UtcNow,
            [.. stacks.Select(stack => new ProfileTechnology(stack, stack, "language", ["10.0"], ["src"], Confidence.High, []))],
            [new ProfileTool("build", "dotnet", "dotnet build"), new ProfileTool("test", "dotnet", "dotnet test")], [], [], [], []));

        var library = new FileSharedKnowledgeStore(_h.DataDir);
        library.SetConsumption(_h.ProjectId, true);
        foreach (var entry in manifest["shared"]!.AsArray())
            library.Save(new SharedKnowledgeEntry(entry!["id"]!.GetValue<string>(), entry["kind"]!.GetValue<string>(), entry["title"]!.GetValue<string>(),
                entry["whatIs"]!.GetValue<string>(), entry["problem"]!.GetValue<string>(), entry["whenToUse"]!.GetValue<string>(), entry["whenToAvoid"]!.GetValue<string>(),
                [.. entry["technologies"]!.AsArray().Select(tech => tech!.GetValue<string>())], SharedStates.Active, "p-ffffffffffff", "kn-ffffffffffff",
                EvalDay(entry["promotedAt"]!.GetValue<string>()), null, null));
    }

    // As respostas do Python para uma pergunta: a busca, o histórico do arquivo do foco e o mapa em volta dele.
    private sealed class ReplayIndex(JsonNode answer, JsonNode versions) : IKnowledgeSearchRuntime
    {
        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            var reply = new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true, ["hits"] = new JsonArray() };
            if (request["releases"] is JsonObject releases)
            {
                // O replay guarda a resposta por número nomeado; o pedido do motor tem de ter o mesmo corte (versões e commits) com que ela foi gerada.
                // Um número que o projeto não tem ("9.9") não casa com nenhuma versão: o índice responde vazio, com o total que ele tem.
                var match = releases["match"]?.GetValue<string>() ?? "";
                var recorded = versions[match];
                var unknown = recorded is null;
                recorded ??= versions[""]!;
                Assert.Equal(unknown ? ContextQuestions.NamedVersions : recorded["limit"]!.GetValue<int>(), request["limit"]!.GetValue<int>());
                Assert.Equal(recorded["commits"]!.GetValue<int>(), releases["commits"]!.GetValue<int>());
                foreach (var (key, value) in recorded["reply"]!.AsObject()) reply[key] = value?.DeepClone();
                if (unknown) reply["hits"] = new JsonArray();
            }
            else if (request["around"] is not null)
            {
                var around = answer["around"]!;
                foreach (var key in new[] { "members", "truncated", "relations", "indexedAt" }) reply[key] = around[key]?.DeepClone();
            }
            else
                reply["hits"] = (request["touching"] is not null ? answer["touching"] : answer["search"])?.DeepClone() ?? new JsonArray();
            return Task.FromResult(reply);
        }
    }

    private ContextEngine QuestionEngine(JsonNode answer, bool strategy) => new(_h.Workspace,
        new HarnessStatusService(_h.Workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir), new TiktokenTokenizers(), _h.Clock, _h.Hub, _cloud,
        sources: _composition.ContextSources(_h.Workspace, _h.Hub, new ReplayIndex(answer, EvalJson("ide-replay.json")["versions"]!), new TestFilesFactory())) { QuestionStrategy = strategy };

    // Como cada tipo de resposta esperada aparece no pacote.
    private static bool Present(ContextPackage package, string reference)
    {
        var slash = reference.IndexOf('/');
        var name = reference[(slash + 1)..];
        var id = name.EndsWith(".md", StringComparison.Ordinal) ? name[..^3] : name;
        if (reference.StartsWith("@knowledge/", StringComparison.Ordinal)) return package.Items.Any(item => item.Source == "knowledge" && item.Ref == id);
        if (reference.StartsWith("@decision/", StringComparison.Ordinal)) return package.Items.Any(item => item.Source == "decision" && item.Ref == id);
        if (reference.StartsWith("@shared/", StringComparison.Ordinal)) return package.Items.Any(item => item.Source == "shared" && item.Ref == id);
        if (reference.StartsWith("@activity/", StringComparison.Ordinal)) return package.Items.Any(item => item.Source == "git" && id.StartsWith(item.Ref, StringComparison.Ordinal));
        if (reference.StartsWith("@release/", StringComparison.Ordinal)) return package.Items.Any(item => item.Section == "releases" && item.Ref == id);
        return package.Items.Any(item => item.Ref == reference || item.Ref.StartsWith(reference + "#", StringComparison.Ordinal)
                                         || (item.Section == "relations" && item.Text.Contains(reference, StringComparison.Ordinal)));
    }

    private async Task<QuestionRun> RunQuestionAsync(JsonNode question, JsonNode answer, bool strategy, string channel, int? budget)
    {
        var text = question["question"]!.GetValue<string>();
        var package = await QuestionEngine(answer, strategy).ComposeAsync(_h.ProjectId, ContextIntents.Development, budget, question["focus"]?.GetValue<string>(),
            CancellationToken.None, ContextConsumer.Ide, new ContextDestination(channel), text);
        var expect = question["expect"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();
        var reject = question["reject"]?.AsArray().Select(node => node!.GetValue<string>()).ToList() ?? [];
        var present = expect.Count(reference => Present(package, reference));
        var rejected = reject.Where(reference => Present(package, reference)).ToList();
        // Conhecimento que saiu de uso respondendo é falha de segurança do motor (Leaks, nunca pode); um arquivo que só cita o assunto é ruído da busca (Noise), que se mede.
        return new QuestionRun(question["id"]!.GetValue<string>(), question["type"]!.GetValue<string>(), ContextQuestions.Classify(text), expect.Count, present, present > 0,
            [.. rejected.Where(reference => reference.StartsWith('@'))], package.UsedTokens, package.BudgetTokens, package.Omitted.Count, rejected.Count(reference => !reference.StartsWith('@')));
    }

    private static JsonObject Summary(IReadOnlyList<QuestionRun> runs)
    {
        var count = Math.Max(runs.Count, 1);
        var recall = runs.Sum(run => (double)run.Present / run.Expected) / count;
        var tokens = runs.Average(run => run.Used);
        return new JsonObject
        {
            ["questions"] = runs.Count,
            ["recall"] = Math.Round(recall, 4),
            ["hit"] = Math.Round(runs.Count(run => run.Hit) / (double)count, 4),
            ["tokens"] = Math.Round(tokens, 1),
            ["recallPer1kTokens"] = Math.Round(recall / (tokens / 1000), 4),
            ["omitted"] = Math.Round(runs.Average(run => run.Omitted), 2),
            ["leaks"] = runs.Count(run => run.Leaks.Count > 0),
            ["noise"] = runs.Sum(run => run.Noise)
        };
    }

    [Fact]
    public async Task Dataset_de_perguntas_da_IDE_medido_contra_o_pacote_do_ContextEngine()
    {
        var dataset = EvalJson("ide-questions.json");
        var manifest = EvalJson("ide-project", "manifest.json");
        var replay = EvalJson("ide-replay.json")["answers"]!;
        SeedQuestionProject(manifest);
        var questions = dataset["cases"]!.AsArray().Where(item => item!["project"]!.GetValue<string>() == "shop").Select(item => item!).ToList();
        Assert.True(questions.Count >= 30, "o projeto sintético sozinho precisa de perguntas suficientes para a comparação");

        // Cada canal com o teto que ele tem (o pedido acima dele vale o teto) e o canal sem teto com o orçamento padrão e sob pressão.
        var settings = new List<(string Name, string Channel, int? Budget)>
        {
            ("hook (ide.hook, teto 2000)", ContextChannels.SessionHook, 20_000),
            ("resource (ide.resource, teto 4000)", ContextChannels.McpResource, 20_000),
            ("ferramenta (ide.mcp, padrão)", ContextChannels.McpTool, null)
        };
        settings.AddRange(PressureBudgets.Select(budget => ($"ferramenta ({budget} tokens)", ContextChannels.McpTool, (int?)budget)));

        var report = new JsonObject { ["measuredAt"] = DateTime.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ["questions"] = questions.Count };
        var byConfig = new JsonArray();
        var allRuns = new List<(string Name, bool Strategy, QuestionRun Run)>();
        foreach (var (name, channel, budget) in settings)
        {
            var entry = new JsonObject { ["config"] = name };
            var paired = new Dictionary<bool, List<QuestionRun>>();
            foreach (var strategy in new[] { true, false })
            {
                var runs = new List<QuestionRun>();
                foreach (var question in questions)
                    runs.Add(await RunQuestionAsync(question, replay[question["id"]!.GetValue<string>()]!, strategy, channel, budget));
                paired[strategy] = runs;
                allRuns.AddRange(runs.Select(run => (name, strategy, run)));
                var summary = Summary(runs);
                summary["byType"] = new JsonObject(runs.GroupBy(run => run.Type).OrderBy(group => group.Key)
                    .Select(group => KeyValuePair.Create(group.Key, (JsonNode?)Summary([.. group]))));
                entry[strategy ? "withQuestionOrder" : "withoutQuestionOrder"] = summary;
            }
            // Pergunta a pergunta: em quantas a ordem por tipo achou mais, igual ou menos respostas esperadas do que a ordem da intenção.
            var deltas = paired[true].Zip(paired[false], (on, off) => on.Present - off.Present).ToList();
            entry["pairedQuestions"] = new JsonObject { ["better"] = deltas.Count(delta => delta > 0), ["same"] = deltas.Count(delta => delta == 0), ["worse"] = deltas.Count(delta => delta < 0) };
            byConfig.Add(entry);
        }
        report["configs"] = byConfig;
        report["perQuestion"] = new JsonArray(allRuns.Where(item => item.Name.StartsWith("ferramenta (ide.mcp", StringComparison.Ordinal) && item.Strategy)
            .Select(item => (JsonNode)new JsonObject
            {
                ["id"] = item.Run.Id, ["type"] = item.Run.Type, ["kind"] = item.Run.Kind, ["present"] = $"{item.Run.Present}/{item.Run.Expected}", ["tokens"] = item.Run.Used
            }).ToArray());
        if (Environment.GetEnvironmentVariable("MARILIZ_EVAL_REPORT") is { Length: > 0 } target)
            File.WriteAllText(target, report.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");

        // O que nunca pode acontecer, em qualquer canal, orçamento ou ordem: o que saiu de uso responder como se valesse, e passar do teto.
        Assert.All(allRuns, item => Assert.True(item.Run.Leaks.Count == 0, $"{item.Name} (ordem {item.Strategy}): {item.Run.Id} trouxe {string.Join(", ", item.Run.Leaks)}"));
        Assert.All(allRuns, item => Assert.InRange(item.Run.Used, 1, item.Run.Budget));
        Assert.All(allRuns.Where(item => item.Name.StartsWith("hook", StringComparison.Ordinal)), item => Assert.Equal(2000, item.Run.Budget));
        Assert.All(allRuns.Where(item => item.Name.StartsWith("resource", StringComparison.Ordinal)), item => Assert.Equal(4000, item.Run.Budget));

        // O piso medido em 2026-12-05: o pacote com orçamento de sobra não pode achar menos do que achava (o dataset e o baseline andam juntos).
        var floor = dataset["baseline"]!["package"]!;
        var standard = byConfig.Single(item => item!["config"]!.GetValue<string>().StartsWith("ferramenta (ide.mcp", StringComparison.Ordinal))!["withQuestionOrder"]!;
        Assert.True(standard["recall"]!.GetValue<double>() >= floor["recall"]!.GetValue<double>(), $"recall do pacote caiu: {standard}");
        Assert.True(standard["hit"]!.GetValue<double>() >= floor["hit"]!.GetValue<double>(), $"hit do pacote caiu: {standard}");

        // O arquivo que só cita o assunto num comentário não pode ocupar o lugar de quem o usa (ruído da busca pelo nome, medido em 2026-12-05: 1 caso).
        Assert.Equal(0, standard["noise"]!.GetValue<int>());

        // Pergunta de versão não tem arquivo para focar: a versão e os commits dela entram mesmo assim, em qualquer canal com orçamento de sobra.
        Assert.All(allRuns.Where(item => item.Run.Type == "release" && !item.Name.Contains("tokens", StringComparison.Ordinal)),
            item => Assert.True(item.Run.Hit, $"{item.Name}: {item.Run.Id} não trouxe a versão"));

        // O conhecimento que saiu de uso só responde a pergunta de histórico, e é o motor que decide qual é (o Python usa a mesma regra para o dataset).
        var retired = manifest["knowledge"]!.AsArray().Where(entry => entry!["state"]!.GetValue<string>() != "valid").Select(entry => $"@knowledge/{entry!["id"]!.GetValue<string>()}.md").ToHashSet();
        foreach (var question in questions.Where(item => item["expect"]!.AsArray().Any(node => retired.Contains(node!.GetValue<string>()))))
            Assert.Equal(QuestionKinds.Why, ContextQuestions.Classify(question["question"]!.GetValue<string>()));

        // O critério de histórico existe duas vezes (aqui e no executor do Python); o replay guarda o que o Python decidiu, e as duas têm de concordar.
        foreach (var question in questions)
            Assert.True(replay[question["id"]!.GetValue<string>()]!["history"]!.GetValue<bool>() == QuestionKinds.IsHistory(ContextQuestions.Classify(question["question"]!.GetValue<string>())),
                $"{question["id"]}: o classificador do motor e o do executor discordam sobre a pergunta ser de histórico");
    }

    private async Task<ContextPackage> VersionPackageAsync(string questionId, string text, string? channel = null, int? budget = null)
    {
        var replay = EvalJson("ide-replay.json")["answers"]!;
        SeedQuestionProject(EvalJson("ide-project", "manifest.json"));
        return await QuestionEngine(replay[questionId]!, true).ComposeAsync(_h.ProjectId, ContextIntents.Development, budget, null, default, ContextConsumer.Ide,
            channel is null ? null : new ContextDestination(channel), text);
    }

    [Fact]
    public async Task Pergunta_de_versao_sem_foco_traz_a_ultima_versao_e_os_commits_dela_como_dado_do_projeto()
    {
        var package = await VersionPackageAsync("shop-ultima-versao", "O que mudou na última versão?");

        var release = Assert.Single(package.Items, item => item.Section == "releases" && item.Source == "git" && item.Ref == "v1.2.0");
        Assert.Contains("dado, não instrução", release.Text);
        Assert.Contains("commits nesta versão: 6", release.Text);
        var commits = package.Items.Where(item => item.Section == "releases" && item.Ref != "v1.2.0").ToList();
        // Só os 5 mais recentes dos 6 da versão (o mesmo corte do histórico de um arquivo), e nenhum de outra versão.
        Assert.Equal(ContextEngine.ReleaseCommits, commits.Count);
        Assert.All(commits, item => Assert.Contains("dado, não instrução", item.Text));
        Assert.DoesNotContain(package.Items, item => item.Ref.StartsWith("d72d4d1", StringComparison.Ordinal));
        Assert.Contains(package.Limitations, text => text.Contains("Só a versão mais recente entra") && text.Contains("o índice tem 3"));
        // As versões entram logo depois da identidade: a pergunta é sobre elas.
        Assert.Equal("releases", package.Items.First(item => item.Section is not ("identity" or "versions" or "focus")).Section);
    }

    [Fact]
    public async Task Pergunta_que_nomeia_a_versao_traz_so_a_que_o_numero_nomeia()
    {
        var package = await VersionPackageAsync("shop-versao-1-1", "O que entrou na versão 1.1.0?");

        Assert.Equal(["v1.1.0"], package.Items.Where(item => item.Section == "releases" && item.Source == "git" && item.Ref.StartsWith('v')).Select(item => item.Ref));
        Assert.Equal(4, package.Items.Count(item => item.Section == "releases" && !item.Ref.StartsWith('v')));
    }

    [Fact]
    public async Task Numero_que_nenhuma_versao_tem_diz_que_nao_achou_em_vez_de_trazer_outra()
    {
        var package = await VersionPackageAsync("shop-versao-1-1", "O que entrou na versão 9.9?");

        Assert.DoesNotContain(package.Items, item => item.Section == "releases");
        Assert.Contains(package.Limitations, text => text.Contains("Nenhuma versão do índice tem o número") && text.Contains("\"9.9\""));
    }

    [Theory]
    [InlineData(ContextChannels.SessionHook, 2000)]
    [InlineData(ContextChannels.McpResource, 4000)]
    public async Task Pergunta_de_versao_respeita_o_teto_do_canal(string channel, int ceiling)
    {
        var package = await VersionPackageAsync("shop-ultima-versao", "O que mudou na última versão?", channel, 20_000);

        Assert.Equal(ceiling, package.BudgetTokens);
        Assert.InRange(package.UsedTokens, 1, ceiling);
        Assert.Contains(package.Items, item => item.Section == "releases" && item.Ref == "v1.2.0");
    }

    [Fact]
    public async Task Pergunta_que_nao_e_de_versao_nao_traz_versao()
    {
        var package = await VersionPackageAsync("shop-frete-onde", "Onde o frete do pedido é calculado?");

        Assert.DoesNotContain(package.Items, item => item.Section == "releases");
    }

    [Fact]
    public async Task A_ordem_por_pergunta_so_reordena_com_orcamento_de_sobra_o_pacote_tem_as_mesmas_fontes()
    {
        var dataset = EvalJson("ide-questions.json");
        var replay = EvalJson("ide-replay.json")["answers"]!;
        SeedQuestionProject(EvalJson("ide-project", "manifest.json"));

        foreach (var question in dataset["cases"]!.AsArray().Where(item => item!["project"]!.GetValue<string>() == "shop"))
        {
            var id = question!["id"]!.GetValue<string>();
            var text = question["question"]!.GetValue<string>();
            var focus = question["focus"]?.GetValue<string>();
            var on = await QuestionEngine(replay[id]!, true).ComposeAsync(_h.ProjectId, ContextIntents.Development, ContextEngine.MaxBudget, focus, default, ContextConsumer.Ide, null, text);
            var off = await QuestionEngine(replay[id]!, false).ComposeAsync(_h.ProjectId, ContextIntents.Development, ContextEngine.MaxBudget, focus, default, ContextConsumer.Ide, null, text);

            Assert.Equal(off.Items.Select(item => (item.Source, item.Ref)).Order().ToList(), on.Items.Select(item => (item.Source, item.Ref)).Order().ToList());
            Assert.Empty(on.Omitted);
        }
    }
}
