using Mariliz.Application.Execution;
using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Tests;

// O que cada sinal faz no registro do agente e que estado os fatos dão, sem disco nem git: a tela mostra isto.
public sealed class AgentActivityRulesTests
{
    private const string Branch = "spock/feat/APP-1-painel";
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static AgentWork Work(int ahead = 0, int dirty = 0, DateTimeOffset? commitAt = null, DateTimeOffset? changeAt = null) =>
        new(true, ahead, ahead > 0 ? "abc123abc123" : null, commitAt, dirty, changeAt);

    private static AgentActivityRecord Started(DateTimeOffset at) =>
        AgentActivityRules.Apply(null, Branch, AgentPhases.Started, AgentSignalSources.Agent, "Comecei", "claude-code", null, null, at);

    private static string Status(AgentActivityRecord? record, AgentWork work, AgentPullRequest? pr, DateTimeOffset now) =>
        AgentActivityRules.StatusOf(record, work, pr, now);

    [Fact]
    public void Sem_registro_nem_commit_nem_alteracao_ninguem_trabalhou()
    {
        Assert.Equal(AgentStatuses.None, Status(null, AgentActivityRules.NoWork, null, T0));
        Assert.Equal(AgentStatuses.None, Status(null, Work(), null, T0));
    }

    [Fact]
    public void Com_sinal_recente_o_agente_esta_trabalhando_e_sem_sinal_por_vinte_minutos_esta_parado()
    {
        var record = Started(T0);

        Assert.Equal(AgentStatuses.Working, Status(record, Work(), null, T0.AddMinutes(19)));
        Assert.Equal(AgentStatuses.Stalled, Status(record, Work(), null, T0.AddMinutes(21)));
    }

    [Fact]
    public void Commit_ou_alteracao_na_pasta_renovam_o_relogio_mesmo_sem_aviso_do_agente()
    {
        var record = Started(T0);
        var commit = Work(ahead: 1, commitAt: T0.AddMinutes(30));
        var edit = Work(dirty: 2, changeAt: T0.AddMinutes(30));

        Assert.Equal(AgentStatuses.Working, Status(record, commit, null, T0.AddMinutes(40)));
        Assert.Equal(AgentStatuses.Working, Status(record, edit, null, T0.AddMinutes(40)));
        Assert.Equal(AgentStatuses.Stalled, Status(record, commit, null, T0.AddMinutes(60)));
    }

    [Fact]
    public void Commits_sem_nenhum_aviso_do_agente_ja_contam_como_trabalho()
    {
        Assert.Equal(AgentStatuses.Working, Status(null, Work(ahead: 2, commitAt: T0), null, T0.AddMinutes(5)));
        Assert.Equal(AgentStatuses.Stalled, Status(null, Work(ahead: 2, commitAt: T0), null, T0.AddHours(3)));
        Assert.Equal(AgentStatuses.Working, Status(null, Work(dirty: 1, changeAt: T0), null, T0.AddMinutes(1)));
    }

    [Fact]
    public void Terminou_sem_pull_request_e_concluido_e_o_relogio_nao_importa_mais()
    {
        var record = AgentActivityRules.Apply(Started(T0), Branch, AgentPhases.Done, AgentSignalSources.Agent, "Pronto, falta abrir o PR", null, null, null, T0.AddMinutes(10));

        Assert.Equal(AgentStatuses.Completed, Status(record, Work(ahead: 3), null, T0.AddDays(2)));
        Assert.Equal("Pronto, falta abrir o PR", record.Summary);
        Assert.Equal(T0.AddMinutes(10), record.FinishedAt);
    }

    [Fact]
    public void Pull_request_da_branch_e_entrega_mesmo_sem_o_agente_avisar_e_o_empilhado_mostra_a_base_dele()
    {
        var stacked = new AgentPullRequest(12, "https://example.test/pr/12", "open", "spock/feat/APP-0-anterior", Branch, "provider");

        Assert.Equal(AgentStatuses.Completed, Status(null, Work(ahead: 1, commitAt: T0), stacked, T0.AddDays(1)));
        Assert.Equal(AgentStatuses.Completed, Status(Started(T0), Work(), stacked, T0.AddDays(1)));
    }

    [Theory]
    [InlineData(AgentPhases.Failed, AgentStatuses.Failed)]
    [InlineData(AgentPhases.Blocked, AgentStatuses.Blocked)]
    public void Falha_e_bloqueio_declarados_pedem_atencao(string phase, string expected)
    {
        var record = AgentActivityRules.Apply(Started(T0), Branch, phase, AgentSignalSources.Agent, "Não consegui rodar os testes", null, null, null, T0.AddMinutes(5));

        Assert.Equal(expected, Status(record, Work(ahead: 1, commitAt: T0), null, T0.AddMinutes(6)));
        Assert.Equal("Não consegui rodar os testes", record.Summary);
    }

    [Fact]
    public void O_pull_request_achado_vale_mais_que_a_falha_declarada()
    {
        var failed = AgentActivityRules.Apply(Started(T0), Branch, AgentPhases.Failed, AgentSignalSources.Agent, "Falhou", null, null, null, T0.AddMinutes(5));
        var pr = new AgentPullRequest(3, null, "draft", "develop", Branch, "provider");

        Assert.Equal(AgentStatuses.Completed, Status(failed, Work(ahead: 1), pr, T0.AddMinutes(30)));
    }

    [Fact]
    public void A_primeira_chamada_as_ferramentas_do_spock_cria_o_registro_e_a_seguinte_so_renova_o_relogio()
    {
        var first = AgentActivityRules.Apply(null, Branch, AgentPhases.Progress, AgentSignalSources.Mcp, null, "claude-code", null, null, T0);
        var second = AgentActivityRules.Apply(first, Branch, AgentPhases.Progress, AgentSignalSources.Mcp, null, "claude-code", null, null, T0.AddMinutes(3));

        Assert.Equal(AgentPhases.Progress, first.Phase);
        Assert.Single(first.Milestones);
        Assert.Equal(AgentPhases.Started, first.Milestones[0].Phase);
        Assert.Equal(T0, second.StartedAt);
        Assert.Equal(T0.AddMinutes(3), second.LastSignalAt);
        Assert.Single(second.Milestones);
    }

    [Fact]
    public void O_sinal_de_vida_nunca_reabre_um_trabalho_encerrado_mas_um_aviso_do_agente_reabre()
    {
        var done = AgentActivityRules.Apply(Started(T0), Branch, AgentPhases.Done, AgentSignalSources.Agent, "Pronto", null, 7, "https://example.test/pr/7", T0.AddMinutes(10));

        var beat = AgentActivityRules.Apply(done, Branch, AgentPhases.Progress, AgentSignalSources.Mcp, null, null, null, null, T0.AddHours(1));
        var rework = AgentActivityRules.Apply(done, Branch, AgentPhases.Progress, AgentSignalSources.Agent, "Voltei para ajustar a revisão", null, null, null, T0.AddHours(2));

        Assert.Equal(done, beat);
        Assert.Equal(AgentPhases.Progress, rework.Phase);
        Assert.Null(rework.FinishedAt);
        Assert.Equal(T0.AddHours(2), rework.StartedAt);
        Assert.Equal(7, rework.PullRequestNumber);
    }

    [Fact]
    public void O_registro_guarda_so_os_marcos_mais_recentes()
    {
        var record = Started(T0);
        for (var index = 1; index <= AgentActivityRules.MaxMilestones + 5; index++)
            record = AgentActivityRules.Apply(record, Branch, AgentPhases.Progress, AgentSignalSources.Agent, $"marco {index}", null, null, null, T0.AddMinutes(index));

        Assert.Equal(AgentActivityRules.MaxMilestones, record.Milestones.Count);
        Assert.Equal($"marco {AgentActivityRules.MaxMilestones + 5}", record.Milestones[^1].Note);
    }

    [Fact]
    public void Nota_com_segredo_e_recusada_e_a_longa_e_cortada_em_uma_linha()
    {
        var secret = Assert.Throws<EngineException>(() => AgentActivityRules.Clean("usei ghp_abcdefghijklmnopqrstuvwxyz0123456789 para entrar", 300, "note"));
        Assert.Equal(AgentErrors.SecretRefused, secret.Code);

        var clean = AgentActivityRules.Clean("linha um\n   linha dois\r\n" + new string('x', 400), AgentActivityRules.MaxNote, "note")!;
        Assert.DoesNotContain('\n', clean);
        Assert.Equal(AgentActivityRules.MaxNote, clean.Length);
        Assert.Null(AgentActivityRules.Clean("   ", 300, "note"));
    }
}
