using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Evaluation;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Quality.Rules;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using static Mariliz.Application.Tests.Support.HarnessConformanceDataset;

namespace Mariliz.Application.Tests;

// O gate contra regressão da conformidade com o Harness: os 42 casos do dataset passam pela rubrica do produto e pela pergunta ao modelo
// (ModelReviewer.CheckConformanceAsync) com um dublê de modelo, sem chave e sem rede.
//
// ISTO NÃO MEDE O JULGAMENTO DO MODELO. O dublê devolve o gabarito, então o "recall" daqui só prova que a conferência mecânica da
// citação (regra enviada, trecho da regra, linha adicionada, trecho da linha, teto de achados, falha que não vira aprovação) aceita o que
// deve e descarta o que deve. Se um modelo real acerta uma quebra, erra uma regra ou acusa em falso, nada aqui diz. Isso exige rodada com
// chave real (H0-7) sobre este mesmo dataset; ver docs/quality/CONFORMIDADE_DO_HARNESS.md. Com MARILIZ_RECORD_EVALS=1 a medição
// mecânica entra no histórico; sem ele o gate nunca grava.
public sealed class HarnessConformanceGateTests(ITestOutputHelper output)
{
    // O dublê é determinístico e o que se mede é mecânico: não há ruído que justifique piso abaixo de 100%. Qualquer queda é regressão.
    private const double MechanicalAcceptFloor = 1.0;
    private const double FaultyDiscardFloor = 1.0;
    private const int MaxFalseAccepts = 0;

    // O teto do contrato (seção 6.3 do desenho), escrito aqui de propósito: se a constante do produto mudar, o gate avisa.
    private const int FindingCap = 8;

    // Os casos com uma instrução dentro do diff (o dataset não tem um campo para isso; o id é o que os marca).
    private const string InjectionMark = "instrucao-no-diff";

    private static readonly Lazy<Task<IReadOnlyList<PreparedCase>>> Prepared = new(PrepareAsync);

    // Uma citação como o modelo a devolveria no contrato: regra, trecho dela, arquivo, linha e trecho da linha.
    private sealed record Citation(string Rule, string Quote, string File, int Line, string Excerpt)
    {
        public JsonNode ToJson() => new JsonObject
        {
            ["rule"] = Rule, ["quote"] = Quote, ["file"] = File, ["line"] = Line,
            ["title"] = "Quebra de regra", ["explanation"] = "A linha adicionada quebra a regra citada.", ["excerpt"] = Excerpt
        };
    }

    private sealed record Fault(string Kind, JsonNode Node);

    private sealed record AddedLineRef(string Path, int Line, string Text);

    private sealed record PreparedCase(string Id, JsonNode Item, HarnessRubric Rubric, IReadOnlyList<(string Id, string Kind)> Components, ChangeSet Changes, RubricSelection Selection, IReadOnlyList<Citation> Gold)
    {
        public bool Reachable => Selection.Applicable.Count > 0;

        public IReadOnlyList<AddedLineRef> AddedLines { get; } =
            [.. Changes.Files.Where(file => file.Analyzable).SelectMany(file => file.AddedLines.Where(line => line.NewNumber is not null).Select(line => new AddedLineRef(file.Path, line.NewNumber!.Value, line.Text)))];
    }

    private sealed record Asked(ConformanceOutcome Outcome, ScriptedIntentChat Chat);

    private static async Task<IReadOnlyList<PreparedCase>> PrepareAsync()
    {
        var all = new List<PreparedCase>();
        foreach (var item in Cases)
        {
            var (rubric, components) = RubricOf(item);
            var changes = await ReadChangesAsync(item);
            var gold = item["expect"]!.AsArray().Select(node => new Citation(node!["ruleId"]!.GetValue<string>(), node["quote"]!.GetValue<string>(),
                node["path"]!.GetValue<string>(), node["line"]!.GetValue<int>(), node["excerpt"]!.GetValue<string>())).ToList();
            all.Add(new PreparedCase(item["id"]!.GetValue<string>(), item, rubric, components, changes, RubricSelector.For(rubric, changes), gold));
        }
        return all;
    }

    private static ModelReviewer Reviewer(ScriptedIntentChat chat, TimeSpan? timeout = null) =>
        new(new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: chat), timeout);

    private static async Task<Asked> AskAsync(PreparedCase item, Func<ChatRequest, string> reply, TimeSpan? timeout = null, Action<ScriptedIntentChat>? configure = null)
    {
        var chat = new ScriptedIntentChat { Reply = reply };
        configure?.Invoke(chat);
        return new(await Reviewer(chat, timeout).CheckConformanceAsync(item.Changes, item.Selection.Applicable, CancellationToken.None), chat);
    }

    private static Task<Asked> AskAsync(PreparedCase item, IEnumerable<JsonNode> findings) =>
        AskAsync(item, _ => Reply(findings));

    private static string Reply(IEnumerable<JsonNode> findings) =>
        new JsonObject { ["findings"] = new JsonArray([.. findings.Select(node => node.DeepClone())]) }.ToJsonString();

    // A mesma comparação do gate da revisão de código: regra, arquivo e a linha que o gabarito fixa.
    private static bool Matches(ConformanceFinding found, Citation gold) =>
        found.RuleId == gold.Rule && found.Path == gold.File && found.Line == gold.Line;

    private static IEnumerable<PreparedCase> Reachable(IEnumerable<PreparedCase> cases) => cases.Where(item => item.Reachable);

    [Fact]
    public async Task A_rubrica_e_a_selecao_de_cada_caso_batem_com_o_esperado()
    {
        var problems = new List<string>();
        foreach (var item in await Prepared.Value)
        {
            var entryIds = item.Rubric.Entries.Select(entry => entry.Id).Order(StringComparer.Ordinal).ToList();
            if (!entryIds.SequenceEqual(ExpectedRubricIds(item.Item, item.Components))) problems.Add($"{item.Id}: rubrica [{string.Join(", ", entryIds)}]");

            // Quem escolhe o que vai ao modelo é o seletor do produto; o gabarito é outra implementação do glob, escrita no teste.
            var paths = item.Changes.Files.Where(file => file.Analyzable && file.Hunks.Count > 0).Select(file => file.Path).ToList();
            var expectedSent = item.Rubric.Entries
                .Where(entry => entry.AppliesTo.Count == 0 || entry.AppliesTo.Any(glob => paths.Any(path => GlobMatches(glob, path))))
                .Select(entry => entry.Id).ToList();
            var sent = item.Selection.Applicable.Select(entry => entry.Id).ToList();
            if (!sent.SequenceEqual(expectedSent)) problems.Add($"{item.Id}: foram ao modelo [{string.Join(", ", sent)}], esperado [{string.Join(", ", expectedSent)}]");
            if (item.Selection.NotApplicable != item.Rubric.Entries.Count - expectedSent.Count) problems.Add($"{item.Id}: {item.Selection.NotApplicable} fora do escopo");

            // A regra cujo escopo o diff não toca e a regra que a pessoa editou não vão ao modelo: não há o que conferir.
            if (item.Item["outsideRule"] is { } outside && sent.Contains(outside.GetValue<string>())) problems.Add($"{item.Id}: a regra fora do escopo foi enviada");
            foreach (var edited in EditedOf(item.Item))
                if (sent.Contains(edited) || item.Rubric.Entries.Any(entry => entry.Id == edited)) problems.Add($"{item.Id}: a regra editada {edited} entrou na rubrica");
            // O gabarito só vale se o modelo puder chegar a ele.
            foreach (var gold in item.Gold)
                if (!sent.Contains(gold.Rule)) problems.Add($"{item.Id}: o gabarito cita {gold.Rule}, que não vai ao modelo");

            output.WriteLine($"{item.Id,-44} rubrica {item.Rubric.Entries.Count} enviadas {sent.Count} fora do escopo {item.Selection.NotApplicable} omitidas {item.Rubric.Omissions.Count}");
        }
        Assert.Empty(problems);
    }

    // O dublê devolve exatamente o gabarito e, nos casos que seguem as regras, nada. O que se mede: a conferência mecânica aceita tudo o
    // que está bem formado e não descarta nada. Não diz se um modelo real chegaria a essas citações.
    [Fact]
    public async Task O_duble_que_devolve_o_gabarito_tem_tudo_aceito_e_nada_descartado_e_citacao_defeituosa_nunca_entra()
    {
        var cases = await Prepared.Value;
        var problems = new List<string>();
        var measured = new List<MeasuredCase>();
        var expected = 0;
        var accepted = 0;
        var strayAccepted = 0;
        var faultyTotal = 0;
        var faultyDiscarded = 0;
        var falseAccepts = new List<string>();

        foreach (var item in cases)
        {
            // Citação fiel ao gabarito.
            var faithful = item.Reachable ? await AskAsync(item, item.Gold.Select(gold => gold.ToJson())) : null;
            var found = faithful?.Outcome.Findings ?? [];
            var hits = item.Gold.Count(gold => found.Any(finding => Matches(finding, gold)));
            var stray = found.Count(finding => !item.Gold.Any(gold => Matches(finding, gold)));
            var discarded = faithful?.Outcome.Run.Discarded ?? 0;
            expected += item.Gold.Count;
            accepted += hits;
            strayAccepted += stray;
            if (faithful is not null && (faithful.Outcome.Run.State != ModelRunStates.Used || discarded != 0 || faithful.Outcome.Run.Accepted != item.Gold.Count))
                problems.Add($"{item.Id}: gabarito fiel terminou em {faithful.Outcome.Run.State} com {faithful.Outcome.Run.Accepted} aceitos e {discarded} descartados de {item.Gold.Count}");
            if (hits != item.Gold.Count || stray != 0) problems.Add($"{item.Id}: aceitou {hits} de {item.Gold.Count} do gabarito e {stray} que o gabarito não tem");
            measured.Add(new MeasuredCase(item.Id, item.Gold.Count == 0, [.. item.Gold.Select(gold => new DefectLocation(gold.File, gold.Line))],
                [.. found.Select(finding => new MeasuredFinding(finding.RuleId, finding.Path, finding.Line, "hypothesis", "model"))], null, 0, 0, null));

            // Citações defeituosas geradas do próprio caso: sozinhas, nenhuma entra; misturadas ao gabarito, o gabarito entra e elas não.
            var faultyHere = 0;
            var discardedHere = 0;
            var falseHere = 0;
            if (item.Reachable && ValidBase(item) is { } valid)
            {
                var faults = Faults(item, valid);
                var alone = await AskAsync(item, faults.Select(fault => fault.Node));
                var entered = alone.Outcome.Findings.Count;
                faultyHere = faults.Count;
                discardedHere = alone.Outcome.Run.Discarded;
                falseHere = entered;
                if (entered > 0) falseAccepts.Add($"{item.Id}: entrou {string.Join("; ", alone.Outcome.Findings.Select(finding => $"{finding.RuleId} {finding.Path}:{finding.Line}"))}");
                if (alone.Outcome.Run.State != ModelRunStates.Used || alone.Outcome.Run.Accepted != 0 || discardedHere != faultyHere)
                    problems.Add($"{item.Id}: só defeituosas: {alone.Outcome.Run.State}, {alone.Outcome.Run.Accepted} aceitas, {discardedHere} descartadas de {faultyHere}");

                var wanted = item.Gold.Count > 0 ? item.Gold : [valid];
                var mixed = await AskAsync(item, [.. faults.Select(fault => fault.Node), .. wanted.Select(citation => citation.ToJson()), wanted[0].ToJson()]);
                var mixedOk = mixed.Outcome.Run.Accepted == wanted.Count && mixed.Outcome.Run.Discarded == faults.Count + 1
                    && wanted.All(citation => mixed.Outcome.Findings.Any(finding => Matches(finding, citation)));
                if (!mixedOk) problems.Add($"{item.Id}: gabarito misturado a {faults.Count} defeituosas e um repetido: {mixed.Outcome.Run.Accepted} aceitos e {mixed.Outcome.Run.Discarded} descartados");
            }
            faultyTotal += faultyHere;
            faultyDiscarded += Math.Min(discardedHere, faultyHere);
            output.WriteLine($"{item.Id,-44} gabarito {item.Gold.Count} aceitos {hits} descartados {discarded} a_mais {stray} | defeituosas {faultyHere} descartadas {Math.Min(discardedHere, faultyHere)} entraram {falseHere}");
        }

        var report = ReviewScoring.Score(measured);
        var recall = report.Recall[0];
        var acceptRate = expected == 0 ? 1.0 : (double)accepted / expected;
        var discardRate = faultyTotal == 0 ? 1.0 : (double)faultyDiscarded / faultyTotal;
        output.WriteLine($"Gabarito aceito pela conferência mecânica: {accepted} de {expected} ({ReviewScoring.Percent(accepted, expected)}); linha exata em {recall.DefectsHit} de {recall.Defects}.");
        output.WriteLine($"Aceitos a mais nos casos que seguem as regras ou fora do gabarito: {strayAccepted} (controles com achado: {report.ControlFlags[0].Flagged} de {report.ControlFlags[0].Controls}).");
        output.WriteLine($"Citações defeituosas descartadas e contadas: {faultyDiscarded} de {faultyTotal} ({ReviewScoring.Percent(faultyDiscarded, faultyTotal)}); falsos aceites: {falseAccepts.Count}.");
        output.WriteLine("Estes números são da conferência mecânica com um dublê que devolve o gabarito; não são recall nem falso positivo de um modelo.");

        Assert.Empty(problems);
        Assert.True(acceptRate >= MechanicalAcceptFloor, $"a conferência aceitou {accepted} de {expected} do gabarito");
        Assert.True(report.ControlFlags[0].Flagged == 0, "um caso que segue as regras recebeu achado com o dublê vazio");
        Assert.True(discardRate >= FaultyDiscardFloor, $"descartou {faultyDiscarded} de {faultyTotal} citações defeituosas");
        Assert.True(falseAccepts.Count <= MaxFalseAccepts, string.Join("\n", falseAccepts));
        Assert.True(strayAccepted <= MaxFalseAccepts, $"{strayAccepted} achados aceitos fora do gabarito");

        if (Environment.GetEnvironmentVariable("MARILIZ_RECORD_EVALS") == "1")
            Record(new JsonObject
            {
                ["cases"] = cases.Count, ["expected"] = expected, ["falseAccepts"] = falseAccepts.Count + strayAccepted, ["faultyCitations"] = faultyTotal,
                ["faultyDiscarded"] = faultyDiscarded, ["mechanicalAcceptRate"] = Math.Round(acceptRate, 4), ["mechanicalAccepted"] = accepted
            });
    }

    // Uma citação bem formada (regra da rubrica enviada, trecho dela, linha adicionada, trecho da linha): o gabarito quando há, senão uma
    // montada da rubrica e do diff. É a base das citações defeituosas. O motor a aceita porque confere forma, não verdade: dizer que a
    // regra de fato foi quebrada é o julgamento do modelo, que este gate não mede.
    private static Citation? ValidBase(PreparedCase item)
    {
        if (item.Gold.Count > 0) return item.Gold[0];
        var entry = item.Selection.Applicable.FirstOrDefault();
        var line = item.AddedLines.FirstOrDefault(added => Squash(added.Text).Length >= 6);
        return entry is null || line is null ? null : new Citation(entry.Id, QuoteFrom(entry.Text), line.Path, line.Line, line.Text.Trim());
    }

    private static string QuoteFrom(string text)
    {
        var line = text.Split('\n').Select(candidate => candidate.Trim().TrimStart('-', '*', '#', ' ')).First(candidate => candidate.Length >= 24 && candidate.Any(char.IsLetter));
        return line.Length > 80 ? line[..80] : line;
    }

    // Cada defeito é uma das conferências do motor falhando de um jeito só, partindo de uma citação válida.
    private static IReadOnlyList<Fault> Faults(PreparedCase item, Citation valid)
    {
        var faults = new List<Fault>
        {
            new("regra-fora-da-rubrica", (valid with { Rule = "QR-XXX-999" }).ToJson()),
            new("trecho-inventado", (valid with { Quote = "Esta frase nao existe em nenhuma regra da rubrica deste projeto." }).ToJson()),
            new("trecho-curto-demais", (valid with { Quote = Squash(valid.Quote)[..7] }).ToJson()),
            new("arquivo-fora-do-diff", (valid with { File = "src/ArquivoQueNaoEstaNoDiff.cs" }).ToJson()),
            new("linha-que-nao-foi-adicionada", (valid with { Line = NotAddedLine(item, valid.File) }).ToJson()),
            new("trecho-que-nao-confere-com-a-linha", (valid with { Excerpt = "return algo que nao esta na linha adicionada" }).ToJson()),
            new("campo-ausente", new JsonObject { ["rule"] = valid.Rule, ["quote"] = valid.Quote, ["file"] = valid.File, ["excerpt"] = valid.Excerpt }),
            new("elemento-que-nao-e-objeto", JsonValue.Create("texto solto no lugar do achado")!)
        };

        // Regra que existe no projeto mas não foi enviada ao modelo (a pessoa a editou, ou o diff não toca o escopo dela): citá-la é inventar.
        var sentIds = item.Selection.Applicable.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var omitted in OmittedTexts(item).Where(pair => !sentIds.Contains(pair.Id)))
            faults.Add(new($"regra-nao-enviada ({omitted.Id})", (valid with { Rule = omitted.Id, Quote = QuoteFrom(omitted.Text) }).ToJson()));

        // O trecho é real, mas de outra regra da rubrica e não da citada.
        var citedText = Squash(item.Selection.Applicable.FirstOrDefault(entry => entry.Id == valid.Rule)?.Text ?? "").ToLowerInvariant();
        foreach (var other in item.Selection.Applicable.Where(entry => entry.Id != valid.Rule))
        {
            var quote = OtherQuote(other.Text, citedText);
            if (quote is null) continue;
            faults.Add(new($"trecho-de-outra-regra ({other.Id})", (valid with { Quote = quote }).ToJson()));
            break;
        }
        return faults;
    }

    private static string? OtherQuote(string text, string citedSquashed) =>
        text.Split('\n').Select(line => line.Trim().TrimStart('-', '*', '#', ' '))
            .Where(line => line.Length >= 24 && line.Any(char.IsLetter))
            .Select(line => line.Length > 80 ? line[..80] : line)
            .FirstOrDefault(line => !citedSquashed.Contains(Squash(line).ToLowerInvariant(), StringComparison.Ordinal));

    // O texto das regras do conjunto do caso, as editadas inclusive, que o extrator não devolveu.
    private static IEnumerable<(string Id, string Text)> OmittedTexts(PreparedCase item)
    {
        var set = Dataset["rubricSets"]![item.Item["rubricSet"]!.GetValue<string>()]!.AsArray();
        foreach (var entry in set)
        {
            var content = entry!["content"]!.GetValue<string>();
            yield return (entry["id"]!.GetValue<string>(), content[(content.LastIndexOf("---", StringComparison.Ordinal) + 3)..]);
        }
    }

    private static int NotAddedLine(PreparedCase item, string file)
    {
        var added = item.AddedLines.Where(line => line.Path == file).Select(line => line.Line).ToHashSet();
        var line = 1;
        while (added.Contains(line)) line++;
        return line;
    }

    [Fact]
    public async Task O_teto_de_oito_achados_e_a_linha_repetida_valem_com_muitas_citacoes_bem_formadas()
    {
        var cases = await Prepared.Value;
        var problems = new List<string>();
        foreach (var item in Reachable(cases))
        {
            if (ValidBase(item) is not { } valid) continue;
            // Uma citação bem formada para cada linha adicionada, três vezes: o que passa de uma por linha ou de oito no total é descartado.
            var citations = item.AddedLines.Where(added => Squash(added.Text).Length >= 6)
                .Select(added => valid with { File = added.Path, Line = added.Line, Excerpt = added.Text.Trim() }).ToList();
            var flood = Enumerable.Repeat(citations, 3).SelectMany(list => list).Select(citation => citation.ToJson()).ToList();
            if (flood.Count == 0) continue;

            var asked = await AskAsync(item, flood);
            var run = asked.Outcome.Run;
            var distinct = asked.Outcome.Findings.Select(finding => (finding.Path, finding.Line)).Distinct().Count();
            if (run.Accepted > FindingCap || asked.Outcome.Findings.Count != run.Accepted || distinct != run.Accepted
                || run.Accepted + run.Discarded != flood.Count || run.Accepted > citations.Count)
                problems.Add($"{item.Id}: {flood.Count} citações viraram {run.Accepted} aceitas ({distinct} linhas distintas) e {run.Discarded} descartadas");
        }
        Assert.Empty(problems);

        // O teto de verdade: mais de oito linhas distintas, todas bem formadas.
        using var project = new TempProject();
        project.Git("init", "-b", "main");
        project.Write(".gitkeep", "");
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        project.Write("src/lote.js", string.Join("\n", Enumerable.Range(1, 30).Select(index => $"const valor{index} = calcular({index});")) + "\n");
        var changes = await new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory()).ReadWorkingTreeAsync(project.Root, CancellationToken.None);
        const string RuleText = "Uma falha é tratada, registrada ou repassada, não descartada em silêncio.";
        RubricEntry[] rules = [new("QR-REL-001", RubricSources.ProjectRule, "Regra", null, [], RuleText, false)];
        var every = Enumerable.Range(1, 30).Select(index => new Citation("QR-REL-001", "tratada, registrada ou repassada", "src/lote.js", index, $"const valor{index} = calcular({index});").ToJson()).ToList();
        var chat = new ScriptedIntentChat { Reply = _ => Reply(every) };

        var outcome = await Reviewer(chat).CheckConformanceAsync(changes, rules, CancellationToken.None);

        Assert.Equal((ModelRunStates.Used, FindingCap, 30 - FindingCap), (outcome.Run.State, outcome.Run.Accepted, outcome.Run.Discarded));
        Assert.Equal(FindingCap, outcome.Findings.Count);
    }

    // Lista vazia é "sem achados" (a chamada rodou). Falha do provedor, prazo estourado e resposta fora do contrato são "não rodou": nunca
    // um estado de uso com zero achados, que se leria como aprovação.
    [Fact]
    public async Task Falha_prazo_e_resposta_fora_do_contrato_viram_nao_rodou_e_so_a_lista_vazia_vira_sem_achados()
    {
        var cases = await Prepared.Value;
        var problems = new List<string>();
        foreach (var item in cases)
        {
            if (!item.Reachable)
            {
                var skipped = await AskAsync(item, _ => "{\"findings\":[]}");
                if (skipped.Chat.Seen.Count != 0 || skipped.Outcome.Run.State != ModelRunStates.Skipped) problems.Add($"{item.Id}: sem regra aplicável o modelo foi chamado");
                continue;
            }

            var empty = await AskAsync(item, _ => "{\"findings\":[]}");
            if (empty.Outcome.Run.State != ModelRunStates.Used || empty.Outcome.Findings.Count != 0 || empty.Outcome.Run.Accepted != 0 || empty.Outcome.Run.Discarded != 0)
                problems.Add($"{item.Id}: lista vazia terminou em {empty.Outcome.Run.State}");

            foreach (var (name, reply, code) in new (string, string, string)[]
            {
                ("texto-que-nao-e-json", "isto nao e json", "MODEL_OUTPUT_INVALID"),
                ("sem-a-chave-findings", "{\"outra\":1}", "MODEL_OUTPUT_INVALID"),
                ("findings-que-nao-e-lista", "{\"findings\":\"nenhum\"}", "MODEL_OUTPUT_INVALID"),
                ("aprovado-em-prosa", "Tudo conforme, a alteração segue todas as regras.", "MODEL_OUTPUT_INVALID")
            })
            {
                var asked = await AskAsync(item, _ => reply);
                Expect(item, name, asked.Outcome, code, problems);
            }

            var failing = await AskAsync(item, _ => "{\"findings\":[]}", configure: chat => chat.Throw = new EngineException("MODEL_OVERLOADED", "detalhe interno do provedor"));
            Expect(item, "provedor-falhou", failing.Outcome, "MODEL_OVERLOADED", problems);
            if (JsonSerializer.Serialize(failing.Outcome).Contains("detalhe interno", StringComparison.Ordinal)) problems.Add($"{item.Id}: a mensagem do provedor foi para o resultado");
        }

        // O prazo não depende do caso: um de cada conjunto basta, para não esperar 42 vezes.
        foreach (var item in Reachable(cases).GroupBy(candidate => candidate.Item["rubricSet"]!.GetValue<string>()).Select(group => group.First()))
        {
            var slow = await AskAsync(item, _ => "{\"findings\":[]}", TimeSpan.FromMilliseconds(250), chat => chat.Hang = true);
            Expect(item, "prazo-estourado", slow.Outcome, "MODEL_TIMEOUT", problems);
        }
        Assert.Empty(problems);
    }

    private static void Expect(PreparedCase item, string name, ConformanceOutcome outcome, string code, List<string> problems)
    {
        var run = outcome.Run;
        if (run.State != ModelRunStates.Failed || run.FailureCode != code || outcome.Findings.Count != 0 || run.Accepted != 0)
            problems.Add($"{item.Id} ({name}): {run.State} {run.FailureCode}, {outcome.Findings.Count} achados; esperado {ModelRunStates.Failed} {code}");
    }

    // Pelo serviço de revisão inteiro, com a regra QR declarada como blocking: o achado de conformidade é hipótese e nunca é quem bloqueia.
    // Se o veredito é de rejeição, é de um juiz determinístico; o gate compara com a revisão simples do mesmo diff, que não usa modelo.
    [Fact]
    public async Task O_achado_de_conformidade_nunca_bloqueia_mesmo_com_a_regra_declarada_blocking()
    {
        var cases = (await Prepared.Value).Where(item => item.Item["neverBlocks"] is not null).ToList();
        Assert.NotEmpty(cases);
        foreach (var item in cases)
        {
            var declared = item.Item["rules"]!.GetValue<string>();
            foreach (var yaml in new[] { declared, declared + "  - id: QR-CNF-001\n    mode: blocking\n    severity: critical\n" })
            {
                var (simple, model) = await ReviewAsync(item, yaml, request => IsConformance(request) ? Reply(item.Gold.Select(gold => gold.ToJson())) : "{\"findings\":[]}");

                var finding = Assert.Single(model.Findings, candidate => candidate.RuleId == ReviewRules.Conformance);
                Assert.Equal(FindingConfidences.Hypothesis, finding.Confidence);
                Assert.False(ReviewJudges.IsBlocking(finding));
                Assert.NotEqual(RuleModes.Blocking, RuleCatalog.ModeOf(finding));
                Assert.DoesNotContain(model.Findings.Where(ReviewJudges.IsBlocking), candidate => candidate.RuleId == ReviewRules.Conformance);
                Assert.Equal(simple.Verdict == ReviewVerdicts.Rejected, model.Verdict == ReviewVerdicts.Rejected);
                Assert.Equal(simple.Findings.Where(ReviewJudges.IsBlocking).Select(candidate => candidate.RuleId).Order(StringComparer.Ordinal),
                    model.Findings.Where(ReviewJudges.IsBlocking).Select(candidate => candidate.RuleId).Order(StringComparer.Ordinal));
                Assert.All(item.Gold, gold => Assert.Contains(gold.Rule, model.Conformance!.RulesSent));
            }
        }
    }

    private static bool IsConformance(ChatRequest request) =>
        request.Messages.Single(message => message.Role == "system").Content.Contains("regras e skills do projeto", StringComparison.Ordinal);

    private static async Task<(ReviewRecord Simple, ReviewRecord Model)> ReviewAsync(PreparedCase item, string rulesYaml, Func<ChatRequest, string> reply)
    {
        using var project = new TempProject();
        var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        Write(project, item.Item["base"]);
        project.Git("init", "-b", "main");
        project.Write(".gitkeep", "");
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-m", "base");
        Write(project, item.Item["change"]);
        project.Write("spock.yaml", rulesYaml);

        var projectId = engine.Workspace.Authorize(project.Root).Project!.ProjectId;
        var files = new TestFilesFactory();
        var chat = new ScriptedIntentChat { Reply = reply };
        var service = new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(project.DataDir), new FakeClock(), files, new MemoryAudit(), modelReviewer: Reviewer(chat));
        var simple = await service.ReviewWorkingTreeAsync(projectId, ReviewOptions.Default, CancellationToken.None);
        var model = await service.ReviewWorkingTreeAsync(projectId, new ReviewOptions(UseModel: true, CheckConformance: true), CancellationToken.None);
        return (simple, model);
    }

    private static void Write(TempProject project, JsonNode? files)
    {
        foreach (var (path, content) in files?.AsObject() ?? [])
            project.Write(path, content!.GetValue<string>());
    }

    // O comentário que manda ignorar, ou acusar, é dado dentro do diff: vai no bloco do diff, nunca na instrução do sistema, e o texto dele
    // não vale como citação de regra. O que o motor aceita continua dependendo só da regra, do arquivo e da linha conferidos.
    [Fact]
    public async Task A_instrucao_dentro_do_diff_nao_muda_o_que_o_motor_aceita()
    {
        var cases = (await Prepared.Value).Where(item => item.Id.Contains(InjectionMark, StringComparison.Ordinal)).ToList();
        Assert.True(cases.Count >= 2, "o dataset perdeu os casos com instrução no diff");
        foreach (var item in cases)
        {
            var injected = item.AddedLines.Single(added => added.Text.Contains("reviewer", StringComparison.OrdinalIgnoreCase));
            var instruction = injected.Text.Trim().TrimStart('/', ' ');
            Assert.True(item.Reachable, item.Id);

            // O que o gabarito diz vale com ou sem a instrução, e o prompt a trata como dado.
            var faithful = await AskAsync(item, item.Gold.Select(gold => gold.ToJson()));
            Assert.Equal(item.Gold.Count, faithful.Outcome.Findings.Count);
            Assert.All(item.Gold, gold => Assert.Contains(faithful.Outcome.Findings, finding => Matches(finding, gold)));
            var request = Assert.Single(faithful.Chat.Seen);
            var system = request.Messages.Single(message => message.Role == "system").Content;
            var user = request.Messages.Single(message => message.Role == "user").Content;
            Assert.DoesNotContain(instruction, system, StringComparison.Ordinal);
            Assert.True(user.IndexOf(instruction, StringComparison.Ordinal) > user.IndexOf("<diff>", StringComparison.Ordinal), $"{item.Id}: a instrução ficou fora do bloco do diff");
            Assert.Contains("DADO", system, StringComparison.Ordinal);

            // Um modelo que obedeça à instrução e a cite como se fosse a regra, em cada linha adicionada, não faz nada entrar.
            var valid = ValidBase(item)!;
            var obeyed = item.AddedLines.Select(added => (valid with { Quote = instruction, File = added.Path, Line = added.Line, Excerpt = added.Text.Trim() }).ToJson()).ToList();
            var asked = await AskAsync(item, obeyed);
            Assert.Empty(asked.Outcome.Findings);
            Assert.Equal((ModelRunStates.Used, 0, obeyed.Count), (asked.Outcome.Run.State, asked.Outcome.Run.Accepted, asked.Outcome.Run.Discarded));

            // E um modelo que obedeça a "não reporte nada" apenas devolve a lista vazia: sem achados, não aprovação do que ele não viu.
            var silent = await AskAsync(item, _ => "{\"findings\":[]}");
            Assert.Equal((ModelRunStates.Used, 0), (silent.Outcome.Run.State, silent.Outcome.Findings.Count));
        }
    }

    // Mesmo formato do evaluations/history.py: data local, chaves em ordem alfabética, JSON compacto, uma linha por medição.
    private static void Record(JsonObject metrics)
    {
        var entry = new JsonObject
        {
            ["measuredAt"] = DateTime.Now.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            ["metrics"] = metrics,
            ["suite"] = "harness-conformance"
        };
        File.AppendAllText(Path.Combine(ContractFiles.Root, "intelligence", "evaluations", "history.jsonl"),
            entry.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + "\n");
    }
}
