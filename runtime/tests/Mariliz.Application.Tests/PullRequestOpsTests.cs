using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Pipeline;
using Mariliz.Application.PullRequestOps;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Text;

namespace Mariliz.Application.Tests;

// EP-12: as operações de pull request no provedor Git, sempre contra o provedor FALSO (FakeProviderRepo): nada aqui chama o GitHub de verdade, então nada foi
// provado contra ele. Cada operação, cada falha do provedor, a confirmação de uso único, o merge separado, o segredo e a trilha.
public sealed class PullRequestOpsTests : IDisposable
{
    private PrOpsHarness? _p;

    private async Task<PrOpsHarness> Start(PrConfirmationPolicy? policy = null) => _p = await PrOpsHarness.CreateAsync(policy);

    public void Dispose() => _p?.Dispose();

    private static async Task<EngineException> Refused(Func<Task> action) => await Assert.ThrowsAsync<EngineException>(action);

    private static string Json(object value) => JsonSerializer.Serialize(value);

    // ------------------------------------------------------------------------------------------------------------------------------
    // Cada operação, no caminho feliz
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Revisar_nao_escreve_nada_no_provedor_e_confirmar_envia_exatamente_o_que_foi_mostrado()
    {
        var p = await Start();

        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Conferi o cálculo do frete.");

        Assert.True(proposal.CanConfirm);
        Assert.Equal("always", proposal.Level);
        Assert.Equal("Conferi o cálculo do frete.", proposal.Content.Text);
        Assert.Empty(p.Repo.Writes);

        var result = await p.ConfirmAsync(proposal);

        var write = Assert.Single(p.Repo.Writes);
        Assert.Equal(("POST", "/repos/acme/app/issues/7/comments"), (write.Method, write.Url.AbsolutePath));
        Assert.Equal("Conferi o cálculo do frete.", System.Text.Json.Nodes.JsonNode.Parse(write.Body)!["body"]!.GetValue<string>());
        Assert.Equal(["Conferi o cálculo do frete."], p.Repo.Pulls[7].Comments);
        Assert.Equal((PrActions.Comment, 7, "open"), (result.Action, result.Number, result.State));
    }

    [Fact]
    public async Task Criar_propoe_um_rascunho_editavel_e_cria_o_pull_request_com_o_texto_final()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);
        var task = await p.ReadyTaskAsync();

        var draft = await p.PrepareAsync(PrActions.Create, head: "feat/frete", taskId: task);

        Assert.True(draft.Generated);
        Assert.True(draft.CanConfirm);
        Assert.Contains("ABC-1", draft.Content.Title);
        Assert.Equal(("feat/frete", "main"), (draft.Target.Head, draft.Target.Base));
        Assert.Empty(p.Repo.Writes);

        // A pessoa edita o texto: a revisão nova tem outro hash, e o token da antiga deixa de valer.
        var edited = await p.PrepareAsync(PrActions.Create, title: "ABC-1: frete com desconto", body: "Aplica o desconto antes do imposto.", head: "feat/frete", taskId: task);
        Assert.False(edited.Generated);
        Assert.NotEqual(draft.ContentHash, edited.ContentHash);
        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Refused(() => p.ConfirmAsync(draft))).Code);
        Assert.Empty(p.Repo.Writes);

        var result = await p.ConfirmAsync(edited);

        var created = Assert.Single(p.Repo.Pulls.Values, pull => pull.Number != 7);
        Assert.Equal(("ABC-1: frete com desconto", "Aplica o desconto antes do imposto.", "feat/frete", "main"), (created.Title, created.Body, created.Head, created.Base));
        Assert.Equal(created.Number, result.Number);
        Assert.Equal($"https://github.com/acme/app/pull/{created.Number}", result.Url);
    }

    // Defeito #4 da prova real: a tela só mandava a branch da tarefa. A base escolhida vai ao provedor e vale só para ela.
    [Fact]
    public async Task Criar_com_base_escolhida_envia_essa_base_e_o_token_de_outra_base_deixa_de_valer()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);
        p.Repo.Branches.Add("develop");

        var onDefault = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete");
        var onDevelop = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete", baseBranch: "develop");

        Assert.Equal("main", onDefault.Target.Base);
        Assert.Equal("develop", onDevelop.Target.Base);
        Assert.NotEqual(onDefault.ContentHash, onDevelop.ContentHash);
        // A confirmação da base antiga foi substituída, e o hash dela não confirma a base nova.
        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Refused(() => p.ConfirmAsync(onDefault))).Code);
        Assert.Equal("PR_CONFIRMATION_MISMATCH", (await Refused(() => p.ConfirmAsync(onDevelop, contentHash: onDefault.ContentHash))).Code);
        Assert.Empty(p.Repo.Writes);

        var fresh = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete", baseBranch: "develop");
        await p.ConfirmAsync(fresh);

        Assert.Equal("develop", Assert.Single(p.Repo.Pulls.Values).Base);
    }

    [Fact]
    public async Task Sem_base_informada_o_destino_e_a_base_do_ambiente_da_tarefa_e_o_rascunho_diz_isso()
    {
        _p = await PrOpsHarness.CreateAsync(baseOf: (_, head) => head == "feat/frete" ? "spock/feat/ABC-0-anterior" : null);
        var p = _p;
        p.Repo.Pulls.Remove(7);
        p.Repo.Branches.Add("spock/feat/ABC-0-anterior");

        var stacked = await p.PrepareAsync(PrActions.Create, head: "feat/frete");
        var explicitBase = await p.PrepareAsync(PrActions.Create, head: "feat/frete", baseBranch: "main");

        Assert.True(stacked.CanConfirm);
        Assert.Equal("spock/feat/ABC-0-anterior", stacked.Target.Base);
        Assert.Contains("Branch de destino: `spock/feat/ABC-0-anterior`", stacked.Content.Text);
        // A base dita pela pessoa na tela vale mais que a do ambiente.
        Assert.Equal("main", explicitBase.Target.Base);
        Assert.Contains("Branch de destino: `main`", explicitBase.Content.Text);

        await p.ConfirmAsync(explicitBase);
        Assert.Equal("main", Assert.Single(p.Repo.Pulls.Values).Base);
    }

    [Fact]
    public async Task Base_que_nao_existe_no_provedor_bloqueia_e_base_em_branco_usa_a_padrao_do_repositorio()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);

        var missing = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete", baseBranch: "release/inexistente");
        Assert.False(missing.CanConfirm);
        Assert.Null(missing.ConfirmationId);
        Assert.Contains(missing.Preconditions, item => item is { Id: "branch_base", Status: "blocked" });

        var blank = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete", baseBranch: "   ");
        Assert.True(blank.CanConfirm);
        Assert.Equal("main", blank.Target.Base);
        Assert.Empty(p.Repo.Writes);
    }

    [Theory]
    [InlineData("feat/../etc")]
    [InlineData("a\nb")]
    [InlineData("main; rm -rf")]
    [InlineData("-main")]
    [InlineData("rel/")]
    [InlineData("x.lock")]
    public async Task Base_hostil_e_recusada_antes_de_falar_com_o_provedor(string hostile)
    {
        var p = await Start();
        var reads = p.Repo.Reads.Count;

        var error = await Refused(() => p.PrepareAsync(PrActions.Create, head: "feat/frete", baseBranch: hostile));

        Assert.Equal("PR_INVALID_INPUT", error.Code);
        Assert.Equal(reads, p.Repo.Reads.Count);
    }

    [Fact]
    public async Task Base_so_vale_ao_criar()
    {
        var p = await Start();

        var error = await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "x", baseBranch: "main"));

        Assert.Equal("PR_INVALID_INPUT", error.Code);
    }

    [Fact]
    public async Task Atualizar_troca_so_o_titulo_e_o_corpo_e_recusa_quando_nada_mudou()
    {
        var p = await Start();

        var same = await p.PrepareAsync(PrActions.Update, 7);
        Assert.False(same.CanConfirm);
        Assert.Contains(same.Preconditions, item => item is { Id: "has_change", Status: "blocked" });
        Assert.Null(same.ConfirmationId);

        var changed = await p.PrepareAsync(PrActions.Update, 7, title: "Frete com desconto (v2)", body: "Corpo novo");
        await p.ConfirmAsync(changed);

        var pull = p.Repo.Pulls[7];
        Assert.Equal(("Frete com desconto (v2)", "Corpo novo"), (pull.Title, pull.Body));
        var write = Assert.Single(p.Repo.Writes);
        Assert.Equal("PATCH", write.Method);
    }

    [Fact]
    public async Task Aprovar_registra_a_aprovacao_do_commit_revisado_e_nao_mescla()
    {
        var p = await Start();

        var proposal = await p.PrepareAsync(PrActions.Approve, 7);
        await p.ConfirmAsync(proposal);

        Assert.Equal([("octo", "APPROVED")], p.Repo.Pulls[7].Reviews);
        var write = Assert.Single(p.Repo.Writes);
        var body = System.Text.Json.Nodes.JsonNode.Parse(write.Body)!;
        Assert.Equal(("APPROVE", p.Repo.Pulls[7].Sha), (body["event"]!.GetValue<string>(), body["commit_id"]!.GetValue<string>()));
        Assert.Equal("open", p.Repo.Pulls[7].State);
        Assert.False(p.Repo.Pulls[7].Merged);
        Assert.Contains("Não aprova a avaliação do Spock e não faz o merge", proposal.Distinction);
    }

    [Fact]
    public async Task Pedir_alteracoes_exige_o_motivo_e_o_envia_como_pedido_de_alteracoes()
    {
        var p = await Start();

        var empty = await Refused(() => p.PrepareAsync(PrActions.RequestChanges, 7));
        Assert.Equal("PR_INVALID_INPUT", empty.Code);

        await p.RunAsync(PrActions.RequestChanges, 7, body: "O desconto precisa ser aplicado antes do imposto.");

        Assert.Equal([("octo", "CHANGES_REQUESTED")], p.Repo.Pulls[7].Reviews);
        Assert.Equal("REQUEST_CHANGES", System.Text.Json.Nodes.JsonNode.Parse(Assert.Single(p.Repo.Writes).Body)!["event"]!.GetValue<string>());
    }

    [Fact]
    public async Task Mesclar_resume_o_que_vai_e_so_envia_depois_da_confirmacao_propria()
    {
        var p = await Start();
        p.Repo.Pulls[7].Reviews.Add(("dev-bia", "APPROVED"));

        var proposal = await p.PrepareAsync(PrActions.Merge, 7);

        var summary = Assert.IsType<PrMergeSummary>(proposal.MergeSummary);
        Assert.Equal(("main", "feat/frete", "squash"), (summary.Base, summary.Head, summary.Method));
        Assert.Equal(["dev-bia"], summary.Approvals);
        Assert.Equal(1, summary.Checks.Passed);
        Assert.Empty(p.Repo.Writes);

        var result = await p.ConfirmAsync(proposal);

        Assert.True(p.Repo.Pulls[7].Merged);
        Assert.Equal(("merged", "abc123abc123abc123abc123abc123abc123abc1"), (result.State, result.MergeSha));
        var body = System.Text.Json.Nodes.JsonNode.Parse(Assert.Single(p.Repo.Writes).Body)!;
        Assert.Equal(("squash", p.Repo.Pulls[7].Sha), (body["merge_method"]!.GetValue<string>(), body["sha"]!.GetValue<string>()));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // A confirmação: uso único, validade, conteúdo, ação, alvo, ator
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_confirmacao_vale_uma_vez_so()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");

        await p.ConfirmAsync(proposal);
        var again = await Refused(() => p.ConfirmAsync(proposal));

        Assert.Equal("PR_CONFIRMATION_USED", again.Code);
        Assert.Single(p.Repo.Writes);
    }

    [Fact]
    public async Task A_confirmacao_vence_e_a_do_merge_vence_mais_cedo()
    {
        var p = await Start();
        var comment = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        var merge = await p.PrepareAsync(PrActions.Merge, 7);

        Assert.Equal(p.H.Clock.UtcNow + PrLimits.ConfirmationTtl, comment.ExpiresAt);
        Assert.Equal(p.H.Clock.UtcNow + PrLimits.MergeConfirmationTtl, merge.ExpiresAt);
        Assert.True(PrLimits.MergeConfirmationTtl < PrLimits.ConfirmationTtl);

        p.H.Clock.UtcNow += PrLimits.MergeConfirmationTtl + TimeSpan.FromSeconds(1);
        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Refused(() => p.ConfirmAsync(merge))).Code);
        await p.ConfirmAsync(comment);

        p.H.Clock.UtcNow += PrLimits.ConfirmationTtl;
        var late = await p.PrepareAsync(PrActions.Comment, 7, body: "Outro comentário.");
        p.H.Clock.UtcNow += PrLimits.ConfirmationTtl + TimeSpan.FromSeconds(1);
        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Refused(() => p.ConfirmAsync(late))).Code);
        Assert.Single(p.Repo.Writes);
    }

    [Fact]
    public async Task Hash_de_outro_conteudo_nao_confirma_e_queima_o_token()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Texto que a pessoa viu.");

        var refused = await Refused(() => p.ConfirmAsync(proposal, contentHash: new string('0', 64)));
        var retry = await Refused(() => p.ConfirmAsync(proposal));

        Assert.Equal("PR_CONFIRMATION_MISMATCH", refused.Code);
        Assert.Equal("PR_CONFIRMATION_USED", retry.Code);
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Qualquer_mudanca_de_campo_muda_o_hash()
    {
        var p = await Start();

        var first = await p.PrepareAsync(PrActions.Comment, 7, body: "Texto A.");
        var other = await p.PrepareAsync(PrActions.Comment, 7, body: "Texto B.");
        var otherPull = p.Repo.Add(8);
        _ = otherPull;
        var elsewhere = await p.PrepareAsync(PrActions.Comment, 8, body: "Texto A.");

        Assert.Equal(3, new[] { first.ContentHash, other.ContentHash, elsewhere.ContentHash }.Distinct().Count());
        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Refused(() => p.ConfirmAsync(first))).Code);
    }

    [Theory]
    [InlineData("approve", null)]
    [InlineData(null, 8)]
    public async Task Token_de_uma_acao_ou_de_um_pull_request_nao_confirma_outro(string? otherAction, int? otherNumber)
    {
        var p = await Start();
        p.Repo.Add(8);
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");

        var error = await Refused(() => p.ConfirmAsync(proposal, action: otherAction, number: otherNumber));

        Assert.Equal("PR_CONFIRMATION_MISMATCH", error.Code);
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Token_de_outro_projeto_ou_inventado_nao_existe()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");

        var other = await Refused(() => p.Service.ConfirmAsync(
            new PrConfirmRequest(p.H.OtherProjectId, proposal.ConfirmationId!, proposal.Action, 7, proposal.ContentHash, "person"), CancellationToken.None));
        var invented = await Refused(() => p.ConfirmAsync(proposal, confirmationId: "prc-" + new string('0', 32)));
        var missing = await Refused(() => p.ConfirmAsync(proposal, confirmationId: " "));

        Assert.Equal(("PR_CONFIRMATION_NOT_FOUND", "PR_CONFIRMATION_NOT_FOUND", "PR_CONFIRMATION_REQUIRED"), (other.Code, invented.Code, missing.Code));
        Assert.Empty(p.Repo.Writes);
        await p.ConfirmAsync(proposal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("agent")]
    [InlineData("engine")]
    [InlineData("Person")]
    public async Task So_a_pessoa_revisa_e_confirma_e_o_agente_nao_tem_este_caminho(string? actor)
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        var readsBefore = p.Repo.Reads.Count;

        var prepare = await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.", actor: actor));
        var confirm = await Refused(() => p.ConfirmAsync(proposal, actor: actor));

        Assert.Equal(("PR_PERSON_REQUIRED", "PR_PERSON_REQUIRED"), (prepare.Code, confirm.Code));
        Assert.Empty(p.Repo.Writes);
        Assert.Equal(readsBefore, p.Repo.Reads.Count);
    }

    [Fact]
    public async Task Cancelar_revoga_a_confirmacao()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");

        Assert.True(p.Service.Cancel(p.ProjectId, proposal.ConfirmationId!));
        Assert.False(p.Service.Cancel(p.ProjectId, proposal.ConfirmationId!));

        Assert.Equal("PR_CONFIRMATION_EXPIRED", (await Refused(() => p.ConfirmAsync(proposal))).Code);
    }

    [Fact]
    public async Task Politica_com_nivel_desconhecido_volta_para_sempre_confirmar_e_nao_existe_modo_automatico()
    {
        var p = await Start(PrConfirmationPolicy.Parse("{\"actions\":{\"merge\":\"none\",\"approve\":\"auto\",\"comment\":\"never\",\"create\":\"always\"}}"));

        Assert.Equal(["always"], PrConfirmationLevels.All);
        foreach (var action in PrActions.All) Assert.Equal("always", PrConfirmationPolicy.Parse("{\"actions\":{\"" + action + "\":\"none\"}}").LevelOf(action));
        Assert.Equal("always", PrConfirmationPolicy.Parse("isto não é json").LevelOf(PrActions.Merge));
        Assert.Equal("always", PrConfirmationPolicy.Default.LevelOf(PrActions.Merge));

        var proposal = await p.PrepareAsync(PrActions.Merge, 7);
        Assert.Equal("always", proposal.Level);
        // Mesmo com nível "none" na configuração, nada é enviado sem a confirmação.
        Assert.Empty(p.Repo.Writes);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Merge separado: nada encadeia uma ação à outra
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Aprovar_o_pull_request_nao_mescla_e_o_token_da_aprovacao_nao_confirma_o_merge()
    {
        var p = await Start();
        var approval = await p.PrepareAsync(PrActions.Approve, 7);
        var merge = await p.PrepareAsync(PrActions.Merge, 7);
        Assert.NotEqual(approval.ConfirmationId, merge.ConfirmationId);

        await p.ConfirmAsync(approval);

        Assert.DoesNotContain(p.Repo.Writes, write => write.Method == "PUT");
        Assert.False(p.Repo.Pulls[7].Merged);

        var forged = await Refused(() => p.ConfirmAsync(merge, confirmationId: approval.ConfirmationId));
        Assert.Equal("PR_CONFIRMATION_USED", forged.Code);

        var second = await p.PrepareAsync(PrActions.Approve, 7);
        var crossed = await Refused(() => p.ConfirmAsync(second, action: PrActions.Merge));
        Assert.Equal("PR_CONFIRMATION_MISMATCH", crossed.Code);
        Assert.DoesNotContain(p.Repo.Writes, write => write.Method == "PUT");
    }

    [Fact]
    public async Task Mesclar_tem_a_propria_confirmacao_e_nao_aprova_nada()
    {
        var p = await Start();

        var merge = await p.PrepareAsync(PrActions.Merge, 7);
        await p.ConfirmAsync(merge);

        Assert.Equal(["PUT"], p.Repo.Writes.Select(write => write.Method));
        Assert.Empty(p.Repo.Pulls[7].Reviews);
        Assert.Contains("MESCLA o código", merge.Distinction);
        Assert.Contains("não se desfaz pelo Spock", merge.Distinction);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Pré-condições
    // ------------------------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("closed")]
    [InlineData("merged")]
    public async Task Pull_request_fechado_ou_mesclado_nao_recebe_acao(string state)
    {
        var p = await Start();
        p.Repo.Pulls[7].State = "closed";
        p.Repo.Pulls[7].Merged = state == "merged";

        foreach (var action in new[] { PrActions.Comment, PrActions.Approve, PrActions.RequestChanges, PrActions.Merge })
        {
            var proposal = await p.PrepareAsync(action, 7, body: action is PrActions.Comment or PrActions.RequestChanges ? "Texto." : null);
            Assert.False(proposal.CanConfirm, action);
            Assert.Contains(proposal.Preconditions, item => item is { Id: "pr_open", Status: "blocked" });
            Assert.Null(proposal.ConfirmationId);
        }
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Rascunho_nao_e_aprovado_nem_mesclado_mas_aceita_comentario()
    {
        var p = await Start();
        p.Repo.Pulls[7].Draft = true;

        Assert.False((await p.PrepareAsync(PrActions.Approve, 7)).CanConfirm);
        Assert.False((await p.PrepareAsync(PrActions.Merge, 7)).CanConfirm);
        Assert.True((await p.PrepareAsync(PrActions.Comment, 7, body: "Ainda em rascunho.")).CanConfirm);
    }

    [Fact]
    public async Task Nao_se_aprova_o_proprio_pull_request()
    {
        var p = await Start();
        p.Repo.Pulls[7].Author = "octo";

        var proposal = await p.PrepareAsync(PrActions.Approve, 7);

        Assert.False(proposal.CanConfirm);
        Assert.Contains(proposal.Preconditions, item => item is { Id: "not_own_pr", Status: "blocked" });
    }

    [Theory]
    [InlineData(false, "repo", "blocked")]
    [InlineData(true, "read:org", "blocked")]
    [InlineData(null, "repo", "ok")]
    public async Task A_permissao_da_conta_vem_do_campo_permissions_do_provedor(bool? push, string scopes, string expected)
    {
        var p = await Start();
        p.Repo.Push = push;
        p.Repo.Scopes = scopes;

        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");

        Assert.Equal(expected, Assert.Single(proposal.Preconditions, item => item.Id == "permission").Status);
        Assert.Equal(expected == "ok", proposal.CanConfirm);
    }

    [Fact]
    public async Task Repositorio_arquivado_bloqueia()
    {
        var p = await Start();
        p.Repo.Archived = true;

        Assert.Contains((await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.")).Preconditions, item => item is { Id: "repository_active", Status: "blocked" });
    }

    [Fact]
    public async Task Merge_espera_os_checks_e_recusa_checks_que_falharam_ou_nao_puderam_ser_lidos()
    {
        var p = await Start();
        var pull = p.Repo.Pulls[7];

        pull.CheckRuns.Add(("lint", "in_progress", null));
        var pending = await p.PrepareAsync(PrActions.Merge, 7);
        Assert.False(pending.CanConfirm);
        Assert.Equal("pending", Assert.Single(pending.Preconditions, item => item.Id == "checks").Status);
        Assert.Null(pending.ConfirmationId);

        pull.CheckRuns.Clear();
        pull.CheckRuns.Add(("ci", "completed", "failure"));
        var failed = await p.PrepareAsync(PrActions.Merge, 7);
        Assert.Equal("blocked", Assert.Single(failed.Preconditions, item => item.Id == "checks").Status);
        Assert.Equal(["ci"], failed.MergeSummary!.Checks.Failing);

        p.Repo.Intercept = (_, path) => path.EndsWith("/check-runs", StringComparison.Ordinal) ? FakeProviderRepo.Fail(403, "Resource not accessible by personal access token") : null;
        var unreadable = await p.PrepareAsync(PrActions.Merge, 7);
        Assert.Equal("blocked", Assert.Single(unreadable.Preconditions, item => item.Id == "checks").Status);
        Assert.Empty(p.Repo.Writes);
    }

    [Theory]
    [InlineData("dirty", "blocked")]
    [InlineData("blocked", "blocked")]
    [InlineData("behind", "pending")]
    [InlineData("unknown", "pending")]
    [InlineData("clean", "ok")]
    public async Task Merge_respeita_conflito_protecao_e_estado_ainda_calculando(string mergeableState, string expected)
    {
        var p = await Start();
        p.Repo.Pulls[7].MergeableState = mergeableState;

        var proposal = await p.PrepareAsync(PrActions.Merge, 7);

        Assert.Equal(expected, Assert.Single(proposal.Preconditions, item => item.Id == "mergeable").Status);
        Assert.Equal(expected == "ok", proposal.CanConfirm);
    }

    [Fact]
    public async Task Merge_recusa_quando_alguem_pediu_alteracoes()
    {
        var p = await Start();
        p.Repo.Pulls[7].Reviews.Add(("dev-bia", "CHANGES_REQUESTED"));

        var proposal = await p.PrepareAsync(PrActions.Merge, 7);

        Assert.Equal("blocked", Assert.Single(proposal.Preconditions, item => item.Id == "reviews").Status);
        Assert.Equal(["dev-bia"], proposal.MergeSummary!.ChangesRequested);
    }

    [Fact]
    public async Task O_metodo_de_merge_e_o_que_o_repositorio_permite()
    {
        var p = await Start();
        p.Repo.AllowSquash = false;

        var defaulted = await p.PrepareAsync(PrActions.Merge, 7);
        Assert.Equal("merge", defaulted.Content.MergeMethod);

        var forbidden = await p.PrepareAsync(PrActions.Merge, 7, mergeMethod: "squash");
        Assert.False(forbidden.CanConfirm);
        Assert.Equal("blocked", Assert.Single(forbidden.Preconditions, item => item.Id == "merge_method").Status);

        Assert.Equal("PR_INVALID_INPUT", (await Refused(() => p.PrepareAsync(PrActions.Merge, 7, mergeMethod: "fast-forward"))).Code);
        Assert.Equal("PR_INVALID_INPUT", (await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "x", mergeMethod: "squash"))).Code);
    }

    [Fact]
    public async Task Commit_novo_depois_da_revisao_invalida_a_aprovacao_e_o_merge()
    {
        var p = await Start();
        var approval = await p.PrepareAsync(PrActions.Approve, 7);
        var merge = await p.PrepareAsync(PrActions.Merge, 7);

        p.Repo.Pulls[7].Sha = "f".PadRight(40, 'f');

        var approveError = await Refused(() => p.ConfirmAsync(approval));
        var mergeError = await Refused(() => p.ConfirmAsync(merge));

        Assert.Equal(("PR_PRECONDITION_FAILED", "PR_PRECONDITION_FAILED"), (approveError.Code, mergeError.Code));
        Assert.Contains("commit novo", approveError.Message);
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Pull_request_que_ficou_fechado_entre_a_revisao_e_a_confirmacao_nao_recebe_a_acao()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        p.Repo.Pulls[7].State = "closed";

        Assert.Equal("PR_PRECONDITION_FAILED", (await Refused(() => p.ConfirmAsync(proposal))).Code);
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Pull_request_que_nao_existe_e_recusado_ao_revisar()
    {
        var p = await Start();

        Assert.Equal("PR_NOT_FOUND", (await Refused(() => p.PrepareAsync(PrActions.Approve, 99))).Code);
    }

    [Fact]
    public async Task Entradas_invalidas_sao_recusadas_antes_de_falar_com_o_provedor()
    {
        var p = await Start();
        var reads = p.Repo.Reads.Count;

        var cases = new (string Action, int? Number, string? Title, string? Body, string? Head)[]
        {
            ("delete", 7, null, null, null), (PrActions.Comment, null, null, "x", null), (PrActions.Comment, 7, null, null, null), (PrActions.Create, 7, null, null, "feat/x"),
            (PrActions.Create, null, null, null, null), (PrActions.Create, null, null, null, "feat/../etc"), (PrActions.Create, null, "a\nb", null, "feat/x"),
            (PrActions.Comment, 7, null, new string('x', PrLimits.MaxCommentChars + 1), null), (PrActions.Merge, 7, "titulo", null, null), (PrActions.Comment, 7, null, "ctrl\u0007", null)
        };
        foreach (var (action, number, title, body, head) in cases)
        {
            var error = await Refused(() => p.PrepareAsync(action, number, title, body, head));
            Assert.Equal("PR_INVALID_INPUT", error.Code);
        }
        Assert.Equal(reads, p.Repo.Reads.Count);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Criar: branches, duplicidade e idempotência
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Criar_confere_se_as_branches_existem_e_se_sao_diferentes()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);

        var missing = await p.PrepareAsync(PrActions.Create, head: "feat/inexistente");
        Assert.Contains(missing.Preconditions, item => item is { Id: "branch_head", Status: "blocked" });
        Assert.False(missing.CanConfirm);

        var same = await p.PrepareAsync(PrActions.Create, head: "main");
        Assert.Contains(same.Preconditions, item => item is { Id: "branches_differ", Status: "blocked" });
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Criar_duas_vezes_para_a_mesma_branch_nao_duplica_o_pull_request()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);

        await p.RunAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete");
        var second = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete");

        Assert.False(second.CanConfirm);
        Assert.Null(second.ConfirmationId);
        Assert.Contains(second.Preconditions, item => item is { Id: "no_open_pr", Status: "blocked" });
        Assert.Single(p.Repo.Pulls);
        Assert.Single(p.Repo.Writes);
    }

    [Fact]
    public async Task Pull_request_criado_por_fora_entre_a_revisao_e_a_confirmacao_vira_ja_existe_sem_enviar()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);
        var proposal = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete");
        p.Repo.Add(3, pull => pull.Head = "feat/frete");

        var error = await Refused(() => p.ConfirmAsync(proposal));

        Assert.Equal("PR_ALREADY_EXISTS", error.Code);
        Assert.Empty(p.Repo.Writes);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Falhas do provedor: cada uma vira um código, e o texto do provedor não é repetido
    // ------------------------------------------------------------------------------------------------------------------------------

    public static TheoryData<int, string, string, string> ProviderFailures => new()
    {
        { 401, "none", "Bad credentials", "PR_CREDENTIAL_REJECTED" },
        { 403, "none", "Resource not accessible by personal access token", "PR_PERMISSION_DENIED" },
        { 403, "sso", "Resource protected by organization SAML enforcement", "PR_SSO_REQUIRED" },
        { 403, "ratelimit", "API rate limit exceeded", "PR_RATE_LIMITED" },
        { 429, "none", "Too Many Requests", "PR_RATE_LIMITED" },
        { 404, "none", "Not Found", "PR_NOT_FOUND" },
        { 409, "none", "Head branch was modified", "PR_CONFLICT" },
        { 422, "none", "Validation Failed", "PR_VALIDATION_FAILED" },
        { 500, "none", "Server Error", "PR_PROVIDER_UNAVAILABLE" },
        { 502, "none", "Bad Gateway", "PR_PROVIDER_UNAVAILABLE" },
        { 418, "none", "teapot", "PR_PROVIDER_REJECTED" },
        { 403, "none", "Repository rule violations found", "PR_BRANCH_PROTECTED" }
    };

    [Theory]
    [MemberData(nameof(ProviderFailures))]
    public async Task Cada_falha_do_provedor_ao_escrever_vira_um_codigo_e_nao_vaza_o_texto_dele(int status, string kind, string said, string expectedCode)
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        p.Repo.Intercept = (method, _) => method == "POST"
            ? FakeProviderRepo.Fail(status, said, headers: kind switch
            {
                "sso" => [("x-github-sso", "required; url=https://github.com/orgs/acme/sso")],
                "ratelimit" => [("x-ratelimit-remaining", "0")],
                _ => []
            })
            : null;

        var error = await Refused(() => p.ConfirmAsync(proposal));

        Assert.Equal(expectedCode, error.Code);
        Assert.DoesNotContain(said, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("github.com/orgs", error.Message, StringComparison.Ordinal);
        Assert.Empty(p.Repo.Pulls[7].Comments);
    }

    [Fact]
    public async Task Falha_de_leitura_ao_revisar_tambem_vira_codigo()
    {
        var p = await Start();
        p.Repo.Intercept = (_, path) => path == "/repos/acme/app" ? FakeProviderRepo.Fail(403, "Forbidden", headers: [("retry-after", "30")]) : null;

        Assert.Equal("PR_RATE_LIMITED", (await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário."))).Code);
        p.Repo.Intercept = (_, path) => path == "/repos/acme/app" ? new ConnectorResponse(200, FakeProviderRepo.Headers(), "isto não é json") : null;
        Assert.Equal("PR_INVALID_RESPONSE", (await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário."))).Code);
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Falha_de_rede_e_prazo_dizem_que_a_acao_pode_nao_ter_sido_feita_e_nao_repetem_a_escrita()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");

        p.Repo.WriteFailure = new ConnectorTransportException("HttpRequestException");
        var network = await Refused(() => p.ConfirmAsync(proposal));
        Assert.Equal("PR_NETWORK", network.Code);
        Assert.Contains("pode não ter sido feita", network.Message);
        Assert.Single(p.Repo.Writes);

        var second = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        p.Repo.WriteFailure = new OperationCanceledException();
        Assert.Equal("PR_TIMEOUT", (await Refused(() => p.ConfirmAsync(second))).Code);
        Assert.Equal(2, p.Repo.Writes.Count);
    }

    [Fact]
    public async Task Merge_recusado_pela_protecao_do_branch_e_recusa_clara_sem_contornar()
    {
        var p = await Start();
        p.Repo.BranchProtectionRequiresApproval = true;
        var proposal = await p.PrepareAsync(PrActions.Merge, 7);

        var error = await Refused(() => p.ConfirmAsync(proposal));

        Assert.Equal("PR_BRANCH_PROTECTED", error.Code);
        Assert.Contains("não contorna proteções", error.Message);
        Assert.False(p.Repo.Pulls[7].Merged);
        Assert.Single(p.Repo.Writes);
    }

    [Fact]
    public async Task Merge_que_o_provedor_diz_nao_mesclavel_e_conflito_de_commit_tem_codigos_proprios()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Merge, 7);
        p.Repo.Intercept = (method, _) => method == "PUT" ? FakeProviderRepo.Fail(405, "Pull Request is not mergeable") : null;
        Assert.Equal("PR_NOT_MERGEABLE", (await Refused(() => p.ConfirmAsync(proposal))).Code);

        var again = await p.PrepareAsync(PrActions.Merge, 7);
        p.Repo.Intercept = (method, _) => method == "PUT" ? FakeProviderRepo.Fail(409, "Head branch was modified") : null;
        Assert.Equal("PR_CONFLICT", (await Refused(() => p.ConfirmAsync(again))).Code);
        Assert.False(p.Repo.Pulls[7].Merged);
    }

    [Fact]
    public async Task Criar_sem_commits_novos_e_recusado_pelo_provedor_com_o_motivo()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);
        p.Repo.NoCommitsBetween = true;
        var proposal = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete");

        Assert.Equal("PR_NO_CHANGES", (await Refused(() => p.ConfirmAsync(proposal))).Code);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Segredo: o que sai e o que fica
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Texto_que_parece_segredo_ou_e_a_credencial_da_conexao_nao_vai_ao_provedor()
    {
        var p = await Start();

        var scanner = await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "A chave é AKIAIOSFODNN7EXAMPLE, use-a."));
        var credential = await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: $"Meu token é {FakeGitHub.Token}"));
        var title = await Refused(() => p.PrepareAsync(PrActions.Create, title: $"Token {FakeGitHub.Token}", head: "feat/frete"));

        Assert.All(new[] { scanner, credential, title }, error => Assert.Equal("PR_CONTENT_SECRET", error.Code));
        Assert.DoesNotContain(FakeGitHub.Token, scanner.Message + credential.Message + title.Message, StringComparison.Ordinal);
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task A_credencial_so_aparece_no_cabecalho_da_chamada_e_nunca_na_resposta_no_erro_na_auditoria_nem_no_corpo()
    {
        var p = await Start();
        var seen = new List<string>();

        var comment = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        seen.Add(Json(comment));
        seen.Add(Json(await p.ConfirmAsync(comment)));
        var merge = await p.PrepareAsync(PrActions.Merge, 7);
        seen.Add(Json(merge));
        p.Repo.Intercept = (method, _) => method == "PUT" ? FakeProviderRepo.Fail(403, "Resource protected", "token " + FakeGitHub.Token) : null;
        seen.Add((await Refused(() => p.ConfirmAsync(merge))).Message);
        seen.AddRange(p.H.Audit.Entries.Select(entry => entry.Detail));
        seen.AddRange(p.Repo.Writes.Select(write => write.Body + write.Url));
        seen.AddRange(p.Repo.Reads.Select(read => read.Url.ToString()));

        Assert.All(seen, text => Assert.DoesNotContain(FakeGitHub.Token, text, StringComparison.Ordinal));
        Assert.All(p.Repo.Writes, write => Assert.Equal("Bearer " + FakeGitHub.Token, write.Headers["Authorization"]));
        Assert.DoesNotContain(FakeGitHub.Token, p.H.EverythingOnDisk(), StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Trilha de auditoria
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Toda_tentativa_deixa_trilha_com_quem_o_que_o_pr_e_o_resultado_sem_o_texto()
    {
        var p = await Start();
        p.Repo.Pulls.Remove(7);
        var task = await p.ReadyTaskAsync();
        var secretBody = "Corpo muito particular sobre o desconto do cliente.";

        var proposal = await p.PrepareAsync(PrActions.Create, title: "ABC-1: frete", body: secretBody, head: "feat/frete", taskId: task);
        await p.ConfirmAsync(proposal);
        p.Repo.Pulls[1].Author = "dev-ana";
        var blocked = await p.PrepareAsync(PrActions.Approve, 1);
        p.Repo.Pulls[1].State = "closed";
        await Refused(() => p.ConfirmAsync(blocked));

        var lines = p.H.Audit.ReadAll().Where(record => record.Action == "integration.pullrequest_write").ToList();
        Assert.Equal(["prepared", "sending", "done", "prepared", "refused"], lines.Select(line => line.Detail["outcome"]!.GetValue<string>()));
        var done = lines[2].Detail;
        Assert.Equal(("create", "person", p.ProjectId, p.Integration.Id), (done["action"]!.GetValue<string>(), done["actor"]!.GetValue<string>(), done["projectId"]!.GetValue<string>(), done["integrationId"]!.GetValue<string>()));
        Assert.Equal(task, done[PipelineTrail.TraceIdKey]!.GetValue<string>());
        Assert.Equal(16, done["contentHash"]!.GetValue<string>().Length);
        Assert.Equal("PR_PRECONDITION_FAILED", lines[4].Detail["code"]!.GetValue<string>());
        Assert.All(p.H.Audit.Entries, entry => Assert.DoesNotContain(secretBody, entry.Detail, StringComparison.Ordinal));
        Assert.All(p.H.Audit.Entries, entry => Assert.DoesNotContain("ABC-1: frete", entry.Detail, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Falha_do_provedor_tambem_fica_na_trilha_com_o_codigo()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        p.Repo.Intercept = (method, _) => method == "POST" ? FakeProviderRepo.Fail(403, "Forbidden") : null;

        await Refused(() => p.ConfirmAsync(proposal));

        var outcomes = p.H.Audit.ReadAll().Where(record => record.Action == "integration.pullrequest_write").Select(record => (record.Detail["outcome"]!.GetValue<string>(), record.Detail["code"]?.GetValue<string>()));
        Assert.Equal([("prepared", (string?)null), ("sending", null), ("failed", "PR_PERMISSION_DENIED")], outcomes);
    }

    [Fact]
    public async Task A_trilha_perdida_nao_desfaz_o_que_o_provedor_ja_fez()
    {
        var p = await Start();
        var proposal = await p.PrepareAsync(PrActions.Comment, 7, body: "Um comentário.");
        p.H.Audit.FailOnAction = "integration.pullrequest_write";

        await p.ConfirmAsync(proposal);

        Assert.Single(p.Repo.Pulls[7].Comments);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Ligação com o ciclo da tarefa
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Criar_registra_o_artefato_do_pr_na_tarefa_com_origem_spock_e_conclui_o_passo_pela_guarda()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync();
        p.Repo.Pulls.Remove(7);

        var result = await p.RunAsync(PrActions.Create, title: "ABC-1: frete", body: "Aplica o desconto.", head: "feat/frete", taskId: task);

        Assert.Equal(new PrCycleLink(task, true, true, null), result.Cycle);
        var stored = p.TaskOf(task);
        var artifact = Assert.Single(stored.Artifacts, item => item.StepId == StepIds.PullRequest && !item.Superseded);
        Assert.Equal(("spock", "observed", "engine"), (artifact.Source, artifact.Basis, artifact.RegisteredBy));
        Assert.Equal(Hashing.Sha256("Aplica o desconto."), artifact.Hash);
        Assert.Equal("spock", artifact.Facts["origin"]);
        Assert.Equal(1, stored.PullRequest!.Number);
        Assert.Equal("https://github.com/acme/app/pull/1", stored.PullRequest.Url);
        Assert.Equal(StepStates.Done, stored.Steps.Single(step => step.Id == StepIds.PullRequest).State);
    }

    [Fact]
    public async Task Atualizar_um_pr_ja_registrado_e_concluido_avisa_que_o_registro_na_tarefa_nao_mudou()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync();
        p.Repo.Pulls.Remove(7);
        await p.RunAsync(PrActions.Create, title: "ABC-1: frete", body: "Corpo 1.", head: "feat/frete", taskId: task);

        var proposal = await p.PrepareAsync(PrActions.Update, 1, title: "ABC-1: frete", body: "Corpo 2.", taskId: task);
        var result = await p.ConfirmAsync(proposal);

        // O provedor foi atualizado; a guarda do ciclo não aceita outra saída num passo concluído (é preciso reabri-lo), e o motor diz isso em vez de reabrir sozinho.
        Assert.Equal("Corpo 2.", p.Repo.Pulls[1].Body);
        Assert.True(result.Cycle is { Registered: false, StepAdvanced: false, Note: not null }, Json(result.Cycle!));
        var live = Assert.Single(p.TaskOf(task).Artifacts, item => item.StepId == StepIds.PullRequest && !item.Superseded);
        Assert.Equal(Hashing.Sha256("Corpo 1."), live.Hash);
    }

    [Fact]
    public async Task Atualizar_um_pr_que_o_passo_ainda_nao_registrou_registra_o_artefato_e_conclui_o_passo()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync();

        var result = await p.RunAsync(PrActions.Update, 7, title: "ABC-1: frete", body: "Corpo novo.", taskId: task);

        Assert.True(result.Cycle is { Registered: true, StepAdvanced: true }, Json(result.Cycle!));
        var live = Assert.Single(p.TaskOf(task).Artifacts, item => item.StepId == StepIds.PullRequest && !item.Superseded);
        Assert.Equal((Hashing.Sha256("Corpo novo."), "spock"), (live.Hash, live.Source));
        Assert.Equal(7, p.TaskOf(task).PullRequest!.Number);
    }

    [Fact]
    public async Task A_tarefa_informada_precisa_ter_a_branch_do_pull_request()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync(branch: "feat/outra");
        p.Repo.Pulls.Remove(7);

        var proposal = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete", taskId: task);

        Assert.False(proposal.CanConfirm);
        Assert.Contains(proposal.Preconditions, item => item is { Id: "task_branch", Status: "blocked" });
        var unknown = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete", taskId: "tsk-000000000000");
        Assert.False(unknown.CanConfirm);
        Assert.Contains(unknown.Preconditions, item => item is { Id: "task_branch", Status: "blocked" });
        Assert.Empty(p.Repo.Writes);
    }

    [Fact]
    public async Task Sem_tarefa_informada_a_que_tem_a_branch_e_a_ligada_e_sem_nenhuma_nada_e_registrado()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync();
        p.Repo.Pulls.Remove(7);

        var linked = await p.PrepareAsync(PrActions.Create, title: "Frete", body: "Corpo.", head: "feat/frete");
        Assert.Equal(task, linked.TaskId);

        p.Repo.Branches.Add("feat/solta");
        var loose = await p.PrepareAsync(PrActions.Create, title: "Solta", body: "Corpo.", head: "feat/solta");
        Assert.Null(loose.TaskId);
        Assert.True(loose.CanConfirm);
        var result = await p.ConfirmAsync(loose);
        Assert.Null(result.Cycle);
    }

    [Fact]
    public async Task Mesclar_registra_o_resultado_como_artefato_auxiliar_sem_mudar_os_passos()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync();
        p.Repo.Pulls.Remove(7);
        await p.RunAsync(PrActions.Create, title: "ABC-1: frete", body: "Corpo.", head: "feat/frete", taskId: task);
        var stepsBefore = p.TaskOf(task).Steps.Select(step => (step.Id, step.State)).ToList();

        var result = await p.RunAsync(PrActions.Merge, 1, taskId: task);

        Assert.True(result.Cycle is { Registered: true, StepAdvanced: false }, Json(result.Cycle!));
        var merge =Assert.Single(p.TaskOf(task).Artifacts, item => item.Kind == AuxiliaryArtifactKinds.PrMerge);
        Assert.Equal(("pr-1", "squash", "true", "spock"), (merge.Ref, merge.Facts["method"], merge.Facts["merged"], merge.Facts["origin"]));
        Assert.Equal(stepsBefore, p.TaskOf(task).Steps.Select(step => (step.Id, step.State)).ToList());
    }

    [Fact]
    public async Task Comentar_aprovar_e_pedir_alteracoes_nao_mexem_na_tarefa()
    {
        var p = await Start();
        var task = await p.ReadyTaskAsync();
        var before = p.TaskOf(task);

        await p.RunAsync(PrActions.Comment, 7, body: "Um comentário.", taskId: task);
        await p.RunAsync(PrActions.Approve, 7, taskId: task);

        var after = p.TaskOf(task);
        Assert.Equal(before.Artifacts.Count, after.Artifacts.Count);
        Assert.Equal(before.Steps.Select(step => step.State), after.Steps.Select(step => step.State));
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Fonte
    // ------------------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Projeto_sem_fonte_de_pull_requests_nao_tem_o_que_operar()
    {
        var p = await Start();

        var error = await Refused(() => p.PrepareAsync(PrActions.Comment, 7, body: "x", projectId: p.H.OtherProjectId));

        Assert.Equal("PR_SOURCE_NOT_FOUND", error.Code);
        Assert.Empty(p.Repo.Reads);
    }
}
