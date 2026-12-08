using System.Text.Json.Serialization;

namespace Mariliz.Application.Models;

// Guardado ao lado da chave mas sem a chave: é só estado, um por provedor.
public interface IModelCheckStore
{
    ModelCheck? Read(string provider);

    void Write(string provider, ModelCheck check);

    void Clear(string provider);
}
