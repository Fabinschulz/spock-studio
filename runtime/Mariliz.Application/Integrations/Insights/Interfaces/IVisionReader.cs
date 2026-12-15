using Mariliz.Application.Models;

namespace Mariliz.Application.Integrations;

/// <summary>Quem lê a imagem: o destino (provedor e modelo) e a leitura. A implementação de produção usa o modelo que a pessoa configurou.</summary>
public interface IVisionReader
{
    /// <summary>Nulo quando nenhum modelo configurado lê imagens.</summary>
    ModelVisionTarget? Target();

    Task<VisionOutcome> ReadAsync(byte[] image, string mimeType, CancellationToken ct);
}
