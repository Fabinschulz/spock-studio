using System.Data.Common;
using Mariliz.Application.Databases;
using Mariliz.Application.Execution;
using Mariliz.Infrastructure.Databases;
using Microsoft.Data.Sqlite;

namespace Mariliz.Application.Tests;

// O erro do driver do banco chega à tela com o texto do próprio banco, e a senha nunca sai do motor.
public sealed class DatabaseDriverErrorsTests : IDisposable
{
    private sealed class FakeDbException(string message) : DbException(message);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "spock-driver-" + Guid.NewGuid().ToString("N")[..8]);

    public DatabaseDriverErrorsTests() => Directory.CreateDirectory(Path.Combine(_root, "db"));

    public void Dispose()
    {
        // O pool do SQLite mantém o arquivo aberto depois da consulta.
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private static DatabaseConnection Sqlite() =>
        new("local", "sqlite", "", null, "", "", false, null, DateTimeOffset.UtcNow, "db/dev.sqlite");

    private async Task CreateDatabaseAsync()
    {
        await using var connection = new SqliteConnection($"Data Source={Path.Combine(_root, "db", "dev.sqlite")}");
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE items (id INTEGER PRIMARY KEY)";
        await command.ExecuteNonQueryAsync();
    }

    [Fact]
    public void A_mensagem_do_banco_vira_um_erro_de_validacao_legivel()
    {
        var error = DatabaseDriverErrors.From(new FakeDbException("Login failed for user 'EASYMART'.\r\nClient ip 10.0.0.2"), "segredo");

        Assert.Equal("DATABASE_INVALID", error.Code);
        Assert.Equal("Erro do banco: Login failed for user 'EASYMART'. Client ip 10.0.0.2", error.Message);
    }

    [Fact]
    public void A_senha_que_o_driver_repetir_sai_do_texto()
    {
        var error = DatabaseDriverErrors.From(new FakeDbException("Cannot open with password Zx9-segredo for user x"), "Zx9-segredo");

        Assert.DoesNotContain("Zx9-segredo", error.Message);
        Assert.Contains("***", error.Message);
    }

    [Fact]
    public void Mensagem_muito_longa_e_cortada()
    {
        var error = DatabaseDriverErrors.From(new FakeDbException(new string('x', 2000)), null);

        Assert.True(error.Message.Length < 450);
        Assert.EndsWith("…", error.Message);
    }

    [Fact]
    public async Task Consulta_com_erro_do_banco_chega_com_o_texto_dele_e_nao_como_falha_interna()
    {
        await CreateDatabaseAsync();

        var error = await Assert.ThrowsAsync<EngineException>(() =>
            new DatabaseSqlReader().QueryAsync(Sqlite(), null, _root, "SELECT * FROM nao_existe", 10, CancellationToken.None));

        Assert.Equal("DATABASE_INVALID", error.Code);
        Assert.Contains("no such table", error.Message);
    }

    [Fact]
    public async Task Cancelar_a_consulta_continua_sendo_cancelamento_e_nao_erro_do_banco()
    {
        await CreateDatabaseAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new DatabaseSqlReader().QueryAsync(Sqlite(), null, _root, "SELECT * FROM items", 10, cancelled.Token));
    }
}
