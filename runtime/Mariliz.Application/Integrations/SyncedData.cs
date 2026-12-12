using System.Text.Json;
using Mariliz.Core.Text;

namespace Mariliz.Application.Integrations;

// Um arquivo por integração, dentro da pasta de dados do projeto dela: dados de projetos diferentes nunca compartilham arquivo.
public sealed class SyncedData
{
    public const int MaxHistory = 50;

    // A próxima sincronização pede ao provedor só o que mudou desde então.
    public DateTimeOffset? Checkpoint { get; set; }

    public Dictionary<string, StoredWorkItem> Items { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Mais recente primeiro.</summary>
    public List<SyncExecution> History { get; set; } = [];

    // Repetir a mesma leitura não duplica nem altera nada: o item só muda quando o conteúdo mudou.
    public UpsertOutcome Upsert(WorkItem item, DateTimeOffset at)
    {
        var key = KeyOf(item);
        Items.TryGetValue(key, out var stored);
        // A lista de issues não traz o detalhe do pull request: reler o item não pode apagar o que a sincronização já leu dele.
        if (item.PullRequest is null && stored?.Item.PullRequest is { } kept) item = item with { PullRequest = kept };
        if (item.Detail is { } detail && stored?.Item.Detail is not null) item = item with { Detail = detail.Preserving(stored.Item.Detail) };
        var hash = Hashing.Sha256(JsonSerializer.Serialize(item, IntegrationJson.Options));
        if (stored is null)
        {
            Items[key] = new StoredWorkItem(item, hash, at, at);
            return UpsertOutcome.Created;
        }

        var changed = stored.Hash != hash;
        Items[key] = changed ? new StoredWorkItem(item, hash, stored.FirstSyncedAt, at) : stored with { SyncedAt = at };
        return changed ? UpsertOutcome.Updated : UpsertOutcome.Unchanged;
    }

    public int RemoveKindsOutside(IReadOnlyList<string> kinds)
    {
        var outside = Items.Where(pair => !kinds.Contains(pair.Value.Item.Kind)).Select(pair => pair.Key).ToList();
        foreach (var key in outside) Items.Remove(key);
        return outside.Count;
    }

    public void Record(SyncExecution execution)
    {
        var index = History.FindIndex(e => e.Id == execution.Id);
        if (index >= 0) History[index] = execution;
        else History.Insert(0, execution);
        if (History.Count > MaxHistory) History.RemoveRange(MaxHistory, History.Count - MaxHistory);
    }

    // A data do item mais novo não serve de data da fonte: uma sincronização que falha no meio deixa itens recém-lidos
    // ao lado de itens velhos, e uma que termina sem mudanças não toca em nenhum.
    public DateTimeOffset? LastCompleteAt =>
        History.FirstOrDefault(sync => sync.Status == SyncStatus.Succeeded && sync.FinishedAt is not null)?.FinishedAt;

    /// <summary>Até quando os dados valem: a última sincronização completa ou, sem nenhuma, a leitura mais recente.</summary>
    public DateTimeOffset? AsOf => LastCompleteAt ?? (Items.Count == 0 ? null : Items.Values.Max(item => item.SyncedAt));

    private static string KeyOf(WorkItem item) => $"{item.Kind}:{item.ExternalId}";
}
