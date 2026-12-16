using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Application.Repositories;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A limpeza automática (ligada de partida) sobre git de verdade: mesma política da retenção, disparada uma vez por dia, só do que é
// abandonado e seguro. O tempo é o do relógio de teste.
public sealed class AutoCleanupTests : IDisposable
{
    private readonly RepositoryRig _rig = new();
    private bool _ready;

    public void Dispose() => _rig.Dispose();

    private AutoCleanupService Auto => _rig.Services.AutoCleanup;

    private async Task<PreparedWorkspace> PreparedAsync(string branch)
    {
        if (!_ready)
        {
            _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
            _rig.Authorize();
            _ready = true;
        }
        var outcome = await _rig.PrepareAsync(branch);
        Assert.Equal(PreparationStates.Ready, outcome.State);
        return outcome.Workspace!;
    }

    private void Age(int days) => _rig.Clock.UtcNow = _rig.Clock.UtcNow.AddDays(days);

    [Fact]
    public void Vem_ligada_de_partida_com_a_idade_padrao()
    {
        var state = Auto.Get();

        Assert.True(state.Settings.Enabled);
        Assert.Equal(AutoCleanupService.DefaultIdleDays, state.Settings.MinIdleDays);
        Assert.Null(state.LastRun);
    }

    [Fact]
    public async Task Desligada_pela_pessoa_nao_apaga_nada_por_mais_antigo_que_seja()
    {
        var workspace = await PreparedAsync("spock/app-1-velha");
        Auto.Configure(false, null);
        Age(400);

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.False(state.Settings.Enabled);
        Assert.False(state.Ran);
        Assert.True(Directory.Exists(workspace.WorkingDirectory));
    }

    [Fact]
    public async Task Remove_so_o_abandonado_e_seguro_e_guarda_a_evidencia_automatica()
    {
        var safe = await PreparedAsync("spock/app-1-segura");
        var dirty = await PreparedAsync("spock/app-2-suja");
        File.WriteAllText(Path.Combine(dirty.WorkingDirectory, "meio.txt"), "trabalho pela metade\n");
        var unpushed = await PreparedAsync("spock/app-3-nao-enviada");
        _rig.Lab.Commit(unpushed.WorkingDirectory, "feito.txt", "pronto\n", "feito");
        Age(40);
        var recent = await PreparedAsync("spock/app-4-recente");

        var state = await Auto.RunIfDueAsync(CancellationToken.None);

        Assert.True(state.Ran);
        var removed = Assert.Single(state.LastRun!.Removed);
        Assert.Equal(safe.WorkspaceId, removed.WorkspaceId);
        Assert.Empty(state.LastRun.Failed);
        Assert.False(Directory.Exists(safe.WorkingDirectory));
        Assert.True(Directory.Exists(dirty.WorkingDirectory));
        Assert.True(Directory.Exists(unpushed.WorkingDirectory));
        Assert.True(Directory.Exists(recent.WorkingDirectory));
        var evidence = JsonNode.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(safe.WorkingDirectory)!, "descartado.json")))!;
        Assert.Equal(DiscardReasons.AutoRetention, evidence["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task Roda_no_maximo_uma_vez_por_dia()
    {
        await PreparedAsync("spock/app-1-primeira");
        Auto.Configure(true, null);
        Age(40);
        var first = await Auto.RunIfDueAsync(CancellationToken.None);
        Assert.True(first.Ran);

        // Um ambiente que fica abandonado logo depois da primeira rodada espera a próxima, que só vence em 24 horas.
        var later = await PreparedAsync("spock/app-2-segunda");
        Age(40);
        _rig.Clock.UtcNow = first.LastRun!.At.AddHours(23);
        var tooSoon = await Auto.RunIfDueAsync(CancellationToken.None);
        Assert.False(tooSoon.Ran);
        Assert.True(Directory.Exists(later.WorkingDirectory));

        _rig.Clock.UtcNow = first.LastRun.At.AddHours(25);
        Assert.True((await Auto.RunIfDueAsync(CancellationToken.None)).Ran);
    }

    [Fact]
    public void A_idade_minima_nunca_fica_abaixo_da_da_retencao_e_a_escolha_sobrevive_a_reiniciar()
    {
        Assert.Throws<ParamException>(() => Auto.Configure(true, AutoCleanupService.MinIdleDaysFloor - 1));
        Assert.Throws<ParamException>(() => Auto.Configure(true, AutoCleanupService.MinIdleDaysCeiling + 1));

        Auto.Configure(true, 45);

        var restarted = new AutoCleanupService(_rig.Services.Retention, new LocalFileSystem(), _rig.Project.DataDir, _rig.Clock).Get();
        Assert.True(restarted.Settings.Enabled);
        Assert.Equal(45, restarted.Settings.MinIdleDays);
    }

    [Fact]
    public void Arquivo_ilegivel_fica_desligado_porque_nao_da_para_saber_a_escolha()
    {
        File.WriteAllText(Path.Combine(_rig.Project.DataDir, "auto-cleanup.json"), "{ isto não é json");

        var state = Auto.Get();

        Assert.False(state.Settings.Enabled);
        Assert.Equal(AutoCleanupService.DefaultIdleDays, state.Settings.MinIdleDays);
    }
}
