namespace Mariliz.Application.Models.Local;

// Motor embutido: carrega o GGUF no llama-server sob demanda e descarrega ao desativar.
public interface ILocalModelServer
{
    Task EnsureLoadedAsync(string modelRef, CancellationToken ct);
    Task UnloadAsync(CancellationToken ct);
}
