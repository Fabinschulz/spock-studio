namespace Mariliz.Application.Quality.Assessment.Data;

/// <summary>
/// Uma conexão de escrita aberta. Só tem as duas operações tipadas: inserir uma linha numa tabela e apagar uma linha pela chave inteira. Não
/// recebe texto de SQL de ninguém: os identificadores vêm do catálogo do banco e os valores viajam como parâmetros.
/// </summary>
public interface ITestDataSession : IAsyncDisposable
{
    /// <returns>A chave da linha criada, na ordem das colunas da chave.</returns>
    Task<IReadOnlyList<KeyPart>> InsertAsync(DataTableInfo table, IReadOnlyList<TypedValue> values, CancellationToken ct);

    /// <exception cref="DataWriteException">Mais de uma linha casaria (nada é apagado), ou o banco recusou.</exception>
    Task<DeleteOutcome> DeleteAsync(DataTableInfo table, IReadOnlyList<KeyPart> key, CancellationToken ct);
}
