using System.Text;
using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Repositories;

public sealed record AutoCleanupSettings(bool Enabled, int MinIdleDays);

public sealed record AutoCleanupRemoved(string WorkspaceId, string ProjectName, string Branch);

public sealed record AutoCleanupRemovedClone(string CloneId, string Repository);

/// <param name="Removed">Os ambientes de tarefa que saíram.</param>
/// <param name="Clones">Os clones gerenciados que saíram (uma baixada inteira para voltar).</param>
/// <param name="Failed">O motivo de cada item que o motor quis limpar e não conseguiu; nada além disso foi apagado.</param>
public sealed record AutoCleanupRun(
    DateTimeOffset At, IReadOnlyList<AutoCleanupRemoved> Removed, IReadOnlyList<string> Failed, IReadOnlyList<AutoCleanupRemovedClone>? Clones = null);

/// <param name="Ran">Se esta chamada rodou a limpeza (ligada e vencida); falso quando está desligada ou já rodou há menos de um dia.</param>
public sealed record AutoCleanupState(AutoCleanupSettings Settings, AutoCleanupRun? LastRun, bool Ran);

/// <summary>
/// A limpeza <b>automática</b>, ligada de partida (a pessoa pode desligar). O app a dispara ao abrir e ela roda no máximo uma vez por dia. Primeiro
/// tira os ambientes de tarefa que a retenção considera <b>seguros</b> (árvore limpa e todos os commits no servidor) e que ou estão abandonados
/// (sem mexida há <see cref="AutoCleanupSettings.MinIdleDays"/> dias ou mais) ou são de uma tarefa <b>concluída</b> (o merge do PR ficou registrado
/// no ciclo). Depois tira os clones gerenciados que ficaram sem ambiente nenhum, também só se estão limpos e sem commit fora do servidor. Usa o mesmo
/// plano e o mesmo descarte da limpeza em lote (sem <c>--force</c>, com evidência), então não existe um segundo caminho que apague. O que saiu
/// fica registrado para a tela dizer à pessoa.
/// </summary>
public sealed class AutoCleanupService(WorkspaceRetention retention, string dataRoot, IClock clock)
{
    /// <summary>Mais cuidadosa que a limpeza pedida pela pessoa: nunca abaixo da idade padrão da retenção.</summary>
    public const int MinIdleDaysFloor = WorkspaceRetention.DefaultIdleDays;
    public const int MinIdleDaysCeiling = 365;
    public const int DefaultIdleDays = 30;
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private const string FileName = "auto-cleanup.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string FilePath => Path.Combine(dataRoot, FileName);

    private sealed record Stored(bool Enabled = true, int MinIdleDays = DefaultIdleDays, AutoCleanupRun? LastRun = null);

    public AutoCleanupState Get()
    {
        var stored = Read();
        return new(new(stored.Enabled, stored.MinIdleDays), stored.LastRun, false);
    }

    public AutoCleanupState Configure(bool? enabled, int? minIdleDays)
    {
        if (minIdleDays is not null and (< MinIdleDaysFloor or > MinIdleDaysCeiling))
            throw new ParamException($"'minIdleDays' da limpeza automática precisa estar entre {MinIdleDaysFloor} e {MinIdleDaysCeiling}.");
        var stored = Read();
        stored = stored with { Enabled = enabled ?? stored.Enabled, MinIdleDays = minIdleDays ?? stored.MinIdleDays };
        Write(stored);
        return new(new(stored.Enabled, stored.MinIdleDays), stored.LastRun, false);
    }

    /// <summary>Roda se estiver ligada e vencida. Falha de um item nunca derruba o resto nem apaga mais do que o plano mostrou.</summary>
    public async Task<AutoCleanupState> RunIfDueAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var stored = Read();
            var settings = new AutoCleanupSettings(stored.Enabled, stored.MinIdleDays);
            var now = clock.UtcNow;
            if (!stored.Enabled || (stored.LastRun is { } last && now - last.At < Interval))
                return new(settings, stored.LastRun, false);

            var plan = await retention.PlanAsync(null, stored.MinIdleDays, ct, automatic: true);
            var chosen = plan.Workspaces.Take(WorkspaceRetention.MaxBatch).ToList();
            var removed = new List<AutoCleanupRemoved>();
            var removedClones = new List<AutoCleanupRemovedClone>();
            var failed = new List<string>();
            if (chosen.Count > 0)
            {
                var outcome = await retention.ApplyAsync(
                    chosen.Select(item => item.WorkspaceId).ToList(), [], stored.MinIdleDays, ct, DiscardReasons.AutoRetention, automatic: true);
                foreach (var result in outcome.Results)
                {
                    var item = chosen.First(candidate => candidate.WorkspaceId == result.Id);
                    if (result.Removed) removed.Add(new(item.WorkspaceId, item.ProjectName, item.Branch));
                    else failed.Add($"{item.Branch}: {result.Reason}");
                }
            }

            // Segunda passada: um clone só fica sem ambiente depois que os ambientes dele saíram, então o plano é refeito.
            var afterEnvironments = chosen.Count > 0 ? await retention.PlanAsync(null, stored.MinIdleDays, ct, automatic: true) : plan;
            var chosenClones = afterEnvironments.Clones.Take(WorkspaceRetention.MaxBatch).ToList();
            if (chosenClones.Count > 0)
            {
                var outcome = await retention.ApplyAsync(
                    [], chosenClones.Select(item => item.CloneId).ToList(), stored.MinIdleDays, ct, DiscardReasons.AutoRetention, automatic: true);
                foreach (var result in outcome.Results)
                {
                    var item = chosenClones.First(candidate => candidate.CloneId == result.Id);
                    if (result.Removed) removedClones.Add(new(item.CloneId, item.Repository));
                    else failed.Add($"{item.Repository}: {result.Reason}");
                }
            }

            var run = new AutoCleanupRun(now, removed, failed, removedClones);
            Write(stored with { LastRun = run });
            return new(settings, run, true);
        }
        finally
        {
            _gate.Release();
        }
    }

    private Stored Read()
    {
        try
        {
            return File.Exists(FilePath) ? JsonSerializer.Deserialize<Stored>(File.ReadAllText(FilePath), Json) ?? new() : new();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException)
        {
            // Arquivo ilegível: não dá para saber se a pessoa a desligou, então fica desligada, o lado seguro.
            return new(Enabled: false);
        }
    }

    private void Write(Stored stored)
    {
        Directory.CreateDirectory(dataRoot);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(stored, Json), new UTF8Encoding(false));
    }
}
