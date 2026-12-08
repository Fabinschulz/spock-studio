using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Quality.Assessment.Data;

public static class DataContract
{
    // Muda só com incompatibilidade: quem lê um registro antigo confere esta versão antes de interpretá-lo.
    public const string Version = "quality.data.v1";
}

/// <summary>
/// O banco, o schema ou o tenant que separa os dados de teste dos dados de verdade. A aplicação em teste usa outra conexão, então
/// uma transação do Spock não isola nada: o que isola é o ambiente, e quem sabe qual é a pessoa. O motor repete o que ela disse e
/// avisa quando não há nenhum.
/// </summary>
public static class DataIsolation
{
    public const string Database = "database";
    public const string Schema = "schema";
    public const string Tenant = "tenant";
    // Nada separa os dados de teste dos demais: a pessoa sabe e aceita.
    public const string Shared = "shared";

    public static bool IsKnown(string? kind) => kind is Database or Schema or Tenant or Shared;

    public static string Statement(string kind) => kind switch
    {
        Database => "Os dados de teste ficam num banco só de teste. As linhas que o Spock cria não se misturam com as de ninguém.",
        Schema => "Os dados de teste ficam num schema só de teste. As linhas que o Spock cria não se misturam com as de ninguém, mas o banco é compartilhado.",
        Tenant => "Os dados de teste ficam num tenant só de teste. O isolamento depende de a aplicação separar os tenants.",
        _ => "Nada separa estes dados de teste dos demais: o banco é compartilhado e a aplicação em teste usa a mesma conexão. As linhas que o Spock cria ficam visíveis para quem mais usa esse banco até a limpeza."
    };
}

/// <param name="ConnectionId">O banco do projeto (o id que o cadastro de conexões já usa). O endereço e a senha de leitura continuam lá.</param>
/// <param name="MarkedAsTest">A pessoa disse que esta conexão é de teste. Sem isso o motor não escreve nada.</param>
/// <param name="Isolation">Um de <see cref="DataIsolation"/>.</param>
/// <param name="Note">O nome do banco, do schema ou do tenant de teste, como a pessoa o descreveu. É só texto, para o relatório.</param>
public sealed record DataTarget(string ConnectionId, bool MarkedAsTest, string Isolation, string? Note, DateTimeOffset MarkedAt);

public static class DataValueKinds
{
    public const string Literal = "literal";
    public const string Null = "null";
    // O valor de uma coluna de uma operação anterior do mesmo plano (a chave que o banco gerou, por exemplo).
    public const string Ref = "ref";

    public static readonly IReadOnlyList<string> All = [Literal, Null, Ref];
}

public static class DataOperationKinds
{
    // O vocabulário é fechado: o motor escreve estas operações e nenhuma outra.
    public const string Insert = "insert";
}

/// <param name="Value">Só em literal. Sempre texto: o motor lê conforme o tipo da coluna (inteiro, decimal, booleano, data, texto).</param>
/// <param name="Op">Só em ref: o id da operação anterior.</param>
/// <param name="Column">Só em ref: a coluna dessa operação.</param>
public sealed record DataValue(string Kind, string? Value = null, string? Op = null, string? Column = null);

public sealed record DataField(string Column, DataValue Value);

public sealed record DataOperation(string Id, string Kind, string Table, IReadOnlyList<DataField> Fields);

public sealed record DataPlan(string Contract, IReadOnlyList<DataOperation> Operations);

/// <param name="Hash">SHA-256 do plano normalizado: a aprovação da pessoa vale para ele.</param>
public sealed record StoredDataPlan(string Hash, DateTimeOffset At, DataPlan Plan);

public static class DataPlanHash
{
    public static string Of(DataPlan plan) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(plan, IntegrationJson.Options)))).ToLowerInvariant();
}

public sealed record DataPlanProblem(string Code, string Where, string Message);

public sealed record DataPlanCheck(DataPlan? Plan, string? Hash, IReadOnlyList<DataPlanProblem> Problems)
{
    public bool Accepted => Plan is not null && Problems.Count == 0;
}

public sealed record DataPlanSubmission(StoredDataPlan? Stored, IReadOnlyList<DataPlanProblem> Problems)
{
    public bool Accepted => Stored is not null;
}

public static class DataPlanProblems
{
    public const string Empty = "DATA_PLAN_EMPTY";
    public const string Contract = "DATA_PLAN_CONTRACT";
    public const string Unreadable = "DATA_PLAN_UNREADABLE";
    public const string TooManyOperations = "DATA_PLAN_TOO_MANY_OPERATIONS";
    public const string OperationId = "DATA_OPERATION_ID_INVALID";
    public const string OperationDuplicate = "DATA_OPERATION_ID_DUPLICATE";
    public const string OperationKind = "DATA_OPERATION_KIND_UNKNOWN";
    public const string TableUnknown = "DATA_TABLE_UNKNOWN";
    public const string TableWithoutKey = "DATA_TABLE_WITHOUT_KEY";
    public const string ColumnUnknown = "DATA_COLUMN_UNKNOWN";
    public const string ColumnDuplicate = "DATA_COLUMN_DUPLICATE";
    public const string ColumnNotWritable = "DATA_COLUMN_NOT_WRITABLE";
    public const string ColumnUnsupported = "DATA_COLUMN_TYPE_UNSUPPORTED";
    public const string ColumnSensitive = "DATA_COLUMN_SENSITIVE";
    public const string ColumnMissing = "DATA_COLUMN_REQUIRED";
    public const string ValueInvalid = "DATA_VALUE_INVALID";
    public const string ValueNull = "DATA_VALUE_NULL_NOT_ALLOWED";
    public const string RefInvalid = "DATA_REF_INVALID";
    public const string SecretInValue = "DATA_SECRET_IN_VALUE";
}

public static class DataErrors
{
    public const string TargetMissing = "DATA_TARGET_MISSING";
    public const string NotMarkedAsTest = "DATA_NOT_MARKED_AS_TEST";
    public const string IsolationUnknown = "DATA_ISOLATION_UNKNOWN";
    public const string EngineUnsupported = "DATA_ENGINE_UNSUPPORTED";
    public const string ConnectionUnavailable = "DATA_CONNECTION_UNAVAILABLE";
    public const string CredentialsInvalid = "DATA_CREDENTIALS_INVALID";
    public const string CredentialsNotApplicable = "DATA_CREDENTIALS_NOT_APPLICABLE";
    public const string CredentialsMissing = "DATA_CREDENTIALS_MISSING";
    public const string SchemaUnavailable = "DATA_SCHEMA_UNAVAILABLE";
    public const string PlanMissing = "DATA_PLAN_MISSING";
    public const string PlanNotApproved = "DATA_PLAN_NOT_APPROVED";
    public const string PlanChanged = "DATA_PLAN_CHANGED";
    public const string PlanInvalid = "DATA_PLAN_INVALID";
    public const string IsolationNotAccepted = "DATA_ISOLATION_NOT_ACCEPTED";
    public const string CleanupPending = "DATA_CLEANUP_PENDING";
    public const string RunInProgress = "DATA_RUN_IN_PROGRESS";
    public const string NothingToClean = "DATA_NOTHING_TO_CLEAN";
}

// Os códigos fechados do que o banco recusou. A mensagem do driver não entra em lugar nenhum: o detalhe de uma violação de
// unicidade traz o valor da linha.
public static class DataWriteCodes
{
    public const string Unique = "DATA_UNIQUE_VIOLATION";
    public const string ForeignKey = "DATA_FOREIGN_KEY_VIOLATION";
    public const string NotNull = "DATA_NOT_NULL_VIOLATION";
    public const string Check = "DATA_CHECK_VIOLATION";
    public const string ValueRejected = "DATA_VALUE_REJECTED";
    public const string Permission = "DATA_PERMISSION_DENIED";
    public const string Authentication = "DATA_AUTHENTICATION_FAILED";
    public const string Connection = "DATA_CONNECTION_FAILED";
    public const string Failed = "DATA_WRITE_FAILED";
    public const string Timeout = "DATA_TIMEOUT";
    public const string SchemaChanged = "DATA_SCHEMA_CHANGED";
    public const string DeleteAmbiguous = "DATA_DELETE_AMBIGUOUS";
    public const string Interrupted = "DATA_INTERRUPTED";
    public const string Cancelled = "DATA_CANCELLED";
    public const string PrepareFailed = "DATA_PREPARE_FAILED";
}
