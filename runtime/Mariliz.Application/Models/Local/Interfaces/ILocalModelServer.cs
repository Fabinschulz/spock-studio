namespace Mariliz.Application.Models.Local;

// Motor embutido: carrega o GGUF no llama-server sob demanda e descarrega ao desativar.
public interface ILocalModelServer
{
    Task EnsureLoadedAsync(string modelRef, CancellationToken ct);
    Task UnloadAsync(CancellationToken ct);

    /// <summary>Mantém o modelo carregado durante a chamada (chat). Dispose libera o lease e pode agendar unload.</summary>
    Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct);
}
