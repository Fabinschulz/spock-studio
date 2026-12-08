using System.Net;

namespace Mariliz.Application.Ports;

/// <summary>Os endereços de um nome, na ordem do sistema. Lista vazia quando o nome não existe; um IP literal devolve ele mesmo.</summary>
public interface IHostResolver
{
    Task<IReadOnlyList<IPAddress>> ResolveAsync(string host, CancellationToken ct);
}
