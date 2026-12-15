namespace Mariliz.Application.Models;

// Cache local do último catálogo OpenRouter descoberto. Vazio = UI usa a lista estática do gateway.
public interface IOpenRouterCatalogCache
{
    IReadOnlyList<ModelOption>? Read();
    void Write(IReadOnlyList<ModelOption> models);
    void Clear();
}
