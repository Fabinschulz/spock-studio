using System.Data;
using System.Data.Common;
using System.Globalization;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using MySqlConnector;
using Npgsql;

namespace Mariliz.Infrastructure.Databases;

public sealed class DatabaseSqlReader : IDatabaseSqlReader
{
    public async Task<DatabaseQueryResult> QueryAsync(DatabaseConnection connection, string? password, string projectRoot, string sql, int maxRows,
        CancellationToken ct)
    {
        try
        {
            return await ReadQueryAsync(connection, password, projectRoot, sql, maxRows, ct);
        }
        catch (DbException error) when (!ct.IsCancellationRequested)
        {
            throw DatabaseDriverErrors.From(error, password);
        }
    }

    public async Task<DatabaseSchemaResult> SchemaAsync(DatabaseConnection connection, string? password, string projectRoot, CancellationToken ct)
    {
        try
        {
            return await ReadSchemaAsync(connection, password, projectRoot, ct);
        }
        catch (DbException error) when (!ct.IsCancellationRequested)
        {
            throw DatabaseDriverErrors.From(error, password);
        }
    }

    private static async Task<DatabaseQueryResult> ReadQueryAsync(DatabaseConnection connection, string? password, string projectRoot, string sql,
        int maxRows, CancellationToken ct)
    {
        await using var db = Open(connection, password, projectRoot);
        await db.OpenAsync(ct);
        await using var command = db.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 30;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var columns = new string[reader.FieldCount];
        for (var i = 0; i < reader.FieldCount; i++) columns[i] = reader.GetName(i);
        var rows = new List<IReadOnlyList<object?>>();
        var cap = Math.Clamp(maxRows, 1, DatabaseDeclaration.MaxRowsCeiling);
        while (rows.Count < cap && await reader.ReadAsync(ct))
        {
            var buffer = new object[reader.FieldCount];
            reader.GetValues(buffer);
            var row = new object?[buffer.Length];
            for (var i = 0; i < buffer.Length; i++) row[i] = Normalize(buffer[i]);
            rows.Add(row);
        }

        var truncated = rows.Count >= cap && await reader.ReadAsync(ct);
        return new DatabaseQueryResult(columns, rows, rows.Count, truncated);
    }

    private static async Task<DatabaseSchemaResult> ReadSchemaAsync(DatabaseConnection connection, string? password, string projectRoot, CancellationToken ct)
    {
        await using var db = Open(connection, password, projectRoot);
        await db.OpenAsync(ct);
        var schema = connection.Engine switch
        {
            DatabaseEngines.Sqlite => await SqliteSchemaAsync(db, ct),
            DatabaseEngines.Postgres => await PostgresSchemaAsync(db, ct),
            DatabaseEngines.Mysql or DatabaseEngines.Mariadb => await MySqlSchemaAsync(db, ct),
            DatabaseEngines.SqlServer => await SqlServerSchemaAsync(db, ct),
            _ => throw Unsupported(connection.Engine)
        };
        return await DatabaseSchemaStats.AddAsync(db, connection.Engine, schema, ct);
    }

    private static object? Normalize(object? value) => value switch
    {
        null or DBNull => null,
        byte[] bytes => Convert.ToBase64String(bytes),
        DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
        DateTimeOffset offset => offset.ToString("O", CultureInfo.InvariantCulture),
        decimal or double or float => Convert.ToString(value, CultureInfo.InvariantCulture),
        _ => value
    };

    private static DbConnection Open(DatabaseConnection connection, string? password, string projectRoot) => connection.Engine switch
    {
        DatabaseEngines.Sqlite => new SqliteConnection($"Data Source={SqlitePath(connection, projectRoot)};Mode=ReadOnly;Cache=Shared"),
        DatabaseEngines.Postgres => new NpgsqlConnection(PostgresString(connection, password)),
        DatabaseEngines.Mysql or DatabaseEngines.Mariadb => new MySqlConnection(MySqlString(connection, password)),
        DatabaseEngines.SqlServer => new SqlConnection(SqlServerString(connection, password)),
        _ => throw Unsupported(connection.Engine)
    };

    private static string SqlitePath(DatabaseConnection connection, string projectRoot) =>
        Path.GetFullPath(Path.Combine(projectRoot, connection.Path ?? throw DatabaseErrors.Invalid("Informe o caminho do arquivo SQLite.")))
            .Replace('\\', '/');

    private static string PostgresString(DatabaseConnection connection, string? password)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = connection.Host,
            Port = connection.Port ?? DatabaseEngines.DefaultPort(DatabaseEngines.Postgres),
            Database = connection.Database,
            Username = connection.User,
            Password = password ?? "",
            SslMode = connection.Ssl ? SslMode.Require : SslMode.Disable,
            Timeout = 15,
            CommandTimeout = 30
        };
        return builder.ConnectionString;
    }

    private static string MySqlString(DatabaseConnection connection, string? password)
    {
        var builder = new MySqlConnectionStringBuilder
        {
            Server = connection.Host,
            Port = (uint)(connection.Port ?? DatabaseEngines.DefaultPort(DatabaseEngines.Mysql)),
            Database = connection.Database,
            UserID = connection.User,
            Password = password ?? "",
            SslMode = connection.Ssl ? MySqlSslMode.Required : MySqlSslMode.Preferred,
            ConnectionTimeout = 15,
            DefaultCommandTimeout = 30
        };
        return builder.ConnectionString;
    }

    private static string SqlServerString(DatabaseConnection connection, string? password)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = connection.Port is { } port ? $"{connection.Host},{port}" : connection.Host,
            InitialCatalog = connection.Database,
            UserID = connection.User,
            Password = password ?? "",
            Encrypt = connection.Ssl,
            TrustServerCertificate = !connection.Ssl,
            ConnectTimeout = 15
        };
        return builder.ConnectionString;
    }

    private static EngineException Unsupported(string engine) =>
        new("DATABASE_ENGINE_UNSUPPORTED", $"O Spock ainda não abre consultas diretas para o engine '{engine}'.");

    private static async Task<DatabaseSchemaResult> SqliteSchemaAsync(DbConnection db, CancellationToken ct)
    {
        var tables = new List<DatabaseSchemaTable>();
        var relations = new List<DatabaseSchemaRelation>();
        var names = await ReadStringsAsync(db, "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name", ct);
        foreach (var name in names)
        {
            var columns = new List<DatabaseSchemaColumn>();
            await using (var info = await ExecuteReaderAsync(db, $"PRAGMA table_info({QuoteSqliteIdent(name)})", ct))
            {
                while (await info.ReadAsync(ct))
                {
                    var colName = info.GetString(1);
                    var type = info.GetString(2);
                    var notNull = info.GetInt32(3) == 1;
                    var pk = info.GetInt32(5) > 0;
                    columns.Add(new DatabaseSchemaColumn(colName, type, !notNull, pk));
                }
            }

            tables.Add(new DatabaseSchemaTable(name, columns));
            await using var fk = await ExecuteReaderAsync(db, $"PRAGMA foreign_key_list({QuoteSqliteIdent(name)})", ct);
            while (await fk.ReadAsync(ct))
            {
                relations.Add(new DatabaseSchemaRelation(name, fk.GetString(3), fk.GetString(2), fk.GetString(4)));
            }
        }

        return new DatabaseSchemaResult(tables, relations, []);
    }

    private static async Task<DatabaseSchemaResult> PostgresSchemaAsync(DbConnection db, CancellationToken ct)
    {
        const string tablesSql = """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = 'public' AND table_type = 'BASE TABLE'
            ORDER BY table_name
            """;
        const string columnsSql = """
            SELECT table_name, column_name, data_type, is_nullable,
                   EXISTS (
                     SELECT 1 FROM information_schema.table_constraints tc
                     JOIN information_schema.key_column_usage kcu
                       ON tc.constraint_name = kcu.constraint_name AND tc.table_schema = kcu.table_schema
                     WHERE tc.constraint_type = 'PRIMARY KEY'
                       AND tc.table_schema = 'public'
                       AND kcu.table_name = c.table_name
                       AND kcu.column_name = c.column_name
                   ) AS is_pk
            FROM information_schema.columns c
            WHERE table_schema = 'public'
            ORDER BY table_name, ordinal_position
            """;
        const string relationsSql = """
            SELECT tc.table_name, kcu.column_name, ccu.table_name AS foreign_table_name, ccu.column_name AS foreign_column_name
            FROM information_schema.table_constraints AS tc
            JOIN information_schema.key_column_usage AS kcu
              ON tc.constraint_name = kcu.constraint_name AND tc.table_schema = kcu.table_schema
            JOIN information_schema.constraint_column_usage AS ccu
              ON ccu.constraint_name = tc.constraint_name AND ccu.table_schema = tc.table_schema
            WHERE tc.constraint_type = 'FOREIGN KEY' AND tc.table_schema = 'public'
            """;
        return await SchemaFromInformationSchemaAsync(db, ct, tablesSql, columnsSql, relationsSql);
    }

    private static async Task<DatabaseSchemaResult> MySqlSchemaAsync(DbConnection db, CancellationToken ct)
    {
        var database = db.Database;
        var tablesSql = """
            SELECT table_name
            FROM information_schema.tables
            WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'
            ORDER BY table_name
            """;
        var columnsSql = """
            SELECT table_name, column_name, data_type, is_nullable,
                   (column_key = 'PRI') AS is_pk
            FROM information_schema.columns
            WHERE table_schema = DATABASE()
            ORDER BY table_name, ordinal_position
            """;
        var relationsSql = """
            SELECT table_name, column_name, referenced_table_name, referenced_column_name
            FROM information_schema.key_column_usage
            WHERE table_schema = DATABASE() AND referenced_table_name IS NOT NULL
            """;
        _ = database;
        return await SchemaFromInformationSchemaAsync(db, ct, tablesSql, columnsSql, relationsSql);
    }

    private static async Task<DatabaseSchemaResult> SqlServerSchemaAsync(DbConnection db, CancellationToken ct)
    {
        const string tablesSql = """
            SELECT TABLE_NAME FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_TYPE = 'BASE TABLE' AND TABLE_SCHEMA = 'dbo'
            ORDER BY TABLE_NAME
            """;
        const string columnsSql = """
            SELECT c.TABLE_NAME, c.COLUMN_NAME, c.DATA_TYPE, c.IS_NULLABLE,
                   CASE WHEN pk.COLUMN_NAME IS NOT NULL THEN 1 ELSE 0 END AS is_pk
            FROM INFORMATION_SCHEMA.COLUMNS c
            LEFT JOIN (
              SELECT ku.TABLE_NAME, ku.COLUMN_NAME
              FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS tc
              JOIN INFORMATION_SCHEMA.KEY_COLUMN_USAGE ku ON tc.CONSTRAINT_NAME = ku.CONSTRAINT_NAME
              WHERE tc.CONSTRAINT_TYPE = 'PRIMARY KEY'
            ) pk ON pk.TABLE_NAME = c.TABLE_NAME AND pk.COLUMN_NAME = c.COLUMN_NAME
            WHERE c.TABLE_SCHEMA = 'dbo'
            ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION
            """;
        const string relationsSql = """
            SELECT fk.name AS constraint_name, tp.name AS parent_table, cp.name AS parent_column,
                   tr.name AS referenced_table, cr.name AS referenced_column
            FROM sys.foreign_keys fk
            INNER JOIN sys.foreign_key_columns fkc ON fk.object_id = fkc.constraint_object_id
            INNER JOIN sys.tables tp ON fkc.parent_object_id = tp.object_id
            INNER JOIN sys.columns cp ON fkc.parent_object_id = cp.object_id AND fkc.parent_column_id = cp.column_id
            INNER JOIN sys.tables tr ON fkc.referenced_object_id = tr.object_id
            INNER JOIN sys.columns cr ON fkc.referenced_object_id = cr.object_id AND fkc.referenced_column_id = cr.column_id
            ORDER BY tp.name
            """;
        var tableNames = await ReadStringsAsync(db, tablesSql, ct);
        var columnsByTable = new Dictionary<string, List<DatabaseSchemaColumn>>(StringComparer.OrdinalIgnoreCase);
        await using (var reader = await ExecuteReaderAsync(db, columnsSql, ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var table = reader.GetString(0);
                if (!columnsByTable.TryGetValue(table, out var list))
                {
                    list = [];
                    columnsByTable[table] = list;
                }

                list.Add(new DatabaseSchemaColumn(reader.GetString(1), reader.GetString(2), reader.GetString(3).Equals("YES", StringComparison.OrdinalIgnoreCase),
                    IsPrimaryKey(reader, 4)));
            }
        }

        var tables = tableNames.Select(name => new DatabaseSchemaTable(name, columnsByTable.GetValueOrDefault(name) ?? [])).ToList();
        var relations = new List<DatabaseSchemaRelation>();
        await using (var reader = await ExecuteReaderAsync(db, relationsSql, ct))
        {
            while (await reader.ReadAsync(ct))
                relations.Add(new DatabaseSchemaRelation(reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        }

        return new DatabaseSchemaResult(tables, relations, []);
    }

    private static async Task<DatabaseSchemaResult> SchemaFromInformationSchemaAsync(DbConnection db, CancellationToken ct, string tablesSql, string columnsSql,
        string relationsSql)
    {
        var tableNames = await ReadStringsAsync(db, tablesSql, ct);
        var columnsByTable = new Dictionary<string, List<DatabaseSchemaColumn>>(StringComparer.OrdinalIgnoreCase);
        await using (var reader = await ExecuteReaderAsync(db, columnsSql, ct))
        {
            while (await reader.ReadAsync(ct))
            {
                var table = reader.GetString(0);
                if (!columnsByTable.TryGetValue(table, out var list))
                {
                    list = [];
                    columnsByTable[table] = list;
                }

                var nullable = reader.GetString(3).Equals("YES", StringComparison.OrdinalIgnoreCase);
                list.Add(new DatabaseSchemaColumn(reader.GetString(1), reader.GetString(2), nullable, IsPrimaryKey(reader, 4)));
            }
        }

        var tables = tableNames.Select(name => new DatabaseSchemaTable(name, columnsByTable.GetValueOrDefault(name) ?? [])).ToList();
        var relations = new List<DatabaseSchemaRelation>();
        await using (var reader = await ExecuteReaderAsync(db, relationsSql, ct))
        {
            while (await reader.ReadAsync(ct))
                relations.Add(new DatabaseSchemaRelation(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3)));
        }

        return new DatabaseSchemaResult(tables, relations, []);
    }

    private static async Task<IReadOnlyList<string>> ReadStringsAsync(DbConnection db, string sql, CancellationToken ct)
    {
        var values = new List<string>();
        await using var reader = await ExecuteReaderAsync(db, sql, ct);
        while (await reader.ReadAsync(ct)) values.Add(reader.GetString(0));
        return values;
    }

    private static bool IsPrimaryKey(DbDataReader reader, int index) =>
        reader.IsDBNull(index) ? false : reader.GetValue(index) switch
        {
            bool value => value,
            int value => value != 0,
            long value => value != 0,
            _ => Convert.ToInt32(reader.GetValue(index), CultureInfo.InvariantCulture) != 0
        };

    private static async Task<DbDataReader> ExecuteReaderAsync(DbConnection db, string sql, CancellationToken ct)
    {
        var command = db.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 30;
        return await command.ExecuteReaderAsync(ct);
    }

    private static string QuoteSqliteIdent(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}