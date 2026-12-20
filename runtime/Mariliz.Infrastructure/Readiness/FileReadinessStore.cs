using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Readiness;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Readiness;

/// <summary>
/// Uma pasta por tarefa em <c>projects/&lt;id&gt;/readiness/&lt;CHAVE&gt;/</c> e um arquivo por rodada (<c>r0001.json</c>). A rodada nunca é reescrita: a
/// seguinte nasce ao lado, com a anterior citada. A trava vale dentro do processo e entre processos. Uma rodada ilegível, de outra tarefa ou cujo hash não confere vai
/// para <c>.corrupt-*</c> e some da lista, sem derrubar as outras.
/// </summary>
public sealed partial class FileReadinessStore(string dataRoot) : IReadinessStore
{
    private static readonly ConcurrentDictionary<string, object> Gates = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\Ar(\d{4})\.json\z")]
    private static partial Regex RoundFile();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,63}\z")]
    private static partial Regex KeyPattern();

    public T Locked<T>(string projectId, Func<T> action)
    {
        var folder = RootOf(projectId);
        var gate = Gates.GetOrAdd(Path.GetFullPath(folder), _ => new object());
        lock (gate)
        {
            Directory.CreateDirectory(folder);
            using var handle = FileLock.Acquire(Path.Combine(folder, ".lock"),
                () => new EngineException(ReadinessErrors.StoreBusy, "A prontidão das tarefas está em uso por outro processo do Spock: tente de novo em instantes."));
            return action();
        }
    }

    public IReadOnlyList<ReadinessRound> Rounds(string projectId, string taskKey)
    {
        var folder = FolderOf(projectId, taskKey);
        if (!Directory.Exists(folder)) return [];
        var rounds = new List<ReadinessRound>();
        foreach (var file in Directory.EnumerateFiles(folder, "r*.json"))
        {
            if (RoundFile().Match(Path.GetFileName(file)) is not { Success: true } name) continue;
            var number = int.Parse(name.Groups[1].Value, CultureInfo.InvariantCulture);
            var round = AtomicFile.ReadJson<ReadinessRound>(file, IntegrationJson.Options, item => IsValid(item, projectId, taskKey, number));
            if (round is not null) rounds.Add(round);
        }
        return [.. rounds.OrderBy(round => round.Round)];
    }

    public void Save(ReadinessRound round)
    {
        if (round.Round is < 1 or > 9999) throw new InvalidOperationException("Rodada inválida.");
        AtomicFile.Write(Path.Combine(FolderOf(round.ProjectId, round.TaskKey), $"r{round.Round:D4}.json"), JsonSerializer.Serialize(round, IntegrationJson.Options));
    }

    public void Compact(string projectId, string taskKey)
    {
        var folder = FolderOf(projectId, taskKey);
        if (!Directory.Exists(folder)) return;
        var rounds = Rounds(projectId, taskKey);
        if (rounds.Count < 2) return;
        var keep = rounds[^1].Round;
        foreach (var round in rounds.Where(round => round.Round != keep))
            File.Delete(Path.Combine(folder, $"r{round.Round:D4}.json"));
    }

    private static bool IsValid(ReadinessRound round, string projectId, string taskKey, int number) =>
        round.Contract == ReadinessContract.Round && round.ProjectId == projectId && string.Equals(round.TaskKey, taskKey, StringComparison.OrdinalIgnoreCase)
        && round.Round == number && round.Questions is not null && round.Impact is not null && round.Model is not null && ReadinessHash.Of(round) == round.Hash;

    private string RootOf(string projectId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(dataRoot, "projects", projectId, "readiness")
            : throw new InvalidOperationException("Id de projeto inválido.");

    private string FolderOf(string projectId, string taskKey) =>
        KeyPattern().IsMatch(taskKey) ? Path.Combine(RootOf(projectId), taskKey.ToUpperInvariant()) : throw new InvalidOperationException("Chave de tarefa inválida.");
}
