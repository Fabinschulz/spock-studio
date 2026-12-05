using Mariliz.Application.Harness;

namespace Mariliz.Application.Databases;

/// <summary>
/// O plano de execução de uma consulta de leitura. Nunca usa a variante que executa (<c>EXPLAIN ANALYZE</c>): o plano é o que o
/// banco pretende fazer, sem rodar a consulta.
/// </summary>
public static class DatabaseExplain
{
    /// <param name="readOnlySql">Já conferida por <see cref="DatabaseSqlGuard.RequireReadOnly"/>.</param>
    public static string Wrap(string engine, string readOnlySql) => engine switch
    {
        DatabaseEngines.Postgres or DatabaseEngines.Mysql or DatabaseEngines.Mariadb => $"EXPLAIN {readOnlySql}",
        DatabaseEngines.Sqlite => $"EXPLAIN QUERY PLAN {readOnlySql}",
        DatabaseEngines.SqlServer => throw DatabaseErrors.Invalid(
            "O plano de execução ainda não está disponível para SQL Server: ele pede ativar o plano em um lote à parte."),
        _ => throw DatabaseErrors.Invalid($"O plano de execução não existe para o engine '{engine}'.")
    };
}
