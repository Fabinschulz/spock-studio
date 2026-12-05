namespace Mariliz.Application.Databases;

public sealed record DatabaseQueryResult(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int RowCount, bool Truncated);

public sealed record DatabaseSchemaColumn(string Name, string Type, bool Nullable, bool PrimaryKey);

/// <param name="RowEstimate">Linhas segundo a estatística do banco (ou a contagem, no SQLite). Nulo quando o banco não informa.</param>
/// <param name="SizeBytes">Tabela mais índices, em bytes. Nulo quando o banco não informa.</param>
public sealed record DatabaseSchemaTable(string Name, IReadOnlyList<DatabaseSchemaColumn> Columns, long? RowEstimate = null, long? SizeBytes = null);

public sealed record DatabaseSchemaRelation(string FromTable, string FromColumn, string ToTable, string ToColumn);

/// <param name="Columns">As colunas do índice, na ordem em que ele as usa.</param>
public sealed record DatabaseSchemaIndex(string Table, string Name, IReadOnlyList<string> Columns, bool Unique, bool Primary);

public sealed record DatabaseSchemaResult(IReadOnlyList<DatabaseSchemaTable> Tables, IReadOnlyList<DatabaseSchemaRelation> Relations,
    IReadOnlyList<DatabaseSchemaIndex> Indexes);
