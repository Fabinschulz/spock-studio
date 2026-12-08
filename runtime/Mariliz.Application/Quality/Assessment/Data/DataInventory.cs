namespace Mariliz.Application.Quality.Assessment.Data;

public static class InventoryStates
{
    // O Spock está inserindo esta linha. Se o motor cair aqui, ninguém sabe se a linha existe: ela não tem chave e a limpeza não a toca.
    public const string Pending = "pending";
    // O banco confirmou a linha e o Spock guardou a chave. Só estas a limpeza apaga.
    public const string Created = "created";
    public const string Cleaned = "cleaned";
    // A linha já não existia na hora da limpeza: foi apagada por outra via. O Spock não tocou em nada.
    public const string Missing = "missing";
    // A limpeza não conseguiu apagar. A linha continua no banco e no inventário.
    public const string CleanupFailed = "cleanup_failed";
    // O banco recusou a inserção. Nada foi criado.
    public const string Failed = "failed";
}

/// <param name="Key">Vazia enquanto a linha está pendente ou se a inserção falhou.</param>
/// <param name="Code">O motivo fechado de uma falha (inserção ou limpeza). Nunca a mensagem do banco.</param>
public sealed record InventoryEntry(int Seq, string OpId, string Table, IReadOnlyList<KeyPart> Key, string State, string? Code, DateTimeOffset At);

/// <summary>
/// O que o Spock criou no banco de teste e o que já limpou. É gravado antes e depois de cada inserção e de cada exclusão, para que uma
/// queda no meio não esconda uma linha. A limpeza apaga só o que está aqui, e só o que o banco confirmou ter criado.
/// </summary>
/// <param name="PrepareCode">Por que a preparação parou antes do fim do plano; nulo quando todas as operações entraram.</param>
/// <param name="CleanupCode">Por que a limpeza não terminou, quando não terminou.</param>
public sealed record DataInventory(
    string Contract,
    string AssessmentId,
    string ConnectionId,
    string Engine,
    string Isolation,
    string? Note,
    string? RunId,
    string PlanHash,
    DateTimeOffset StartedAt,
    DateTimeOffset? CleanupFinishedAt,
    string? PrepareCode,
    string? CleanupCode,
    IReadOnlyList<InventoryEntry> Entries)
{
    // O que ainda pode estar no banco por obra do Spock: criada e não limpa, ou de estado desconhecido.
    public int Remaining => Entries.Count(entry => entry.State is InventoryStates.Created or InventoryStates.CleanupFailed or InventoryStates.Pending);

    public int Created => Entries.Count(entry => entry.State is InventoryStates.Created or InventoryStates.Cleaned or InventoryStates.Missing or InventoryStates.CleanupFailed);

    public int Cleaned => Entries.Count(entry => entry.State is InventoryStates.Cleaned);
}

/// <summary>O alvo, o plano de dados e o inventário de uma avaliação, na pasta dela. Apagar a avaliação os apaga.</summary>
public interface IAssessmentDataStore
{
    void SaveTarget(string projectId, string assessmentId, DataTarget target);

    DataTarget? FindTarget(string projectId, string assessmentId);

    void ClearTarget(string projectId, string assessmentId);

    void SavePlan(string projectId, string assessmentId, StoredDataPlan plan);

    // Só devolve um plano cujo hash confere com o conteúdo.
    StoredDataPlan? FindPlan(string projectId, string assessmentId);

    void ClearPlan(string projectId, string assessmentId);

    void SaveInventory(string projectId, string assessmentId, DataInventory inventory);

    DataInventory? FindInventory(string projectId, string assessmentId);
}
