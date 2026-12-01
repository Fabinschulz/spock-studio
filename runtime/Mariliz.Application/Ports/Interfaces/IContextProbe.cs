using Mariliz.Application.Context;

namespace Mariliz.Application.Ports;

/// <summary>
/// O que a IDE recebe na abertura da sessão (hook e MCP), composto em processo pelo mesmo motor de contexto, para a validação
/// conferir a resposta real sem subir processo nem chamar modelo.
/// </summary>
public interface IContextProbe
{
    /// <summary>O projeto que o MCP e o hook de sessão resolveriam a partir desta pasta; nulo quando nenhum.</summary>
    string? ProjectIn(string directory);

    ContextPackage Bootstrap(string projectId, int? budgetTokens);

    int CountTokens(string text);
}
