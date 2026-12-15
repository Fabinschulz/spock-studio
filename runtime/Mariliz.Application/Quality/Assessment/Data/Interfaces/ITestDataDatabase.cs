using Mariliz.Application.Databases;

namespace Mariliz.Application.Quality.Assessment.Data;

/// <summary>O que o plano de dados lê do banco para conferir as operações: tabelas, colunas, chave e o que o banco preenche sozinho.</summary>
public interface ITestDataDatabase
{
    bool Supports(string engine);

    Task<DataSchema> ReadSchemaAsync(DatabaseConnection connection, string? readPassword, string projectRoot, CancellationToken ct);

    /// <param name="write">Usuário e senha de escrita, só da memória. Nulo no SQLite, que é um arquivo e não tem credencial.</param>
    Task<ITestDataSession> OpenWriterAsync(DatabaseConnection connection, AssessmentCredentials? write, string projectRoot, CancellationToken ct);
}
