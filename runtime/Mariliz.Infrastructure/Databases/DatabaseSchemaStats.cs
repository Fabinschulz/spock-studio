using System.Data.Common;
using System.Globalization;
using Mariliz.Application.Databases;
using Mariliz.Application.Harness;

namespace Mariliz.Infrastructure.Databases;

/// <summary>
/// Índices, linhas e tamanho de cada tabela. É um complemento do esquema: se o usuário do banco não puder ler as tabelas de
/// estatística, o esquema segue válido, só sem esses números.
/// </summary>
internal static class DatabaseSchemaStats
{
    private sealed record Extra(IReadOnlyList<DatabaseSchemaIndex> Indexes, Dictionary<string, (long? Rows, long? Bytes)> Stats);

    public static async Task<DatabaseSchemaResult> AddAsync(DbConnection db, string engine, DatabaseSchemaResult schema, CancellationToken ct)
    {
        try
        {
            var extra = engine switch
            {
                DatabaseEngines.Sqlite => await SqliteAsync(db, schema, ct),
                DatabaseEngines.Postgres => await PostgresAsync(db, ct),
                DatabaseEngines.Mysql or DatabaseEngines.Mariadb => await MySqlAsync(db, ct),
                DatabaseEngines.SqlServer => await SqlServerAsync(db, ct),
                _ => new Extra([], new Dictionary<string, (long?, long?)>())
            };
            var tables = schema.Tables
                .Select(table => extra.Stats.TryGetValue(table.Name, out var s) ? table with { RowEstimate = s.Rows, SizeBytes = s.Bytes } : table)
                .ToList();
            return schema with { Tables = tables, Indexes = extra.Indexes };
        }
        catch (DbException)
        {
            return schema;
        }
    }

    private static async Task<Extra> SqliteAsync(DbConnection db,
        DatabaseSchemaResult schema, CancellationToken ct)
    {
        var indexes = new List<DatabaseSchemaIndex>();
        var stats = new Dictionary<string, (long? Rows, long? Bytes)>();
        foreach (var table in schema.Tables)
        {
            var quoted = Quote(table.Name);
            stats[table.Name] = (await ScalarAsync(db, $"SELECT COUNT(*) FROM {quoted}", ct), null);
            // origin: 'c' índice criado, 'u' UNIQUE, 'pk' chave primária.
            var found = await RowsAsync(db, $"PRAGMA index_list({quoted})", r => (Name: r.GetString(1), Unique: r.GetInt32(2) == 1, Origin: r.GetString(3)), ct);
            foreach (var index in found)
            {
                var columns = await RowsAsync(db, $"PRAGMA index_info({Quote(index.Name)})", r => r.IsDBNull(2) ? null : r.GetString(2), ct);
                indexes.Add(new DatabaseSchemaIndex(table.Name, index.Name, [.. columns.OfType<string>()], index.Unique, index.Origin == "pk"));
            }
        }

        return new Extra(indexes, stats);
    }

    private static async Task<Extra> PostgresAsync(DbConnection db,
        CancellationToken ct)
    {
        const string indexesSql = """
            SELECT t.relname, i.relname, ix.indisunique, ix.indisprimary, string_agg(a.attname, ',' ORDER BY k.ord)
            FROM pg_class t
            JOIN pg_namespace n ON n.oid = t.relnamespace
            JOIN pg_index ix ON ix.indrelid = t.oid
            JOIN pg_class i ON i.oid = ix.indexrelid
            CROSS JOIN LATERAL unnest(ix.indkey) WITH ORDINALITY AS k(attnum, ord)
            JOIN pg_attribute a ON a.attrelid = t.oid AND a.attnum = k.attnum
            WHERE n.nspname = 'public' AND t.relkind = 'r'
            GROUP BY t.relname, i.relname, ix.indisunique, ix.indisprimary
            ORDER BY t.relname, i.relname
            """;
        // reltuples vale -1 enquanto a tabela nunca foi analisada: aí o número não existe, em vez de aparecer como -1.
        const string statsSql = """
            SELECT c.relname, CASE WHEN c.reltuples < 0 THEN NULL ELSE c.reltuples::bigint END, pg_total_relation_size(c.oid)
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname = 'public' AND c.relkind = 'r'
            """;
        return new Extra(await IndexesAsync(db, indexesSql, ct), await StatsAsync(db, statsSql, ct));
    }

    private static async Task<Extra> MySqlAsync(DbConnection db,
        CancellationToken ct)
    {
        const string indexesSql = """
            SELECT table_name, index_name, MIN(non_unique) = 0, index_name = 'PRIMARY',
                   GROUP_CONCAT(column_name ORDER BY seq_in_index SEPARATOR ',')
            FROM information_schema.statistics
            WHERE table_schema = DATABASE()
            GROUP BY table_name, index_name
            ORDER BY table_name, index_name
            """;
        const string statsSql = """
            SELECT table_name, table_rows, data_length + index_length
            FROM information_schema.tables
            WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'
            """;
        return new Extra(await IndexesAsync(db, indexesSql, ct), await StatsAsync(db, statsSql, ct));
    }

    private static async Task<Extra> SqlServerAsync(DbConnection db,
        CancellationToken ct)
    {
        const string indexesSql = """
            SELECT t.name, i.name, i.is_unique, i.is_primary_key, STRING_AGG(c.name, ',') WITHIN GROUP (ORDER BY ic.key_ordinal)
            FROM sys.indexes i
            JOIN sys.tables t ON t.object_id = i.object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
            JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
            WHERE s.name = 'dbo' AND i.name IS NOT NULL
            GROUP BY t.name, i.name, i.is_unique, i.is_primary_key
            ORDER BY t.name, i.name
            """;
        const string statsSql = """
            SELECT t.name, SUM(CASE WHEN p.index_id IN (0, 1) THEN p.row_count ELSE 0 END), SUM(p.used_page_count) * 8192
            FROM sys.dm_db_partition_stats p
            JOIN sys.tables t ON t.object_id = p.object_id
            JOIN sys.schemas s ON s.schema_id = t.schema_id
            WHERE s.name = 'dbo'
            GROUP BY t.name
            """;
        return new Extra(await IndexesAsync(db, indexesSql, ct), await StatsAsync(db, statsSql, ct));
    }

    /// <summary>Colunas: tabela, índice, único, primário, lista de colunas separada por vírgula.</summary>
    private static async Task<IReadOnlyList<DatabaseSchemaIndex>> IndexesAsync(DbConnection db, string sql, CancellationToken ct) =>
        await RowsAsync(db, sql, r => new DatabaseSchemaIndex(r.GetString(0), r.GetString(1),
            [.. r.GetString(4).Split(',', StringSplitOptions.RemoveEmptyEntries)], ToBool(r.GetValue(2)), ToBool(r.GetValue(3))), ct);

    /// <summary>Colunas: tabela, linhas, bytes.</summary>
    private static async Task<Dictionary<string, (long? Rows, long? Bytes)>> StatsAsync(DbConnection db, string sql, CancellationToken ct)
    {
        var rows = await RowsAsync(db, sql, r => (Table: r.GetString(0), Rows: ToLong(r.GetValue(1)), Bytes: ToLong(r.GetValue(2))), ct);
        return rows.ToDictionary(row => row.Table, row => (row.Rows, row.Bytes), StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<List<T>> RowsAsync<T>(DbConnection db, string sql, Func<DbDataReader, T> read, CancellationToken ct)
    {
        await using var command = db.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 30;
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct)) rows.Add(read(reader));
        return rows;
    }

    private static async Task<long?> ScalarAsync(DbConnection db, string sql, CancellationToken ct)
    {
        await using var command = db.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 30;
        return ToLong(await command.ExecuteScalarAsync(ct));
    }

    private static long? ToLong(object? value) => value is null or DBNull ? null : Convert.ToInt64(value, CultureInfo.InvariantCulture);

    private static bool ToBool(object? value) => value switch
    {
        null or DBNull => false,
        bool flag => flag,
        _ => Convert.ToInt64(value, CultureInfo.InvariantCulture) != 0
    };

    private static string Quote(string name) => $"\"{name.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
}
