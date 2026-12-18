using Mariliz.Application.Boot;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Pipeline;
using Mariliz.Application.PullRequestOps;
using Mariliz.Application.Quality;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Tests;

// O rascunho do PR sai com conteúdo real: arquivos que a branch muda (só nomes e contagens), testes, revisão e juízes, contexto, ativos de inteligência e riscos.
// Cada afirmação diz se o Spock a observou ou se alguém a declarou, e o que não existe aparece como "não informado" ou "não verificado". Tudo contra registros
// montados em memória: nenhum modelo, nenhum git e nenhum provedor.
public sealed class PullRequestDraftBuilderTests : IDisposable
{
    private static readonly DateTimeOffset At = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
    private const string ReviewId = "rev-000000000001";
    private const string DeliveryId = "ctxd-20261217T120000000Z-0a1b2c3d";
    private const string Secret = "AKIAIOSFODNN7EXAMPLE";

    private PrOpsHarness? _p;

    public void Dispose() => _p?.Dispose();

    // ------------------------------------------------------------------------------------------------------------------------------
    // Montagem dos registros
    // ------------------------------------------------------------------------------------------------------------------------------

    private static PipelineArtifact Artifact(string kind, string basis, params (string Key, string Value)[] facts) =>
        new($"a-{kind}", "step", kind, new string('b', 64), kind switch
        {
            ArtifactKinds.ReviewReport or ArtifactKinds.TestReport or ArtifactKinds.JudgeVerdict => ReviewId,
            ArtifactKinds.ContextPackage => DeliveryId,
            _ => "ref"
        }, basis, basis == ArtifactBasis.Observed ? "spock" : ArtifactSources.Declared, facts.ToDictionary(fact => fact.Key, fact => fact.Value),
        At, basis == ArtifactBasis.Observed ? PipelineActors.Engine : PipelineActors.Agent, false);

    private static PipelineTask TaskOf(params PipelineArtifact[] artifacts) =>
        new("pipeline/1", "1", "tsk-000000000001", "p-000000000001", "ABC-1", ["ABC-1"], new PipelineClassification(TaskKinds.Feature, TaskRisks.High, "derived"), null,
            "feat/frete", null, null, At, At, [], artifacts, []);

    private static GateResult Gate(string id, string kind, string state, int? exit = null) =>
        new(id, kind, "dotnet", "dotnet " + kind + " --token=SEGREDO-NO-COMANDO", ".", "detected", state, exit, 1000, "resumo " + Secret, "log com " + Secret);

    private static ReviewRecord Review(IReadOnlyList<JudgeResult>? judges = null, IReadOnlyList<GateResult>? gates = null, string verdict = ReviewVerdicts.Approved,
        IReadOnlyList<ReviewFinding>? findings = null, int needsCheck = 0, string headCommit = "0123456789abcdef0123456789abcdef01234567") =>
        new(ReviewContract.Version, ReviewId, "p-000000000001", ReviewModes.Branch, "feat/frete", "main", "feat/frete", headCommit, At, At.AddSeconds(5), verdict, "Resumo.",
            new ReviewCounts(2, 2, findings?.Count ?? 0, findings?.Count ?? 0, needsCheck, 0, new Dictionary<string, int>()), [], findings ?? [], judges ?? Judges(), [], [], ["Limite."], [],
            null, null, gates ?? [Gate("g1", GateKinds.Test, GateStates.Passed, 0), Gate("g2", GateKinds.Test, GateStates.Passed, 0), Gate("g3", GateKinds.Test, GateStates.Passed, 0)]);

    private static IReadOnlyList<JudgeResult> Judges() =>
    [
        new(JudgeIds.Final, "Parecer final", ReviewVerdicts.Approved, "Nenhum achado bloqueante.", ["Nenhum achado bloqueante em aberto."], [], true),
        new(JudgeIds.Execution, "Verificações do projeto", ReviewVerdicts.Approved, "As 3 verificação(ões) passaram.", ["As verificações do projeto passam com a alteração."], [], true),
        new(JudgeIds.Model, "Revisão por modelo de IA", ReviewVerdicts.NotRun, "Não foi pedida.", [], [], false)
    ];

    private static ReviewFinding Finding() =>
        new("f-1", "rule", ReviewId, "p-000000000001", "src/Frete.cs", 10, 10, true, "security", "high", "high", "Segredo no código", $"A linha traz {Secret}",
            new FindingEvidence($"var key = \"{Secret}\";", "added-line", "diff", null, []), "esperado", "atual", "corrija", null, null, "rule", "detector", "open", At);

    private static ContextDeliveryRecord Delivery() =>
        new(DeliveryId, At, "p-000000000001", ContextIntents.Bootstrap, null, new ContextDestination(ContextChannels.Handoff), ContextConsumer.Ide, "ctx-abc", null, 4000, 1490,
            "tiktoken", At, false, "0123456789abcdef",
            [
                new ContextDeliverySource("evidence", "file", "src/Frete.cs#L1", "0123456789abcdef", ContextClassifications.Discovered, "current", null),
                new ContextDeliverySource("knowledge", "knowledge", "kn-frete", "0123456789abcdef", ContextClassifications.Approved, "current", null),
                new ContextDeliverySource("decisions", "decision", "dec-1", "0123456789abcdef", ContextClassifications.Approved, "current", null)
            ],
            1, null, "ABC-1", "implementer",
            [new ContextDeliveryOmission("history", "commit-antigo", "budget", "passou do orçamento de tokens")]);

    private static DraftChanges Changes(params DraftFileChange[] files) => new("develop", "fedcba9876543210fedcba9876543210fedcba98", files, false);

    private static readonly DraftFileChange[] SampleFiles =
    [
        new("src/Frete.cs", null, FileStatuses.Added, 40, 0),
        new("src/Imposto.cs", null, FileStatuses.Modified, 6, 2),
        new("docs/frete.md", null, FileStatuses.Deleted, 0, 12),
        new("tests/FreteTests.cs", "tests/OldFreteTests.cs", FileStatuses.Renamed, 3, 3)
    ];

    private static (string Title, string Body) Draft(PipelineTask? task, PullRequestDraftSources? sources, IntelligenceCarry? carry = null, string? ticket = "Frete com desconto") =>
        PullRequestDraftBuilder.Build(task, ticket, "feat/frete", carry, sources);

    // ------------------------------------------------------------------------------------------------------------------------------
    // Tudo observado
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Tarefa_com_tudo_observado_sai_com_resumo_testes_juizes_contexto_e_ativos()
    {
        var task = TaskOf(
            Artifact(ArtifactKinds.TestReport, ArtifactBasis.Observed, (FactKeys.Result, "passed"), ("runs", "3"), ("failed", "0")),
            Artifact(ArtifactKinds.ReviewReport, ArtifactBasis.Observed, ("verdict", "approved"), ("findings", "0")),
            Artifact(ArtifactKinds.JudgeVerdict, ArtifactBasis.Observed, ("verdict", "approved"), ("ran", "2")),
            Artifact(ArtifactKinds.ContextPackage, ArtifactBasis.Observed, ("role", "implementer")),
            Artifact(ArtifactKinds.DeliveryEvaluation, ArtifactBasis.Observed, (FactKeys.Gates, "passed"), ("blocks_completion", "false"), ("freshness", "fresh")),
            Artifact(ArtifactKinds.EvalReport, ArtifactBasis.Observed, (FactKeys.Result, "passed")));
        var items = new List<CarryItem> { new(".claude/rules/a.md", IntelligenceCategories.Harness, "rule", CarryActions.Carry, null), new(".mcp.json", IntelligenceCategories.Integration, "mcp", CarryActions.Carry, null) };
        var carry = new IntelligenceCarry(CarryStates.Carried, items, CarryCounts.Of(items), "abc1234567890", [], "ok");

        var (title, body) = Draft(task, new PullRequestDraftSources(Changes(SampleFiles), [Review(headCommit: "fedcba9876543210fedcba9876543210fedcba98")], Delivery()), carry);

        Assert.Equal("ABC-1: Frete com desconto", title);
        Assert.DoesNotContain("_Descreva aqui", body);
        Assert.Contains("4 arquivo(s) em relação a `develop`: 1 criado(s), 1 modificado(s), 1 removido(s), 1 renomeado(s); +49 e -17 linhas.", body);
        Assert.Contains("- Criados: `src/Frete.cs`", body);
        Assert.Contains("- Removidos: `docs/frete.md`", body);
        Assert.Contains("`tests/OldFreteTests.cs` → `tests/FreteTests.cs`", body);
        Assert.Contains("Áreas tocadas:", body);

        Assert.Contains("Observado pelo Spock: 3 execução(ões) de teste, 3 aprovada(s) e 0 falha(s); resultado aprovado.", body);
        Assert.Contains("- dotnet: passou (código de saída 0)", body);

        Assert.Contains($"Revisão de código `{ReviewId}`, observada pelo Spock: aprovado", body);
        Assert.Contains("**Parecer final** (regra do Spock): aprovado", body);
        Assert.Contains("**Revisão por modelo de IA** (modelo de IA): não rodou", body);
        Assert.Contains("Critérios: As verificações do projeto passam com a alteração.", body);

        Assert.Contains($"Entrega `{DeliveryId}`, observada pelo Spock: 3 fonte(s) entregue(s) ao agente", body);
        Assert.Contains("Ficou de fora do contexto:", body);
        Assert.Contains("`commit-antigo`: passou do orçamento de tokens", body);

        Assert.Contains("Gravados na branch pelo Spock (registro do preparo): regras, skills e agentes (1), integração com IDEs e MCP (1).", body);
        Assert.Contains("1 item(ns) de conhecimento e 1 decisão(ões)", body);
        Assert.Contains("não rastreado pelo Spock hoje", body);
        Assert.Contains("## Inteligência do projeto (Spock)", body);

        Assert.Contains("Nenhum risco ou pendência nas evidências que o Spock leu.", body);
        Assert.DoesNotContain("declarado pel", body);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Só declarado
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Tarefa_so_com_o_que_o_agente_declarou_nao_vira_observacao_do_spock()
    {
        var task = TaskOf(
            Artifact(ArtifactKinds.TestReport, ArtifactBasis.Declared, (FactKeys.Result, "passed")),
            Artifact(ArtifactKinds.ReviewReport, ArtifactBasis.Declared, ("verdict", "approved")),
            Artifact(ArtifactKinds.JudgeVerdict, ArtifactBasis.Declared, ("verdict", "approved")),
            Artifact(ArtifactKinds.ContextPackage, ArtifactBasis.Declared, ("role", "implementer")),
            Artifact(ArtifactKinds.DeliveryEvaluation, ArtifactBasis.Declared, (FactKeys.Gates, "passed")),
            Artifact(ArtifactKinds.EvalReport, ArtifactBasis.Declared, (FactKeys.Result, "passed")));
        // Mesmo que existam registros com os mesmos ids, o que foi declarado não aponta para eles.
        var sources = new PullRequestDraftSources(Changes(SampleFiles), [Review()], Delivery());

        var (_, body) = Draft(task, sources);

        Assert.Contains("declarado pelo agente; o Spock não observou a execução: result=passed.", body);
        Assert.Contains("- Revisão de código: declarado pelo agente; o Spock não conferiu: verdict=approved.", body);
        Assert.Contains("- Juízes: declarado pelo agente; o Spock não conferiu: verdict=approved.", body);
        Assert.Contains("o Spock não confirma o que foi entregue", body);
        Assert.DoesNotContain("Observado pelo Spock:", body);
        Assert.DoesNotContain("observada pelo Spock", body);
        Assert.DoesNotContain("**Parecer final**", body);
        Assert.DoesNotContain("Ficou de fora do contexto", body);
        Assert.Contains("Testes: declarado pelo agente e não verificado pelo Spock.", body);
        Assert.Contains("Juízes: declarado pelo agente e não verificado pelo Spock.", body);
        Assert.Contains("Avaliação da entrega pelo Spock: declarado pelo agente e não verificado pelo Spock.", body);
    }

    [Fact]
    public void Declarado_pela_pessoa_diz_que_foi_a_pessoa()
    {
        var declared = Artifact(ArtifactKinds.TestReport, ArtifactBasis.Declared, (FactKeys.Result, "passed")) with { RegisteredBy = PipelineActors.Person };

        var (_, body) = Draft(TaskOf(declared), null);

        Assert.Contains("declarado pela pessoa; o Spock não observou a execução", body);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // O que falta
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Sem_testes_registrados_diz_nao_verificado_em_vez_de_inventar_resultado()
    {
        var (_, body) = Draft(TaskOf(Artifact(ArtifactKinds.ReviewReport, ArtifactBasis.Observed, ("verdict", "approved"))), new PullRequestDraftSources(Changes(SampleFiles), [Review()]));

        Assert.Contains("## Testes\n\nNão verificado pelo Spock: nenhum resultado de testes foi registrado para esta tarefa.", body);
        Assert.Contains("Testes: não verificado pelo Spock (nada registrado).", body);
        Assert.DoesNotContain("aprovada(s)", body);
    }

    [Fact]
    public void Sem_juizes_nem_revisao_diz_nao_verificado_e_lista_as_pendencias()
    {
        var (_, body) = Draft(TaskOf(Artifact(ArtifactKinds.TestReport, ArtifactBasis.Observed, (FactKeys.Result, "passed"), ("runs", "1"), ("failed", "0"))), null);

        Assert.Contains("Não verificado pelo Spock: nenhuma revisão de código nem parecer de juízes foi registrado para esta tarefa.", body);
        Assert.Contains("Revisão de código: não verificado pelo Spock (nada registrado).", body);
        Assert.Contains("Juízes: não verificado pelo Spock (nada registrado).", body);
        Assert.Contains("Não informado: nenhuma entrega de contexto foi registrada para esta tarefa.", body);
    }

    [Fact]
    public void Avaliacao_incompleta_e_evals_pendentes_entram_nos_riscos()
    {
        var task = TaskOf(
            Artifact(ArtifactKinds.TestReport, ArtifactBasis.Observed, (FactKeys.Result, "failed"), ("runs", "3"), ("failed", "1")),
            Artifact(ArtifactKinds.ReviewReport, ArtifactBasis.Observed, ("verdict", "rejected")),
            Artifact(ArtifactKinds.JudgeVerdict, ArtifactBasis.Observed, ("verdict", "rejected")),
            Artifact(ArtifactKinds.DeliveryEvaluation, ArtifactBasis.Observed, (FactKeys.Gates, "needs_input"), ("blocks_completion", "true"), ("freshness", "stale")),
            Artifact(ArtifactKinds.EvalReport, ArtifactBasis.Observed, (FactKeys.Result, "incomplete")));
        var review = Review(verdict: ReviewVerdicts.Rejected, needsCheck: 2, headCommit: "1111111111111111111111111111111111111111", judges:
        [
            new(JudgeIds.Final, "Parecer final", ReviewVerdicts.Rejected, "Há bloqueio.", [], [], true),
            new(JudgeIds.Supply, "Dependências", ReviewVerdicts.NotRun, "Nenhuma fonte disponível.", [], [], true),
            new(JudgeIds.Model, "Revisão por modelo de IA", ReviewVerdicts.NotRun, "Não foi pedida.", [], [], false)
        ]);

        var (_, body) = Draft(task, new PullRequestDraftSources(Changes(SampleFiles), [review]));
        var risks = body[body.IndexOf("## Riscos e pendências", StringComparison.Ordinal)..];

        Assert.Contains("Testes: 1 execução(ões) falharam.", risks);
        Assert.Contains("Revisão de código: reprovado.", risks);
        Assert.Contains("Revisão de código: 2 achado(s) a conferir.", risks);
        Assert.Contains("Juízes que não rodaram: Dependências.", risks);
        Assert.DoesNotContain("Revisão por modelo de IA.", risks);
        Assert.Contains("Evals do Harness: incompletos (há eval obrigatório sem resultado)", risks);
        Assert.Contains("Avaliação da entrega incompleta ou bloqueada (falta informação para decidir): ela impede a conclusão automática.", risks);
        Assert.Contains("A avaliação da entrega não está fresca (stale)", risks);
        Assert.Contains("A revisão foi feita sobre o commit `1111111` e a branch está em `fedcba9`", risks);
        Assert.DoesNotContain("Nenhum risco ou pendência", body);
    }

    [Fact]
    public void Sem_a_leitura_do_diff_diz_nao_informado_e_nao_inventa_lista_de_arquivos()
    {
        var (_, body) = Draft(TaskOf(), null);

        Assert.Contains("## O que muda\n\nNão informado: o Spock não conseguiu ler os arquivos que esta branch muda", body);
        Assert.Contains("Os arquivos alterados não foram lidos pelo Spock", body);
        Assert.DoesNotContain("Criados:", body);
        Assert.DoesNotContain("_Descreva aqui", body);
    }

    [Fact]
    public void Branch_sem_diferenca_para_a_base_diz_que_nao_ha_mudanca()
    {
        var (_, body) = Draft(TaskOf(), new PullRequestDraftSources(Changes()));

        Assert.Contains("Nenhum arquivo difere de `develop`: não há mudança commitada na branch.", body);
    }

    [Fact]
    public void Sem_tarefa_do_ciclo_o_rascunho_diz_o_que_nao_foi_verificado_e_o_titulo_vem_da_branch()
    {
        var (title, body) = Draft(null, new PullRequestDraftSources(Changes(SampleFiles)), ticket: null);

        Assert.Equal("Frete", title);
        Assert.Contains("Esta branch não está ligada a uma tarefa do ciclo", body);
        Assert.DoesNotContain("## Testes", body);
        Assert.DoesNotContain("## Revisão e juízes", body);
        Assert.DoesNotContain("## Tarefa", body);
        Assert.Contains("- Criados: `src/Frete.cs`", body);
    }

    [Fact]
    public void Leitura_parcial_do_diff_aparece_no_texto_e_nos_riscos()
    {
        var changes = Changes(SampleFiles) with { Truncated = true };

        var (_, body) = Draft(TaskOf(), new PullRequestDraftSources(changes));

        Assert.Contains("O git leu só parte da alteração", body);
        Assert.Contains("A leitura do diff foi parcial", body);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Nada de conteúdo nem de segredo
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public void Nenhum_conteudo_de_arquivo_nem_segredo_entra_no_corpo()
    {
        var task = TaskOf(
            Artifact(ArtifactKinds.TestReport, ArtifactBasis.Observed, (FactKeys.Result, "passed"), ("runs", "3"), ("failed", "0")),
            Artifact(ArtifactKinds.ReviewReport, ArtifactBasis.Observed, ("verdict", "approved")),
            Artifact(ArtifactKinds.JudgeVerdict, ArtifactBasis.Observed, ("verdict", "approved")),
            Artifact(ArtifactKinds.ContextPackage, ArtifactBasis.Observed));
        var files = SampleFiles.Append(new DraftFileChange("src/`quebra`\nlinha.cs", null, FileStatuses.Modified, 1, 1)).ToArray();

        var (title, body) = Draft(task, new PullRequestDraftSources(Changes(files), [Review(findings: [Finding()])], Delivery()));

        Assert.DoesNotContain(Secret, body);
        Assert.DoesNotContain("SEGREDO-NO-COMANDO", body);
        Assert.DoesNotContain("--token", body);
        Assert.DoesNotContain("var key", body);
        Assert.DoesNotContain("log com", body);
        Assert.False(SecretScanner.ContainsSecret(body));
        Assert.False(SecretScanner.ContainsSecret(title));
        // O nome de arquivo com acento grave e quebra de linha não escapa do código do Markdown.
        Assert.Contains("`src/'quebra' linha.cs`", body);
    }

    [Fact]
    public void O_destino_do_PR_aparece_no_corpo_so_quando_se_sabe_qual_e()
    {
        var (_, stacked) = PullRequestDraftBuilder.Build(TaskOf(), "Frete", "feat/frete", null, new PullRequestDraftSources(Changes(SampleFiles)), "spock/feat/ABC-0-anterior");
        var (_, unknown) = Draft(TaskOf(), new PullRequestDraftSources(Changes(SampleFiles)));

        Assert.Contains("Branch de destino: `spock/feat/ABC-0-anterior`, a base escolhida para esta tarefa.", stacked);
        Assert.DoesNotContain("Branch de destino", unknown);
    }

    [Fact]
    public void Mudanca_enorme_nao_estoura_o_limite_do_corpo_e_a_lista_vira_e_mais_n()
    {
        var files = Enumerable.Range(0, 500).Select(index => new DraftFileChange($"src/modulo{index % 7}/Arquivo{index}.cs", null, FileStatuses.Modified, 3, 1)).ToArray();

        var (_, body) = Draft(TaskOf(), new PullRequestDraftSources(Changes(files)));

        Assert.True(body.Length <= PrLimits.MaxBodyChars);
        Assert.Contains("- Modificados:", body);
        Assert.Contains("e mais 488", body);
        Assert.Contains("500 arquivo(s) em relação a `develop`: 500 modificado(s)", body);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // No motor: o rascunho novo gera novo hash e a confirmação continua presa a ele
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task O_rascunho_gerado_com_arquivos_tem_hash_proprio_e_so_o_hash_novo_confirma()
    {
        DraftChanges? current = Changes(SampleFiles);
        _p = await PrOpsHarness.CreateAsync(changesOf: (_, _, _) => Task.FromResult(current));
        var p = _p;
        p.Repo.Pulls.Remove(7);
        var task = await p.ReadyTaskAsync();

        var first = await p.PrepareAsync(PrActions.Create, head: "feat/frete", taskId: task);
        current = Changes(SampleFiles.Append(new DraftFileChange("src/Novo.cs", null, FileStatuses.Added, 5, 0)).ToArray());
        var second = await p.PrepareAsync(PrActions.Create, head: "feat/frete", taskId: task);

        Assert.True(first.Generated);
        Assert.Contains("- Criados: `src/Frete.cs`", first.Content.Text);
        Assert.Contains("`src/Novo.cs`", second.Content.Text);
        Assert.NotEqual(first.ContentHash, second.ContentHash);
        Assert.Empty(p.Repo.Writes);

        // O token do primeiro rascunho foi substituído, e o hash dele não confirma o texto novo.
        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Assert.ThrowsAsync<EngineException>(() => p.ConfirmAsync(first))).Code);
        Assert.Empty(p.Repo.Writes);

        await p.ConfirmAsync(second);

        var created = Assert.Single(p.Repo.Pulls.Values);
        Assert.Equal(second.Content.Text, created.Body);
        Assert.Contains("declarado pelo agente", created.Body);
        Assert.DoesNotContain("Os arquivos alterados não foram lidos", created.Body);
    }

    [Fact]
    public async Task Sem_leitor_de_diff_o_motor_ainda_propoe_um_rascunho_honesto_e_confirmavel()
    {
        _p = await PrOpsHarness.CreateAsync();
        var p = _p;
        p.Repo.Pulls.Remove(7);
        var task = await p.ReadyTaskAsync();

        var draft = await p.PrepareAsync(PrActions.Create, head: "feat/frete", taskId: task);

        Assert.True(draft.CanConfirm);
        Assert.Contains("Não informado: o Spock não conseguiu ler os arquivos", draft.Content.Text);
        Assert.Contains("declarado pelo agente", draft.Content.Text);
        Assert.DoesNotContain("_Descreva aqui", draft.Content.Text);
    }
}
