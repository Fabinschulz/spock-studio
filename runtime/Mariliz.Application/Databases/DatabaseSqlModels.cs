namespace Mariliz.Application.Databases;

public sealed record DatabaseQueryResult(IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<object?>> Rows, int RowCount, bool Truncated);

public sealed record DatabaseSchemaColumn(string Name, string Type, bool Nullable, bool PrimaryKey);

public sealed record DatabaseSchemaTable(string Name, IReadOnlyList<DatabaseSchemaColumn> Columns);

public sealed record DatabaseSchemaRelation(string FromTable, string FromColumn, string ToTable, string ToColumn);

public sealed record DatabaseSchemaResult(IReadOnlyList<DatabaseSchemaTable> Tables, IReadOnlyList<DatabaseSchemaRelation> Relations);