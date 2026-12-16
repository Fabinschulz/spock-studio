using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;

namespace Mariliz.Application.Quality.Assessment.Data;

public sealed partial class TestDataService
{
    // Preparar os dados, inseri-los e limpá-los: a parte que fala com o banco de teste.
    /// <summary>
    /// As conferências que não pedem o banco, na hora do pedido de execução: o erro volta para a pessoa em vez de virar falha de uma execução
    /// em segundo plano.
    /// </summary>
    public void RequireReady(AssessmentRecord record, DataApproval? approval)
    {
        var plan = store.FindPlan(record.ProjectId, record.Id) ?? throw new EngineException(DataErrors.PlanMissing, "A avaliação não tem plano de dados.");
        if (approval is null)
            throw new EngineException(DataErrors.PlanNotApproved, "Esta avaliação tem um plano de dados que a pessoa ainda não aprovou. Aprove o plano de dados ou apague-o antes de executar.");
        if (!string.Equals(plan.Hash, approval.PlanHash, StringComparison.Ordinal))
            throw new EngineException(DataErrors.PlanChanged, "O plano de dados mudou depois da aprovação. Revise e aprove de novo.");
        var target = store.FindTarget(record.ProjectId, record.Id);
        if (target is not { MarkedAsTest: true }) throw MissingTarget();
        if (target.Isolation == DataIsolation.Shared && !approval.AcceptSharedIsolation)
            throw new EngineException(DataErrors.IsolationNotAccepted, "Nada separa os dados de teste dos demais neste banco. Confirme que você sabe disso para executar.");
        if (Cleanable(store.FindInventory(record.ProjectId, record.Id)) > 0)
            throw new EngineException(DataErrors.CleanupPending, "Há linhas de uma execução anterior que ainda não foram apagadas. Limpe antes de executar de novo.");
        var engine = ResolveConnection(record.ProjectId, target.ConnectionId).Connection.Engine;
        if (!driver.Supports(engine)) throw new EngineException(DataErrors.EngineUnsupported, $"O Spock ainda não escreve dados de teste em bancos {engine}.");
        if (DatabaseEngines.IsNetwork(engine) && writeSecrets.Find(record.Id) is null)
            throw new EngineException(DataErrors.CredentialsMissing, "Informe o usuário e a senha de escrita do banco de teste. Eles ficam só na memória e não são os de leitura.");
    }

    /// <summary>
    /// Cria as linhas do plano, uma por vez, gravando o inventário antes e depois de cada uma. Se uma operação falhar, o que já entrou fica
    /// no inventário e a execução dos cenários não começa. Quem chama limpa em seguida, de qualquer jeito que a execução termine.
    /// </summary>
    public async Task<DataPreparation> PrepareAsync(AssessmentRecord record, string runId, CancellationToken ct)
    {
        if (!_busy.TryAdd(record.Id, 0)) throw new EngineException(DataErrors.RunInProgress, "Os dados de teste desta avaliação já estão sendo preparados ou limpos.");
        var projectId = record.ProjectId;
        DataPreparation? preparation = null;
        try
        {
            var plan = store.FindPlan(projectId, record.Id) ?? throw new EngineException(DataErrors.PlanMissing, "A avaliação não tem plano de dados.");
            var target = store.FindTarget(projectId, record.Id) ?? throw MissingTarget();
            var inventory = new DataInventory(DataContract.Version, record.Id, target.ConnectionId, "", target.Isolation, target.Note, runId, plan.Hash, clock.UtcNow, null, null, null, []);
            DatabaseTarget resolved;
            DataSchema schema;
            try
            {
                resolved = ResolveConnection(projectId, target.ConnectionId);
                inventory = inventory with { Engine = resolved.Connection.Engine };
                schema = await ReadSchemaAsync(resolved, ct);
            }
            catch (EngineException failure) when (failure.Code is DataErrors.SchemaUnavailable or DataErrors.ConnectionUnavailable)
            {
                return Failed(projectId, inventory, null, failure.Code);
            }

            // O schema pode ter mudado depois que a pessoa aprovou: o plano é conferido de novo, contra o que o banco tem agora.
            var recheck = DataPlanValidator.Check(plan.Plan, schema, Secrets(record.Id));
            if (!recheck.Accepted || recheck.Hash != plan.Hash) return Failed(projectId, inventory, schema, DataErrors.PlanInvalid);

            ITestDataSession session;
            try
            {
                session = await driver.OpenWriterAsync(resolved.Connection, writeSecrets.Find(record.Id), resolved.Root, ct);
            }
            catch (DataWriteException failure)
            {
                return Failed(projectId, inventory, schema, failure.Code);
            }

            preparation = new DataPreparation(projectId, inventory, schema, session);
            Persist(preparation);
            try
            {
                await InsertAllAsync(plan.Plan, schema, preparation);
            }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // O que já entrou está no inventário: a execução dos cenários não começa e a limpeza roda do mesmo jeito.
                preparation.Inventory = preparation.Inventory with { PrepareCode = DataWriteCodes.PrepareFailed };
                Persist(preparation);
            }
            audit.Record(AuditActions.QualityDataPrepared, new JsonObject
            {
                ["projectId"] = projectId, ["assessmentId"] = record.Id, ["planned"] = plan.Plan.Operations.Count, ["created"] = preparation.Inventory.Created, ["code"] = preparation.Inventory.PrepareCode
            });
            return preparation;
        }
        catch
        {
            _busy.TryRemove(record.Id, out _);
            if (preparation?.Session is { } open) await open.DisposeAsync();
            throw;
        }
    }

    /// <summary>Apaga o que o inventário diz ter criado, na ordem inversa, e solta a conexão. Chamada sempre, mesmo com a execução cancelada.</summary>
    public async Task CleanupAsync(DataPreparation preparation, CancellationToken ct)
    {
        try
        {
            if (preparation.Session is not null && preparation.Schema is not null)
                await CleanEntriesAsync(preparation, preparation.Schema, preparation.Session, ct);
            else
            {
                // Sem conexão (a preparação nem chegou a abri-la): o que houver no inventário continua no inventário.
                preparation.Inventory = preparation.Inventory with { CleanupFinishedAt = clock.UtcNow, CleanupCode = Cleanable(preparation.Inventory) > 0 ? DataWriteCodes.Connection : null };
                Persist(preparation);
            }
        }
        finally
        {
            if (preparation.Session is { } session) await session.DisposeAsync();
            preparation.Session = null;
            _busy.TryRemove(preparation.Inventory.AssessmentId, out _);
        }
    }

    /// <summary>A pessoa pede a limpeza: depois de uma queda, ou quando a primeira tentativa deixou linhas. Pede a credencial de escrita de novo se ela já saiu da memória.</summary>
    public async Task<DataView> CleanNowAsync(string projectId, string assessmentId, CancellationToken ct)
    {
        var record = assessments.Detail(projectId, assessmentId).Assessment;
        RequireIdle(record);
        var inventory = store.FindInventory(projectId, record.Id);
        if (inventory is null || Cleanable(inventory) == 0)
            throw new EngineException(DataErrors.NothingToClean, "Não há linhas criadas por esta avaliação para apagar.");
        if (!_busy.TryAdd(record.Id, 0)) throw new EngineException(DataErrors.RunInProgress, "Os dados de teste desta avaliação já estão sendo preparados ou limpos.");
        try
        {
            var resolved = ResolveConnection(projectId, inventory.ConnectionId);
            if (DatabaseEngines.IsNetwork(resolved.Connection.Engine) && writeSecrets.Find(record.Id) is null)
                throw new EngineException(DataErrors.CredentialsMissing, "Informe o usuário e a senha de escrita do banco de teste para limpar. Eles ficam só na memória e não são os de leitura.");
            var schema = await ReadSchemaAsync(resolved, ct);
            ITestDataSession session;
            try
            {
                session = await driver.OpenWriterAsync(resolved.Connection, writeSecrets.Find(record.Id), resolved.Root, ct);
            }
            catch (DataWriteException failure)
            {
                throw new EngineException(failure.Code, "Não foi possível abrir o banco de teste para a limpeza. Confira a credencial de escrita e o endereço.");
            }

            var preparation = new DataPreparation(projectId, inventory, schema, session);
            try
            {
                await CleanEntriesAsync(preparation, schema, session, ct);
            }
            finally
            {
                await session.DisposeAsync();
            }
        }
        finally
        {
            _busy.TryRemove(record.Id, out _);
        }
        return Build(record);
    }

    // Preparar os dados deixa a credencial de escrita na memória enquanto restar linha a limpar: sem ela a limpeza não acontece. Quando o
    // inventário fica limpo, ela sai. O prazo de 4 horas da memória vale de qualquer jeito.
    public void ReleaseWriteCredentials(string projectId, string assessmentId)
    {
        if (Cleanable(store.FindInventory(projectId, assessmentId)) == 0) DiscardWrite(projectId, assessmentId, "cleanup_finished");
    }

    public static int Cleanable(DataInventory? inventory) =>
        inventory?.Entries.Count(entry => entry.State is InventoryStates.Created or InventoryStates.CleanupFailed) ?? 0;

    private async Task InsertAllAsync(DataPlan plan, DataSchema schema, DataPreparation preparation)
    {
        var known = new Dictionary<string, Dictionary<string, string?>>(StringComparer.Ordinal);
        var seq = 0;
        foreach (var operation in plan.Operations)
        {
            var table = schema.Find(operation.Table)!;
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            var typed = new List<TypedValue>();
            foreach (var field in operation.Fields)
            {
                var column = table.Find(field.Column)!;
                var text = field.Value.Kind switch
                {
                    DataValueKinds.Literal => field.Value.Value,
                    DataValueKinds.Ref => known[field.Value.Op!][field.Value.Column!],
                    _ => null
                };
                values[column.Name] = text;
                typed.Add(new TypedValue(column, text));
            }

            seq++;
            var entry = new InventoryEntry(seq, operation.Id, table.Name, [], InventoryStates.Pending, null, clock.UtcNow);
            preparation.Inventory = preparation.Inventory with { Entries = [.. preparation.Inventory.Entries, entry] };
            Persist(preparation);

            using var timeout = new CancellationTokenSource(StatementTimeout);
            try
            {
                // Sem o cancelamento da execução: uma inserção cortada no meio deixaria a linha em estado desconhecido.
                var key = await preparation.Session!.InsertAsync(table, typed, timeout.Token);
                foreach (var part in key) values[part.Column] = part.Value;
                known[operation.Id] = values;
                Replace(preparation, entry with { Key = key, State = InventoryStates.Created, At = clock.UtcNow });
            }
            catch (DataWriteException failure)
            {
                Replace(preparation, entry with { State = InventoryStates.Failed, Code = failure.Code, At = clock.UtcNow });
                preparation.Inventory = preparation.Inventory with { PrepareCode = failure.Code };
                Persist(preparation);
                return;
            }
            catch (OperationCanceledException)
            {
                // O banco pode ou não ter gravado a linha: ela fica pendente, sem chave, e a limpeza não a toca.
                preparation.Inventory = preparation.Inventory with { PrepareCode = DataWriteCodes.Timeout };
                Persist(preparation);
                return;
            }
            Persist(preparation);
        }
    }

    private async Task CleanEntriesAsync(DataPreparation preparation, DataSchema schema, ITestDataSession session, CancellationToken ct)
    {
        _ = ct;
        var projectId = preparation.ProjectId;
        var assessmentId = preparation.Inventory.AssessmentId;
        string? firstCode = null;
        // A ordem inversa da criação: a linha que depende de outra sai antes dela.
        foreach (var entry in preparation.Inventory.Entries.Where(entry => entry.State is InventoryStates.Created or InventoryStates.CleanupFailed).OrderByDescending(entry => entry.Seq).ToList())
        {
            using var timeout = new CancellationTokenSource(StatementTimeout);
            string state;
            string? code = null;
            try
            {
                var table = schema.Find(entry.Table);
                var keyColumns = table?.Key.Select(column => column.Name).Order(StringComparer.Ordinal).ToList();
                // A chave guardada tem de ser a chave inteira da tabela: uma chave parcial apagaria mais de uma linha.
                if (table is null || keyColumns!.Count == 0 || !entry.Key.Select(part => part.Column).Order(StringComparer.Ordinal).SequenceEqual(keyColumns))
                {
                    state = InventoryStates.CleanupFailed;
                    code = DataWriteCodes.SchemaChanged;
                }
                else
                {
                    var outcome = await session.DeleteAsync(table, entry.Key, timeout.Token);
                    state = outcome == DeleteOutcome.Deleted ? InventoryStates.Cleaned : InventoryStates.Missing;
                }
            }
            catch (DataWriteException failure)
            {
                state = InventoryStates.CleanupFailed;
                code = failure.Code;
            }
            catch (OperationCanceledException)
            {
                state = InventoryStates.CleanupFailed;
                code = DataWriteCodes.Timeout;
            }
            firstCode ??= code;
            Replace(preparation, entry with { State = state, Code = code, At = clock.UtcNow });
            Persist(preparation);
        }
        preparation.Inventory = preparation.Inventory with { CleanupFinishedAt = clock.UtcNow, CleanupCode = firstCode };
        Persist(preparation);
        audit.Record(AuditActions.QualityDataCleaned, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = assessmentId, ["cleaned"] = preparation.Inventory.Cleaned, ["remaining"] = Cleanable(preparation.Inventory), ["code"] = firstCode
        });
    }

    private DataPreparation Failed(string projectId, DataInventory inventory, DataSchema? schema, string code)
    {
        // Sem conexão aberta não há o que limpar, e a ocupação sai junto com o fim da preparação.
        _busy.TryRemove(inventory.AssessmentId, out _);
        var failed = new DataPreparation(projectId, inventory with { PrepareCode = code }, schema, null);
        Persist(failed);
        return failed;
    }

    private static void Replace(DataPreparation preparation, InventoryEntry entry) =>
        preparation.Inventory = preparation.Inventory with { Entries = [.. preparation.Inventory.Entries.Select(item => item.Seq == entry.Seq ? entry : item)] };

    private void Persist(DataPreparation preparation)
    {
        try
        {
            store.SaveInventory(preparation.ProjectId, preparation.Inventory.AssessmentId, preparation.Inventory);
        }
        catch (InvalidOperationException)
        {
            // A avaliação foi apagada no meio: não há onde gravar, e ela não deve renascer.
        }
    }
}
