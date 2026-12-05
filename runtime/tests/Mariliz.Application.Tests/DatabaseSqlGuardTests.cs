using Mariliz.Application.Databases;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Tests;

public sealed class DatabaseSqlGuardTests
{
    [Fact]
    public void Aceita_select_e_with()
    {
        Assert.Equal("SELECT 1", DatabaseSqlGuard.RequireReadOnly("SELECT 1"));
        Assert.Contains("FROM items", DatabaseSqlGuard.RequireReadOnly("WITH x AS (SELECT 1) SELECT * FROM items"));
    }

    [Fact]
    public void Recusa_comandos_de_escrita()
    {
        foreach (var sql in new[] { "DELETE FROM t", "SELECT 1; DROP TABLE t", "INSERT INTO t VALUES (1)" })
        {
            var error = Assert.Throws<EngineException>(() => DatabaseSqlGuard.RequireReadOnly(sql));
            Assert.Equal("DATABASE_INVALID", error.Code);
        }
    }
}