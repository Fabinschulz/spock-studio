using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment.Data;

/// <param name="PlanHash">A impressão do plano de dados que a pessoa viu e aprovou.</param>
/// <param name="AcceptSharedIsolation">A pessoa leu que nada separa os dados de teste dos demais e aceita. Só vale com isolamento "shared".</param>
public sealed record DataApproval(string PlanHash, bool AcceptSharedIsolation);

/// <param name="Engine">O engine do banco marcado; nulo sem alvo.</param>
/// <param name="WriteCredentialRequired">O banco é de rede: a escrita pede usuário e senha de escrita, separados da senha de leitura.</param>
/// <param name="Cleanable">Linhas que a limpeza ainda pode apagar.</param>
public sealed record DataView(
    DataTarget? Target,
    string? Engine,
    string? IsolationStatement,
    bool WriteCredentialRequired,
    CredentialStatus WriteCredentials,
    StoredDataPlan? Plan,
    DataInventory? Inventory,
    int Cleanable,
    IReadOnlyList<string> Limitations);

/// <summary>O que a preparação deixou: o inventário e, se tudo entrou, a conexão aberta para a limpeza.</summary>
public sealed class DataPreparation(string projectId, DataInventory inventory, DataSchema? schema, ITestDataSession? session)
{
    public string ProjectId { get; } = projectId;

    public DataInventory Inventory { get; internal set; } = inventory;

    public DataSchema? Schema { get; } = schema;

    public ITestDataSession? Session { get; internal set; } = session;

    /// <summary>Por que a execução dos cenários não deve começar. Nulo quando todas as operações do plano entraram.</summary>
    public string? FailureCode => Inventory.PrepareCode;
}

/// <summary>
/// Os dados de teste da avaliação (T6). Primeira escolha continua sendo criar o dado pela própria aplicação, num passo de preparação do
/// cenário; esta é a escrita direta, para quando isso não dá. Só acontece em um banco que a pessoa marcou como de teste, só por operações
/// tipadas (inserir uma linha) conferidas contra o schema lido do banco, só depois de ela aprovar o plano, e cada linha criada vai para um
/// inventário. A limpeza apaga só o que está nele, na ordem inversa, e nunca outra linha. Não há SQL livre em nenhuma parte daqui.
/// </summary>
public sealed class TestDataService(
    QualityAssessmentService assessments,
    DatabaseConnectionService databases,
    ITestDataDatabase driver,
    IAssessmentDataStore store,
    AssessmentSecrets appSecrets,
    AssessmentSecrets writeSecrets,
    IClock clock,
    IAuditLog audit)
{
    public const int MaxNote = 120;
    private static readonly TimeSpan StatementTimeout = TimeSpan.FromSeconds(30);

    // Preparar ou limpar duas vezes ao mesmo tempo tocaria as mesmas linhas.
    private readonly ConcurrentDictionary<string, byte> _busy = new(StringComparer.Ordinal);

    public TestDataService Protect()
    {
        // Uma avaliação com linhas criadas e não limpas não sai da lista nem é apagada: o inventário iria junto.
        assessments.KeepWhen = (projectId, assessmentId) => Cleanable(store.FindInventory(projectId, assessmentId)) > 0;
        return this;
    }

    public DataView View(string projectId, string assessmentId)
    {
        var record = assessments.Detail(projectId, assessmentId).Assessment;
        return Build(record);
    }

    public DataView SetTarget(string projectId, string assessmentId, string connectionId, bool markedAsTest, string isolation, string? note)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        RequireIdle(record);
        if (!markedAsTest)
            throw new EngineException(DataErrors.NotMarkedAsTest, "O Spock só escreve em um banco que a pessoa marcou como de teste. Marque a conexão como de teste para seguir.");
        if (!DataIsolation.IsKnown(isolation))
            throw new EngineException(DataErrors.IsolationUnknown, "Diga como os dados de teste ficam separados dos demais: banco, schema, tenant ou nada (compartilhado).");
        var cleanNote = note?.Trim();
        if (cleanNote is { Length: 0 }) cleanNote = null;
        if (cleanNote is not null && (cleanNote.Length > MaxNote || cleanNote.Any(char.IsControl)))
            throw new EngineException(DataErrors.IsolationUnknown, $"A descrição do banco, schema ou tenant de teste tem no máximo {MaxNote} caracteres, sem quebra de linha.");
        if (cleanNote is not null && Secrets(record.Id).Redact(cleanNote) != cleanNote)
            throw new EngineException(DataErrors.IsolationUnknown, "A descrição traz a senha de teste. Descreva só o nome do banco, schema ou tenant.");

        var target = ResolveConnection(projectId, connectionId);
        if (!driver.Supports(target.Connection.Engine))
            throw new EngineException(DataErrors.EngineUnsupported, $"O Spock ainda não escreve dados de teste em bancos {target.Connection.Engine}. Crie o dado pela própria aplicação, num passo de preparação do cenário.");
        if (Cleanable(store.FindInventory(projectId, record.Id)) > 0)
            throw new EngineException(DataErrors.CleanupPending, "Há linhas criadas por esta avaliação que ainda não foram apagadas. Limpe antes de mudar o banco de teste.");

        var previous = store.FindTarget(projectId, record.Id);
        var next = new DataTarget(connectionId, true, isolation, cleanNote, clock.UtcNow);
        store.SaveTarget(projectId, record.Id, next);
        // Outro banco é outro schema: o plano conferido e a credencial de escrita não valem mais.
        if (previous is not null && previous.ConnectionId != connectionId)
        {
            store.ClearPlan(projectId, record.Id);
            DiscardWrite(projectId, record.Id, "target_changed");
        }
        audit.Record(AuditActions.QualityDataTargetSet, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = record.Id, ["connectionId"] = connectionId, ["isolation"] = isolation, ["engine"] = target.Connection.Engine
        });
        return Build(record);
    }

    public DataView ClearTarget(string projectId, string assessmentId)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        RequireIdle(record);
        if (Cleanable(store.FindInventory(projectId, record.Id)) > 0)
            throw new EngineException(DataErrors.CleanupPending, "Há linhas criadas por esta avaliação que ainda não foram apagadas. Limpe antes de desmarcar o banco de teste.");
        if (store.FindTarget(projectId, record.Id) is null) return Build(record);
        store.ClearTarget(projectId, record.Id);
        store.ClearPlan(projectId, record.Id);
        DiscardWrite(projectId, record.Id, "target_cleared");
        audit.Record(AuditActions.QualityDataTargetCleared, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id });
        return Build(record);
    }

    public DataView SetWriteCredentials(string projectId, string assessmentId, string username, string password)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        var target = store.FindTarget(projectId, record.Id) ?? throw MissingTarget();
        var engine = ResolveConnection(projectId, target.ConnectionId).Connection.Engine;
        if (!DatabaseEngines.IsNetwork(engine))
            throw new EngineException(DataErrors.CredentialsNotApplicable, "Um banco SQLite é um arquivo: não tem usuário nem senha de escrita.");
        if (string.IsNullOrWhiteSpace(username) || username.Length > DatabaseConnectionRules.MaxText || username.Any(c => char.IsControl(c) || c is '"' or '\'' or '`'))
            throw new EngineException(DataErrors.CredentialsInvalid, "O usuário de escrita está vazio, longo demais ou tem aspas ou caracteres de controle.");
        if (password.Length < ValueRedactor.MinLength || password.Length > DatabaseConnectionRules.MaxPassword || password.Any(char.IsControl))
            throw new EngineException(DataErrors.CredentialsInvalid, $"A senha de escrita precisa ter de {ValueRedactor.MinLength} a {DatabaseConnectionRules.MaxPassword} caracteres, sem quebra de linha.");
        writeSecrets.Set(record.Id, new AssessmentCredentials(username.Trim(), password));
        audit.Record(AuditActions.QualityDataCredentialsSet, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id });
        return Build(record);
    }

    public DataView DiscardWriteCredentials(string projectId, string assessmentId)
    {
        var record = assessments.Detail(projectId, assessmentId).Assessment;
        DiscardWrite(projectId, record.Id, "requested");
        return Build(record);
    }

    /// <summary>As tabelas e colunas do banco de teste, para a tela montar o plano. É uma leitura do schema, com a senha de leitura.</summary>
    public async Task<DataSchema> SchemaAsync(string projectId, string assessmentId, CancellationToken ct)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        var target = store.FindTarget(projectId, record.Id) ?? throw MissingTarget();
        return await ReadSchemaAsync(ResolveConnection(projectId, target.ConnectionId), ct);
    }

    public async Task<DataPlanSubmission> SetPlanAsync(string projectId, string assessmentId, JsonNode? planNode, CancellationToken ct)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        RequireIdle(record);
        var target = store.FindTarget(projectId, record.Id) ?? throw MissingTarget();
        DataPlan? plan;
        try
        {
            plan = planNode?.Deserialize<DataPlan>(PlanJson.Strict);
        }
        catch (JsonException failure)
        {
            // Só o caminho do campo: o texto do erro pode trazer pedaços do plano.
            return new DataPlanSubmission(null, [new DataPlanProblem(DataPlanProblems.Unreadable, failure.Path ?? "plan", "O plano de dados não segue o formato: campo desconhecido, ausente ou de tipo errado.")]);
        }

        var schema = await ReadSchemaAsync(ResolveConnection(projectId, target.ConnectionId), ct);
        var check = DataPlanValidator.Check(plan, schema, Secrets(record.Id));
        if (!check.Accepted) return new DataPlanSubmission(null, check.Problems);

        var stored = new StoredDataPlan(check.Hash!, clock.UtcNow, check.Plan!);
        store.SavePlan(projectId, record.Id, stored);
        audit.Record(AuditActions.QualityDataPlanSet, new JsonObject
        {
            ["projectId"] = projectId, ["assessmentId"] = record.Id, ["planHash"] = stored.Hash, ["operations"] = stored.Plan.Operations.Count
        });
        return new DataPlanSubmission(stored, []);
    }

    public StoredDataPlan? GetPlan(string projectId, string assessmentId) =>
        store.FindPlan(projectId, assessments.Detail(projectId, assessmentId).Assessment.Id);

    public DataView ClearPlan(string projectId, string assessmentId)
    {
        var record = assessments.RequireOpen(projectId, assessmentId);
        RequireIdle(record);
        store.ClearPlan(projectId, record.Id);
        return Build(record);
    }

    // Para o relatório: lê só o gravado, sem passar pela autorização de projeto.
    internal DataInventory? FindInventory(string projectId, string assessmentId) => store.FindInventory(projectId, assessmentId);

    public DataInventory? GetInventory(string projectId, string assessmentId) =>
        store.FindInventory(projectId, assessments.Detail(projectId, assessmentId).Assessment.Id);

    /// <summary>Há plano de dados: a execução só roda com a aprovação dele.</summary>
    public bool HasPlan(string projectId, string assessmentId) => store.FindPlan(projectId, assessmentId) is not null;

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

    private DataView Build(AssessmentRecord record)
    {
        var target = store.FindTarget(record.ProjectId, record.Id);
        var inventory = store.FindInventory(record.ProjectId, record.Id);
        string? engine = null;
        if (target is not null)
        {
            try
            {
                engine = ResolveConnection(record.ProjectId, target.ConnectionId).Connection.Engine;
            }
            catch (EngineException)
            {
                // A conexão foi removida depois de marcada: a tela mostra o alvo e o motor recusa a execução.
            }
        }
        var limitations = new List<string>
        {
            "O Spock só escreve por operações tipadas (inserir uma linha numa tabela), conferidas contra o schema lido do banco. Não há SQL livre, e ele nunca altera nem apaga uma linha que não criou.",
            "O Spock não tem como confirmar que o banco marcado é de teste: vale o que a pessoa marcou. Marque só um banco, schema ou tenant que possa receber lixo.",
            "A limpeza apaga só as linhas do inventário, na ordem inversa, pela chave inteira. Se a aplicação criou linhas que apontam para elas, o banco recusa a exclusão: a linha fica no banco e no inventário, e o Spock não apaga em cascata."
        };
        return new DataView(target, engine, target is null ? null : DataIsolation.Statement(target.Isolation), engine is not null && DatabaseEngines.IsNetwork(engine),
            writeSecrets.Status(record.Id), store.FindPlan(record.ProjectId, record.Id), inventory, Cleanable(inventory), limitations);
    }

    private DatabaseTarget ResolveConnection(string projectId, string connectionId)
    {
        try
        {
            return databases.ResolveTarget(projectId, connectionId);
        }
        catch (EngineException failure) when (failure.Code is "DATABASE_NOT_FOUND" or "DATABASE_INVALID" or "DATABASE_PROJECT_WITHOUT_ID")
        {
            throw new EngineException(DataErrors.ConnectionUnavailable, failure.Message);
        }
    }

    private async Task<DataSchema> ReadSchemaAsync(DatabaseTarget target, CancellationToken ct)
    {
        try
        {
            return await driver.ReadSchemaAsync(target.Connection, target.Password, target.Root, ct);
        }
        catch (DataWriteException failure)
        {
            throw new EngineException(DataErrors.SchemaUnavailable, $"Não foi possível ler o schema do banco de teste ({failure.Code}). Confira a conexão do banco e se ele está no ar.");
        }
    }

    private ValueRedactor Secrets(string assessmentId)
    {
        var values = new List<string>();
        foreach (var secrets in new[] { appSecrets, writeSecrets })
            if (secrets.Find(assessmentId) is { } credentials) values.AddRange([credentials.Password, $"{credentials.Username}:{credentials.Password}"]);
        return new ValueRedactor(values);
    }

    private void RequireIdle(AssessmentRecord record)
    {
        if (assessments.Running.ContainsKey(record.Id) || _busy.ContainsKey(record.Id))
            throw new EngineException(DataErrors.RunInProgress, "A avaliação está executando ou limpando os dados de teste. Espere terminar.");
    }

    private void DiscardWrite(string projectId, string assessmentId, string reason)
    {
        if (writeSecrets.Discard(assessmentId))
            audit.Record(AuditActions.QualityDataCredentialsDiscarded, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = assessmentId, ["reason"] = reason });
    }

    private static EngineException MissingTarget() =>
        new(DataErrors.TargetMissing, "Marque primeiro o banco de teste da avaliação. O Spock não escreve em nenhum outro.");
}
