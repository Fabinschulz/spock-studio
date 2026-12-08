using System.Text.Json.Serialization;

namespace Mariliz.Application.Models;

// Só no diretório de dados do motor. Cada provedor tem a sua chave; guardar uma nunca mexe nas dos outros.
public interface IModelSettings
{
    ModelStatus Status();

    // Antes de qualquer chamada ao provedor. Sem regra, não recusa nada.
    void Validate(string provider, string key) { }

    string? Protection() => null;

    void Save(string provider, string key);

    void Clear();

    bool TryGetKey(out string key);

    // Os padrões modelam o armazenamento de uma chave só: o único provedor guardado é também o padrão.
    IReadOnlyList<string> Providers() => Status() is { Configured: true } status ? [status.Provider] : [];

    bool TryGetKey(string provider, out string key)
    {
        key = "";
        return Status() is { Configured: true } status && status.Provider == provider && TryGetKey(out key);
    }

    string? Protection(string provider) => Status() is { Configured: true } status && status.Provider == provider ? Protection() : null;

    void Remove(string provider)
    {
        if (Status() is { Configured: true } status && status.Provider == provider) Clear();
    }

    void SetDefault(string provider) { }
}
