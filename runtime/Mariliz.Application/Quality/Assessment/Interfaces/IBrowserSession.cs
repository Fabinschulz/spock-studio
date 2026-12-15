namespace Mariliz.Application.Quality.Assessment;

// Um navegador aberto. Cada cenário nasce num contexto novo, sem cookie nem armazenamento do anterior.
public interface IBrowserSession : IAsyncDisposable
{
    Task<IBrowserScenario> BeginScenarioAsync(IReadOnlyList<DeclaredWrite> writes, CancellationToken ct);
}
