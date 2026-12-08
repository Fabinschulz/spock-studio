using System.Data;
using System.Data.Common;
using System.Globalization;
using Mariliz.Application.Databases;
using Mariliz.Application.Harness;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;
using Microsoft.Data.Sqlite;
using Npgsql;
using NpgsqlTypes;

namespace Mariliz.Infrastructure.Databases;

/// <summary>
/// O banco de teste, por duas portas bem estreitas: ler o schema e abrir uma conexão de escrita que só sabe inserir uma linha e apagar uma
/// linha pela chave inteira. SQLite e PostgreSQL. Os identificadores de tabela e coluna vêm do catálogo do próprio banco (nunca do texto
/// do plano), entre aspas e com as aspas internas dobradas; os valores viajam como parâmetros. Nenhuma mensagem do driver sai daqui: o
/// detalhe de uma violação de unicidade traz o valor da linha.
/// </summary>
public sealed class TestDataDatabase : ITestDataDatabase
{
    public bool Supports(string engine) => engine is DatabaseEngines.Sqlite or DatabaseEngines.Postgres;

    public async Task<DataSchema> ReadSchemaAsync(DatabaseConnection connection, string? readPassword, string projectRoot, CancellationToken ct)
    {
        try
        {
            return connection.Engine switch
            {
                DatabaseEngines.Sqlite => await SqliteSchemaAsync(connection, projectRoot, ct),
                DatabaseEngines.Postgres => await PostgresSchemaAsync(connection, readPassword, ct),
                _ => throw new DataWriteException(DataErrors.EngineUnsupported)
            };
        }
        catch (DbException failure) when (!ct.IsCancellationRequested)
        {
            throw new DataWriteException(Classify(failure));
        }
    }

    public async Task<ITestDataSession> OpenWriterAsync(DatabaseConnection connection, AssessmentCredentials? write, string projectRoot, CancellationToken ct)
    {
        DbConnection db;
        switch (connection.Engine)
        {
            case DatabaseEngines.Sqlite:
                db = new SqliteConnection($"Data Source={SqliteFile(connection, projectRoot)};Mode=ReadWrite;Pooling=False");
                break;
            case DatabaseEngines.Postgres:
                if (write is null) throw new DataWriteException(DataErrors.CredentialsMissing);
                db = new NpgsqlConnection(PostgresString(connection, write.Username, write.Password));
                break;
            default:
                throw new DataWriteException(DataErrors.EngineUnsupported);
        }

        try
        {
            await db.OpenAsync(ct);
            if (db is SqliteConnection)
            {
                // O SQLite só confere chave estrangeira se pedirem, e a limpeza depende de o banco recusar a exclusão que quebraria uma.
                await using var pragma = db.CreateCommand();
                pragma.CommandText = "PRAGMA foreign_keys = ON";
                await pragma.ExecuteNonQueryAsync(ct);
            }
            return new Session(db, connection.Engine);
        }
        catch (DbException failure) when (!ct.IsCancellationRequested)
        {
            await db.DisposeAsync();
            throw new DataWriteException(failure is PostgresException { SqlState: "28P01" or "28000" } ? DataWriteCodes.Authentication : Classify(failure));
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private static string SqliteFile(DatabaseConnection connection, string projectRoot)
    {
        var root = Path.GetFullPath(projectRoot);
        var file = Path.GetFullPath(Path.Combine(root, connection.Path ?? throw new DataWriteException(DataErrors.ConnectionUnavailable)));
        // O arquivo do SQLite está dentro do projeto: o cadastro já exige isso, e aqui é conferido de novo antes de abrir para escrita.
        if (!file.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            throw new DataWriteException(DataErrors.ConnectionUnavailable);
        return file.Replace('\\', '/');
    }

    private static string PostgresString(DatabaseConnection connection, string user, string password) => new NpgsqlConnectionStringBuilder
    {
        Host = connection.Host,
        Port = connection.Port ?? DatabaseEngines.DefaultPort(DatabaseEngines.Postgres),
        Database = connection.Database,
        Username = user,
        Password = password,
        SslMode = connection.Ssl ? SslMode.Require : SslMode.Disable,
        Timeout = 15,
        CommandTimeout = 30,
        Pooling = false
    }.ConnectionString;

    // ----- schema -----

    private static async Task<DataSchema> SqliteSchemaAsync(DatabaseConnection connection, string projectRoot, CancellationToken ct)
    {
        await using var db = new SqliteConnection($"Data Source={SqliteFile(connection, projectRoot)};Mode=ReadOnly;Pooling=False");
        await db.OpenAsync(ct);
        var names = new List<string>();
        await using (var list = db.CreateCommand())
        {
            list.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name";
            await using var reader = await list.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) names.Add(reader.GetString(0));
        }

        var tables = new List<DataTableInfo>();
        foreach (var name in names)
        {
            var columns = new List<DataColumnInfo>();
            await using var info = db.CreateCommand();
            info.CommandText = $"PRAGMA table_xinfo({Quote(name)})";
            await using var reader = await info.ExecuteReaderAsync(ct);
            var raw = new List<(string Name, string Type, bool NotNull, bool HasDefault, int Pk, int Hidden)>();
            while (await reader.ReadAsync(ct))
                raw.Add((reader.GetString(1), reader.GetString(2), reader.GetInt32(3) == 1, !reader.IsDBNull(4), reader.GetInt32(5), reader.GetInt32(6)));
            var singleKey = raw.Count(column => column.Pk > 0) == 1;
            foreach (var column in raw)
            {
                // Colunas ocultas (de tabela virtual) não entram; as geradas (2 e 3) existem, mas não aceitam valor.
                if (column.Hidden == 1) continue;
                // Um INTEGER PRIMARY KEY sozinho é o rowid: o banco o preenche quando a coluna não vem.
                var rowId = singleKey && column.Pk == 1 && column.Type.Equals("INTEGER", StringComparison.OrdinalIgnoreCase);
                // O SQLite aceita NULL numa chave que não é INTEGER; para o plano a chave nunca é nula, senão não há como registrar a linha.
                columns.Add(new DataColumnInfo(column.Name, column.Type, SqliteCategory(column.Type), !column.NotNull && column.Pk == 0,
                    column.Pk > 0, column.HasDefault || rowId, column.Hidden is 2 or 3, DataSensitivity.IsSensitive(column.Name)));
            }
            tables.Add(new DataTableInfo(name, columns));
        }
        return new DataSchema(DatabaseEngines.Sqlite, tables);
    }

    // As regras de afinidade do SQLite: o tipo declarado decide a categoria, e uma coluna sem tipo aceita texto.
    private static string SqliteCategory(string type)
    {
        var upper = type.ToUpperInvariant();
        if (upper.Contains("INT", StringComparison.Ordinal)) return DataCategories.Integer;
        if (upper.Contains("BOOL", StringComparison.Ordinal)) return DataCategories.Boolean;
        if (upper.Contains("CHAR", StringComparison.Ordinal) || upper.Contains("CLOB", StringComparison.Ordinal) || upper.Contains("TEXT", StringComparison.Ordinal) || upper.Length == 0)
            return DataCategories.Text;
        if (upper.Contains("BLOB", StringComparison.Ordinal)) return DataCategories.Unsupported;
        if (upper.Contains("REAL", StringComparison.Ordinal) || upper.Contains("FLOA", StringComparison.Ordinal) || upper.Contains("DOUB", StringComparison.Ordinal)
            || upper.Contains("DEC", StringComparison.Ordinal) || upper.Contains("NUM", StringComparison.Ordinal)) return DataCategories.Decimal;
        if (upper.Contains("TIME", StringComparison.Ordinal)) return DataCategories.Timestamp;
        if (upper.Contains("DATE", StringComparison.Ordinal)) return DataCategories.Date;
        return DataCategories.Unsupported;
    }

    private static async Task<DataSchema> PostgresSchemaAsync(DatabaseConnection connection, string? readPassword, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(PostgresString(connection, connection.User, readPassword ?? ""));
        await db.OpenAsync(ct);
        await using var command = db.CreateCommand();
        command.CommandText = """
            SELECT c.table_name, c.column_name, c.data_type, c.is_nullable, c.column_default, c.is_identity, c.identity_generation, c.is_generated,
                   EXISTS (
                     SELECT 1 FROM information_schema.table_constraints tc
                     JOIN information_schema.key_column_usage kcu
                       ON tc.constraint_name = kcu.constraint_name AND tc.table_schema = kcu.table_schema
                     WHERE tc.constraint_type = 'PRIMARY KEY' AND tc.table_schema = 'public'
                       AND kcu.table_name = c.table_name AND kcu.column_name = c.column_name
                   ) AS is_pk
            FROM information_schema.columns c
            JOIN information_schema.tables t ON t.table_schema = c.table_schema AND t.table_name = c.table_name AND t.table_type = 'BASE TABLE'
            WHERE c.table_schema = 'public'
            ORDER BY c.table_name, c.ordinal_position
            """;
        var byTable = new SortedDictionary<string, List<DataColumnInfo>>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var table = reader.GetString(0);
            var name = reader.GetString(1);
            var type = reader.GetString(2);
            var identity = !reader.IsDBNull(5) && reader.GetString(5) == "YES";
            var always = !reader.IsDBNull(6) && reader.GetString(6) == "ALWAYS" || !reader.IsDBNull(7) && reader.GetString(7) == "ALWAYS";
            if (!byTable.TryGetValue(table, out var columns)) byTable[table] = columns = [];
            columns.Add(new DataColumnInfo(name, type, PostgresCategory(type), reader.GetString(3) == "YES", reader.GetBoolean(8), !reader.IsDBNull(4) || identity, always,
                DataSensitivity.IsSensitive(name)));
        }
        return new DataSchema(DatabaseEngines.Postgres, [.. byTable.Select(entry => new DataTableInfo(entry.Key, entry.Value))]);
    }

    private static string PostgresCategory(string type) => type switch
    {
        "smallint" or "integer" or "bigint" => DataCategories.Integer,
        "numeric" or "real" or "double precision" => DataCategories.Decimal,
        "boolean" => DataCategories.Boolean,
        "text" or "character varying" or "character" => DataCategories.Text,
        "date" => DataCategories.Date,
        "timestamp without time zone" or "timestamp with time zone" => DataCategories.Timestamp,
        "uuid" => DataCategories.Uuid,
        _ => DataCategories.Unsupported
    };

    // ----- erros -----

    private static string Classify(Exception failure) => failure switch
    {
        PostgresException { SqlState: "23505" } => DataWriteCodes.Unique,
        PostgresException { SqlState: "23503" } => DataWriteCodes.ForeignKey,
        PostgresException { SqlState: "23502" } => DataWriteCodes.NotNull,
        PostgresException { SqlState: "23514" } => DataWriteCodes.Check,
        PostgresException { SqlState: "28P01" or "28000" } => DataWriteCodes.Authentication,
        PostgresException { SqlState: "42501" } => DataWriteCodes.Permission,
        PostgresException { SqlState: "57014" } => DataWriteCodes.Timeout,
        PostgresException { SqlState: { } state } when state.StartsWith("22", StringComparison.Ordinal) => DataWriteCodes.ValueRejected,
        PostgresException { SqlState: { } state } when state.StartsWith("42", StringComparison.Ordinal) => DataWriteCodes.SchemaChanged,
        NpgsqlException { InnerException: System.Net.Sockets.SocketException or TimeoutException or IOException } => DataWriteCodes.Connection,
        SqliteException { SqliteExtendedErrorCode: 2067 or 1555 } => DataWriteCodes.Unique,
        SqliteException { SqliteExtendedErrorCode: 787 } => DataWriteCodes.ForeignKey,
        SqliteException { SqliteExtendedErrorCode: 1299 } => DataWriteCodes.NotNull,
        SqliteException { SqliteExtendedErrorCode: 275 } => DataWriteCodes.Check,
        SqliteException { SqliteErrorCode: 8 } => DataWriteCodes.Permission,
        SqliteException { SqliteErrorCode: 5 or 6 } => DataWriteCodes.Timeout,
        SqliteException { SqliteErrorCode: 14 } => DataWriteCodes.Connection,
        SqliteException { SqliteErrorCode: 1 } => DataWriteCodes.SchemaChanged,
        _ => DataWriteCodes.Failed
    };

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    // ----- escrita -----

    private sealed class Session(DbConnection db, string engine) : ITestDataSession
    {
        public async Task<IReadOnlyList<KeyPart>> InsertAsync(DataTableInfo table, IReadOnlyList<TypedValue> values, CancellationToken ct)
        {
            var key = table.Key;
            if (key.Count == 0) throw new DataWriteException(DataWriteCodes.SchemaChanged);
            await using var command = db.CreateCommand();
            var returning = string.Join(", ", key.Select(column => Quote(column.Name)));
            command.CommandText = values.Count == 0
                ? $"INSERT INTO {Quote(table.Name)} DEFAULT VALUES RETURNING {returning}"
                : $"INSERT INTO {Quote(table.Name)} ({string.Join(", ", values.Select(value => Quote(value.Column.Name)))}) VALUES ({string.Join(", ", values.Select((_, index) => "@p" + index.ToString(CultureInfo.InvariantCulture)))}) RETURNING {returning}";
            for (var index = 0; index < values.Count; index++) command.Parameters.Add(Parameter(engine, "@p" + index.ToString(CultureInfo.InvariantCulture), values[index].Column, values[index].Text));

            try
            {
                await using var reader = await command.ExecuteReaderAsync(ct);
                IReadOnlyList<KeyPart>? created = null;
                while (await reader.ReadAsync(ct))
                {
                    created ??= [.. key.Select((column, index) => new KeyPart(column.Name, reader.IsDBNull(index) ? "" : DataValueParser.Canonical(reader.GetValue(index))))];
                }
                return created ?? throw new DataWriteException(DataWriteCodes.Failed);
            }
            catch (DbException failure) when (!ct.IsCancellationRequested)
            {
                throw new DataWriteException(Classify(failure));
            }
            catch (Exception failure) when (failure is InvalidCastException or FormatException or OverflowException or ArgumentException)
            {
                throw new DataWriteException(DataWriteCodes.ValueRejected);
            }
        }

        public async Task<DeleteOutcome> DeleteAsync(DataTableInfo table, IReadOnlyList<KeyPart> key, CancellationToken ct)
        {
            var keyColumns = table.Key;
            // A chave inteira ou nada: uma chave parcial apagaria mais de uma linha.
            if (keyColumns.Count == 0 || key.Count != keyColumns.Count || keyColumns.Any(column => key.All(part => part.Column != column.Name)))
                throw new DataWriteException(DataWriteCodes.SchemaChanged);
            try
            {
                await using var transaction = await db.BeginTransactionAsync(ct);
                await using var command = db.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"DELETE FROM {Quote(table.Name)} WHERE " + string.Join(" AND ", keyColumns.Select((column, index) => $"{Quote(column.Name)} = @k{index.ToString(CultureInfo.InvariantCulture)}"));
                for (var index = 0; index < keyColumns.Count; index++)
                    command.Parameters.Add(Parameter(engine, "@k" + index.ToString(CultureInfo.InvariantCulture), keyColumns[index], key.First(part => part.Column == keyColumns[index].Name).Value));
                var affected = await command.ExecuteNonQueryAsync(ct);
                if (affected == 1)
                {
                    await transaction.CommitAsync(ct);
                    return DeleteOutcome.Deleted;
                }
                await transaction.RollbackAsync(ct);
                return affected == 0 ? DeleteOutcome.Missing : throw new DataWriteException(DataWriteCodes.DeleteAmbiguous);
            }
            catch (DbException failure) when (!ct.IsCancellationRequested)
            {
                throw new DataWriteException(Classify(failure));
            }
            catch (Exception failure) when (failure is InvalidCastException or FormatException or OverflowException or ArgumentException)
            {
                throw new DataWriteException(DataWriteCodes.ValueRejected);
            }
        }

        public ValueTask DisposeAsync() => db.DisposeAsync();
    }

    private static DbParameter Parameter(string engine, string name, DataColumnInfo column, string? text)
    {
        if (engine == DatabaseEngines.Sqlite)
        {
            var parameter = new SqliteParameter { ParameterName = name };
            parameter.Value = text is null ? DBNull.Value : SqliteValue(column.Category, text);
            return parameter;
        }

        var pg = new NpgsqlParameter { ParameterName = name };
        if (text is null)
        {
            pg.Value = DBNull.Value;
            pg.NpgsqlDbType = PostgresType(column);
            return pg;
        }
        if (!DataValueParser.TryParse(column.Category, text, out var parsed) || parsed is null) throw new FormatException();
        pg.NpgsqlDbType = PostgresType(column);
        pg.Value = parsed switch
        {
            DateTime moment when column.Type == "timestamp without time zone" => DateTime.SpecifyKind(moment, DateTimeKind.Unspecified),
            DateTime moment => DateTime.SpecifyKind(moment, DateTimeKind.Utc),
            _ => parsed
        };
        return pg;
    }

    private static NpgsqlDbType PostgresType(DataColumnInfo column) => column.Category switch
    {
        DataCategories.Integer => NpgsqlDbType.Bigint,
        DataCategories.Decimal => NpgsqlDbType.Numeric,
        DataCategories.Boolean => NpgsqlDbType.Boolean,
        DataCategories.Date => NpgsqlDbType.Date,
        DataCategories.Timestamp => column.Type == "timestamp without time zone" ? NpgsqlDbType.Timestamp : NpgsqlDbType.TimestampTz,
        DataCategories.Uuid => NpgsqlDbType.Uuid,
        _ => NpgsqlDbType.Text
    };

    // O SQLite guarda data e hora como texto: o texto do plano vai como está, para a chave que volta ser a mesma que entrou.
    private static object SqliteValue(string category, string text)
    {
        if (!DataValueParser.TryParse(category, text, out var parsed) || parsed is null) throw new FormatException();
        return category switch
        {
            DataCategories.Integer => (long)parsed,
            DataCategories.Decimal => (double)(decimal)parsed,
            DataCategories.Boolean => (bool)parsed ? 1L : 0L,
            DataCategories.Date or DataCategories.Timestamp => text,
            DataCategories.Uuid => ((Guid)parsed).ToString("D"),
            _ => text
        };
    }
}
