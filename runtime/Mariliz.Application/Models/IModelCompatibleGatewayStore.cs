namespace Mariliz.Application.Models;

// Qual host allowlisted o provedor "compatible" usa. Sem escolha gravada, vale o padrão do catálogo.
public interface IModelCompatibleGatewayStore
{
    string? Read();

    void Write(string gateway);

    void Clear();
}
