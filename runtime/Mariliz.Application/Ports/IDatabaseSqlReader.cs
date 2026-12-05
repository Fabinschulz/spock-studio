using Mariliz.Application.Databases;

namespace Mariliz.Application.Ports;

public interface IDatabaseSqlReader
{
    Task<DatabaseQueryResult> QueryAsync(DatabaseConnection connection, string? password, string projectRoot, string sql, int maxRows, CancellationToken ct);

    Task<DatabaseSchemaResult> SchemaAsync(DatabaseConnection connection, string? password, string projectRoot, CancellationToken ct);
}