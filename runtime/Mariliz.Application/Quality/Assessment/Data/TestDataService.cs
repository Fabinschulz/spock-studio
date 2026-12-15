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
public sealed partial class TestDataService(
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

    /// <summary>Há plano de dados: a execução só roda com a aprovação dele.</summary>
    public bool HasPlan(string projectId, string assessmentId) => store.FindPlan(projectId, assessmentId) is not null;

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
