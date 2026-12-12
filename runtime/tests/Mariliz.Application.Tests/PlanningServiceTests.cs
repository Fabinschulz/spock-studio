using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Planning;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;
using Mariliz.Infrastructure.Planning;

namespace Mariliz.Application.Tests;

// EP-3: o planejamento contra o projeto de verdade (git e arquivos reais), o índice simulado e o store em disco. O que se prova aqui é o que o
// motor leu e gravou; o índice é um dublê (o real é o do aplicativo, que o teste não monta).
public sealed class PlanningServiceTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;
    private readonly FakeClock _clock = new();
    private readonly FilePlanStore _store;

    public PlanningServiceTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FilePlanStore(_project.DataDir);
    }

    public void Dispose() => _project.Dispose();

    private PlanningService Service(IKnowledgeSearchRuntime? index = null) =>
        new(_workspace, new ProjectPlanningSignals(_workspace, new TestFilesFactory(), new SystemProcessRunner(),
            index is null ? null : new ProjectIndexSearch(new TestFilesFactory(), new FileDecisionStore(_project.DataDir), index, _project.DataDir)), _store, _clock);

    private void InitGit()
    {
        _project.Git("init", "-b", "main");
        _project.Write("README.md", "oi\n");
        _project.Git("-c", "core.autocrlf=false", "add", "-A");
        _project.Git("-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "commit", "-q", "-m", "base");
    }

    private static PlanItemInput Item(string key, string text = PlanningAnalyzerTests.Criteria, IReadOnlyList<PlanLinkInput>? links = null) =>
        PlanningAnalyzerTests.Item(key, text, links: links);

    private static PlanInput Input(params PlanItemInput[] items) => new([.. items.OrderBy(item => item.Key, StringComparer.Ordinal)], new PlanOptions(2, []));

    private string PlanFile(string planId, int version) => Path.Combine(_project.DataDir, "projects", _projectId, "planning", planId, $"v{version:D4}.json");

    private static async Task<EngineException> Refused(Func<Task> action) => await Assert.ThrowsAsync<EngineException>(action);

    [Fact]
    public async Task Le_do_projeto_o_que_o_texto_cita_aponta_o_que_nao_existe_e_o_git_da_o_isolamento()
    {
        InitGit();
        _project.Write("src/Billing/Invoice.cs", "class Invoice {}\n");
        _project.Write("web/Checkout/Cart.tsx", "export const Cart = 1;\n");

        var outcome = await Service().AnalyzeAsync(_projectId, Input(
            Item("ABC-1", PlanningAnalyzerTests.Criteria + "\nMexe em `src/Billing/Invoice.cs` e em src/Billing/Missing.cs."),
            Item("ABC-2", PlanningAnalyzerTests.Criteria + "\nMexe em web\\Checkout\\Cart.tsx.")), null, null, CancellationToken.None);

        var content = outcome.Plan.Content;
        Assert.True(outcome.Created);
        var first = content.Items.Single(item => item.Key == "ABC-1");
        Assert.Equal(["src/Billing/Invoice.cs"], first.Files.Cited);
        Assert.Equal(["src/Billing/Missing.cs"], first.Files.CitedMissing);
        Assert.Contains(first.Risks, risk => risk.Kind == RiskKinds.CitedMissing);
        Assert.Equal(["web/Checkout/Cart.tsx"], content.Items.Single(item => item.Key == "ABC-2").Files.Cited);
        Assert.True(content.Schedule.Isolation.Available);
        var step = Assert.Single(content.Schedule.Steps);
        Assert.Equal(StepModes.Parallel, step.Mode);
        Assert.False(content.Code.Indexed);
        Assert.Contains(content.Limitations, limit => limit.Contains("índice do projeto não está disponível", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pasta_sem_git_nao_tem_isolamento_e_nada_vai_em_paralelo()
    {
        _project.Write("src/A/a.cs", "class A {}\n");
        _project.Write("src/B/b.cs", "class B {}\n");

        var outcome = await Service().AnalyzeAsync(_projectId, Input(
            Item("ABC-1", PlanningAnalyzerTests.Criteria + "\nEm src/A/a.cs."), Item("ABC-2", PlanningAnalyzerTests.Criteria + "\nEm src/B/b.cs.")), null, null, CancellationToken.None);

        var schedule = outcome.Plan.Content.Schedule;
        Assert.False(schedule.Isolation.Available);
        Assert.Equal(2, schedule.Steps.Count);
        Assert.All(schedule.Steps, step => Assert.Equal(StepModes.Sequence, step.Mode));
    }

    [Fact]
    public async Task Caminho_que_as_regras_de_conhecimento_nao_deixam_ler_nao_aparece_no_plano()
    {
        InitGit();
        _project.Write(".env", "SEGREDO=1\n");
        _project.Write("src/ok/ok.cs", "class Ok {}\n");

        var outcome = await Service().AnalyzeAsync(_projectId, Input(Item("ABC-1", PlanningAnalyzerTests.Criteria + "\nLer config/.env e src/ok/ok.cs.")), null, null, CancellationToken.None);

        var files = outcome.Plan.Content.Items[0].Files;
        Assert.Equal(["src/ok/ok.cs"], files.Cited);
        Assert.DoesNotContain(".env", string.Join(' ', files.Cited));
    }

    [Fact]
    public async Task Com_indice_os_arquivos_provaveis_entram_como_palpite_e_o_arquivo_igual_vira_conflito_inferido()
    {
        InitGit();
        _project.Write("src/Frete/Frete.cs", "class Frete {}\n");
        _project.Write("src/Auth/Auth.cs", "class Auth {}\n");
        var index = new QueryIndex(_project, ("frete", ["src/Frete/Frete.cs"]), ("login", ["src/Auth/Auth.cs"]));

        var outcome = await Service(index).AnalyzeAsync(_projectId, Input(
            Item("ABC-1", PlanningAnalyzerTests.Criteria + "\nCalcular o frete do carrinho."),
            Item("ABC-2", PlanningAnalyzerTests.Criteria + "\nMostrar o frete na tela."),
            Item("ABC-3", PlanningAnalyzerTests.Criteria + "\nCorrigir o login.")), null, null, CancellationToken.None);

        var content = outcome.Plan.Content;
        Assert.True(content.Code.Indexed);
        Assert.Equal(["src/Frete/Frete.cs"], content.Items.Single(item => item.Key == "ABC-1").Files.Probable);
        Assert.Equal(PlanClasses.Conflicting, content.Items.Single(item => item.Key == "ABC-1").Classification);
        Assert.Equal(PlanClasses.Independent, content.Items.Single(item => item.Key == "ABC-3").Classification);
        var conflict = Assert.Single(content.Edges);
        Assert.Equal(EvidenceBasis.Inferred, conflict.Evidence[0].Basis);
        // ABC-3 anda sozinha na primeira etapa com uma das conflitantes; a outra conflitante espera.
        Assert.Equal([2, 1], content.Schedule.Steps.Select(step => step.Items.Count));
        Assert.DoesNotContain(content.Schedule.Steps, step => step.Items.Contains("ABC-1") && step.Items.Contains("ABC-2"));
    }

    [Fact]
    public async Task Indice_que_responde_nao_montado_deixa_o_plano_sair_com_a_limitacao()
    {
        InitGit();
        _project.Write("src/A/a.cs", "class A {}\n");

        var outcome = await Service(new QueryIndex(_project) { Indexed = false }).AnalyzeAsync(_projectId, Input(
            Item("ABC-1", PlanningAnalyzerTests.Criteria + "\nEm src/A/a.cs.")), null, null, CancellationToken.None);

        var content = outcome.Plan.Content;
        Assert.False(content.Code.Indexed);
        Assert.Contains(content.Code.Limitations, limit => limit.Contains("ainda não foi montado", StringComparison.Ordinal));
        Assert.Equal(["src/A/a.cs"], content.Items[0].Files.Cited);
        Assert.Empty(content.Items[0].Files.Probable);
    }

    [Fact]
    public async Task Indice_que_falha_no_meio_nao_derruba_o_plano()
    {
        InitGit();
        var outcome = await Service(new QueryIndex(_project) { Fail = true }).AnalyzeAsync(_projectId, Input(Item("ABC-1")), null, null, CancellationToken.None);

        Assert.False(outcome.Plan.Content.Code.Indexed);
        Assert.Contains(outcome.Plan.Content.Code.Limitations, limit => limit.Contains("não respondeu", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Repetir_a_mesma_entrada_nao_cria_outro_plano_nem_outra_versao()
    {
        InitGit();
        var service = Service();
        var input = Input(Item("ABC-1"), Item("ABC-2"));

        var first = await service.AnalyzeAsync(_projectId, input, null, null, CancellationToken.None);
        var again = await service.AnalyzeAsync(_projectId, Input(Item("ABC-2"), Item("ABC-1")), null, null, CancellationToken.None);

        Assert.True(first.Created);
        Assert.False(again.Created);
        Assert.Equal(first.Plan.PlanId, again.Plan.PlanId);
        Assert.Equal(first.Plan.ContentHash, again.Plan.ContentHash);
        Assert.Single(_store.ListPlanIds(_projectId));
        Assert.Single(service.Versions(_projectId, first.Plan.PlanId));
        Assert.True(File.Exists(PlanFile(first.Plan.PlanId, 1)));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(PlanFile(first.Plan.PlanId, 1))!, "*.tmp"));
    }

    [Fact]
    public async Task Pedidos_iguais_ao_mesmo_tempo_geram_um_plano_so()
    {
        InitGit();
        var service = Service();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => service.AnalyzeAsync(_projectId, Input(Item("ABC-1"), Item("ABC-2")), null, null, CancellationToken.None)));

        Assert.Single(outcomes.Select(outcome => outcome.Plan.PlanId).Distinct());
        Assert.Equal(1, outcomes.Count(outcome => outcome.Created));
        Assert.Single(_store.ListPlanIds(_projectId));
    }

    [Fact]
    public async Task Mudar_a_selecao_gera_versao_nova_e_a_anterior_fica_preservada_como_substituida()
    {
        InitGit();
        var service = Service();
        var v1 = (await service.AnalyzeAsync(_projectId, Input(Item("ABC-1"), Item("ABC-2")), null, null, CancellationToken.None)).Plan;
        var v1File = File.ReadAllText(PlanFile(v1.PlanId, 1));

        _clock.UtcNow = _clock.UtcNow.AddMinutes(5);
        var added = await service.AdjustAsync(_projectId, v1.PlanId, 1, [Item("ABC-3")], [], CancellationToken.None);

        Assert.True(added.Created);
        var v2 = added.Plan;
        Assert.Equal((2, 1, PlanStatuses.Proposed), (v2.Version, v2.ParentVersion, v2.Status));
        Assert.Equal(["ABC-1", "ABC-2", "ABC-3"], v2.Content.Selection);
        Assert.NotEqual(v1.ContentHash, v2.ContentHash);
        Assert.Contains("entraram ABC-3", v2.Events[0].Note, StringComparison.Ordinal);

        var versions = service.Versions(_projectId, v1.PlanId);
        Assert.Equal([1, 2], versions.Select(version => version.Version));
        Assert.Equal([PlanStatuses.Superseded, PlanStatuses.Proposed], versions.Select(version => version.Status));
        Assert.Equal(2, versions[0].SupersededBy);

        // A versão 1 continua inteira no disco: mesmo conteúdo, mesmo hash; só o estado e os eventos andaram.
        var kept = service.Get(_projectId, v1.PlanId, 1);
        Assert.Equal(v1.ContentHash, kept.ContentHash);
        Assert.Equal(PlanHash.Of(v1.Content), PlanHash.Of(kept.Content));
        Assert.Equal(["ABC-1", "ABC-2"], kept.Content.Selection);
        Assert.NotEqual(v1File, File.ReadAllText(PlanFile(v1.PlanId, 1)));
        Assert.Equal(2, kept.Events.Count);

        var removed = await service.AdjustAsync(_projectId, v1.PlanId, 2, [], ["ABC-1"], CancellationToken.None);
        Assert.Equal((3, 2), (removed.Plan.Version, removed.Plan.ParentVersion));
        Assert.Equal(["ABC-2", "ABC-3"], removed.Plan.Content.Selection);
        Assert.Contains("saíram ABC-1", removed.Plan.Events[0].Note, StringComparison.Ordinal);
        Assert.Equal(3, service.Versions(_projectId, v1.PlanId).Count);
        Assert.Equal(2, service.Versions(_projectId, null).Count + 1);
    }

    [Fact]
    public async Task Repetir_o_ajuste_sobre_a_mesma_base_devolve_a_versao_que_ja_existe_e_base_velha_e_recusada()
    {
        InitGit();
        var service = Service();
        var v1 = (await service.AnalyzeAsync(_projectId, Input(Item("ABC-1")), null, null, CancellationToken.None)).Plan;

        var first = await service.AdjustAsync(_projectId, v1.PlanId, 1, [Item("ABC-2")], [], CancellationToken.None);
        var retry = await service.AdjustAsync(_projectId, v1.PlanId, 1, [Item("ABC-2")], [], CancellationToken.None);

        Assert.True(first.Created);
        Assert.False(retry.Created);
        Assert.Equal(first.Plan.Version, retry.Plan.Version);
        Assert.Equal(2, service.Versions(_projectId, v1.PlanId).Count);

        // Outra mudança partindo da versão 1, que já não é a mais recente: recusada, nada é gravado.
        var stale = await Refused(() => service.AdjustAsync(_projectId, v1.PlanId, 1, [Item("ABC-9")], [], CancellationToken.None));
        Assert.Equal(PlanErrors.VersionConflict, stale.Code);
        Assert.Equal(2, service.Versions(_projectId, v1.PlanId).Count);
        Assert.False(File.Exists(PlanFile(v1.PlanId, 3)));
    }

    [Fact]
    public async Task Ajuste_invalido_e_recusado_sem_gravar_nada()
    {
        InitGit();
        var service = Service();
        var v1 = (await service.AnalyzeAsync(_projectId, Input(Item("ABC-1")), null, null, CancellationToken.None)).Plan;

        Assert.Equal("INVALID_PARAMS", (await Refused(() => service.AdjustAsync(_projectId, v1.PlanId, 1, [], ["ABC-7"], CancellationToken.None))).Code);
        Assert.Equal("INVALID_PARAMS", (await Refused(() => service.AdjustAsync(_projectId, v1.PlanId, 1, [], ["ABC-1"], CancellationToken.None))).Code);
        Assert.Equal(PlanErrors.NotFound, (await Refused(() => service.AdjustAsync(_projectId, v1.PlanId, 5, [Item("ABC-2")], [], CancellationToken.None))).Code);
        Assert.Equal(PlanErrors.NotFound, (await Refused(() => service.AdjustAsync(_projectId, "pln-000000000000", 1, [Item("ABC-2")], [], CancellationToken.None))).Code);
        Assert.Single(service.Versions(_projectId, v1.PlanId));
    }

    [Fact]
    public async Task Aprovar_liga_a_aprovacao_ao_hash_e_so_a_versao_mais_recente_se_aprova()
    {
        InitGit();
        var service = Service();
        var v1 = (await service.AnalyzeAsync(_projectId, Input(Item("ABC-1"), Item("ABC-2")), null, null, CancellationToken.None)).Plan;

        var wrong = await Refused(() => Task.FromResult(service.Approve(_projectId, v1.PlanId, 1, new string('0', 64))));
        Assert.Equal(PlanErrors.HashMismatch, wrong.Code);
        Assert.Equal(PlanStatuses.Proposed, service.Get(_projectId, v1.PlanId, 1).Status);

        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        var approved = service.Approve(_projectId, v1.PlanId, 1, v1.ContentHash);
        Assert.Equal((PlanStatuses.Approved, v1.ContentHash, _clock.UtcNow), (approved.Status, approved.ApprovedHash, approved.ApprovedAt));
        Assert.Equal(PlanStatuses.Approved, new FilePlanStore(_project.DataDir).Versions(_projectId, v1.PlanId)[0].Status);
        // Repetir não muda nada.
        _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
        Assert.Equal(approved.ApprovedAt, service.Approve(_projectId, v1.PlanId, 1, v1.ContentHash).ApprovedAt);

        var next = (await service.AdjustAsync(_projectId, v1.PlanId, 1, [Item("ABC-3")], [], CancellationToken.None)).Plan;
        var old = service.Get(_projectId, v1.PlanId, 1);
        Assert.Equal(PlanStatuses.Superseded, old.Status);
        // A aprovação antiga fica registrada, ligada ao hash que ela tinha: não vale para a versão nova.
        Assert.Equal(v1.ContentHash, old.ApprovedHash);
        Assert.Equal(PlanStatuses.Proposed, next.Status);
        Assert.Null(next.ApprovedHash);
        Assert.Equal(PlanErrors.Superseded, (await Refused(() => Task.FromResult(service.Approve(_projectId, v1.PlanId, 1, v1.ContentHash)))).Code);
        Assert.Equal(PlanStatuses.Approved, service.Approve(_projectId, v1.PlanId, 2, next.ContentHash).Status);
    }

    [Fact]
    public async Task Plano_com_ciclo_de_dependencias_nao_se_aprova()
    {
        InitGit();
        var service = Service();
        var plan = (await service.AnalyzeAsync(_projectId, Input(
            Item("ABC-1", links: [PlanningAnalyzerTests.Blocks("ABC-2")]), Item("ABC-2", links: [PlanningAnalyzerTests.Blocks("ABC-1")])), null, null, CancellationToken.None)).Plan;

        Assert.Single(plan.Content.Cycles);
        Assert.Equal(PlanErrors.HasCycle, (await Refused(() => Task.FromResult(service.Approve(_projectId, plan.PlanId, 1, plan.ContentHash)))).Code);
        Assert.Equal(PlanStatuses.Proposed, service.Get(_projectId, plan.PlanId, 1).Status);
    }

    [Fact]
    public async Task Versao_mexida_a_mao_no_disco_nao_confere_com_o_hash_vai_para_quarentena_e_some_da_lista()
    {
        InitGit();
        var service = Service();
        var v1 = (await service.AnalyzeAsync(_projectId, Input(Item("ABC-1")), null, null, CancellationToken.None)).Plan;
        var v2 = (await service.AdjustAsync(_projectId, v1.PlanId, 1, [Item("ABC-2")], [], CancellationToken.None)).Plan;

        var path = PlanFile(v2.PlanId, 2);
        var original = File.ReadAllText(path);
        var tampered = original.Replace("Medium", "Highest", StringComparison.Ordinal);
        Assert.NotEqual(original, tampered);
        File.WriteAllText(path, tampered);

        Assert.Equal([1], new FilePlanStore(_project.DataDir).Versions(_projectId, v1.PlanId).Select(version => version.Version));
        Assert.False(File.Exists(path));
        Assert.Single(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "v0002.json.corrupt-*"));
        Assert.Equal(PlanErrors.NotFound, (await Refused(() => Task.FromResult(service.Get(_projectId, v1.PlanId, 2)))).Code);
    }

    [Fact]
    public async Task Projeto_nao_autorizado_e_pedido_com_id_de_plano_estranho_sao_recusados_sem_tocar_o_disco()
    {
        var service = Service();

        await Refused(() => service.AnalyzeAsync("p-000000000000", Input(Item("ABC-1")), null, null, CancellationToken.None));
        Assert.Equal("INVALID_PARAMS", (await Refused(() => service.AnalyzeAsync(_projectId, Input(Item("ABC-1")), "../fora", null, CancellationToken.None))).Code);
        Assert.Throws<EngineException>(() => service.Get(_projectId, "..\\..\\x", null));
        Assert.False(Directory.Exists(Path.Combine(_project.DataDir, "projects", _projectId, "planning")));
    }

    [Fact]
    public async Task O_estado_de_um_plano_aprovado_sobrevive_a_um_novo_servico_sobre_a_mesma_pasta()
    {
        InitGit();
        var plan = (await Service().AnalyzeAsync(_projectId, Input(Item("ABC-1")), null, null, CancellationToken.None)).Plan;
        Service().Approve(_projectId, plan.PlanId, 1, plan.ContentHash);

        var reopened = Service().Get(_projectId, plan.PlanId, null);

        Assert.Equal((PlanStatuses.Approved, plan.ContentHash), (reopened.Status, reopened.ApprovedHash));
        Assert.Equal(_projectId, reopened.ProjectId);
        Assert.Equal(PlanContract.Version, reopened.Contract);
    }

    // O índice do aplicativo é um processo à parte; aqui ele responde pelo texto da pergunta.
    private sealed class QueryIndex(TempProject project, params (string Word, string[] Paths)[] rules) : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;
        public bool Fail { get; init; }

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            if (Fail) throw new EngineException("AI_RUNTIME_UNAVAILABLE", "O índice não respondeu.");
            var query = request["query"]?.GetValue<string>() ?? "";
            var hits = new JsonArray();
            if (Indexed && request["graph"] is null)
                foreach (var (word, paths) in rules.Where(rule => query.Contains(rule.Word, StringComparison.OrdinalIgnoreCase)))
                    foreach (var path in paths)
                        hits.Add(new JsonObject
                        {
                            ["filePath"] = path, ["hash"] = project.Hash(path), ["heading"] = "", ["startLine"] = 1, ["kind"] = "code",
                            ["body"] = project.Read(path), ["indexedAt"] = "2026-11-14T09:00:00+00:00"
                        });
            return Task.FromResult(new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = hits });
        }
    }
}
