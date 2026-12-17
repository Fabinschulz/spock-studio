using System.Text.Json.Nodes;

namespace Mariliz.Application.Mcp;

/// <param name="OpenWorld">Fala com sistema externo (a cloud); o contexto local do Spock não.</param>
/// <param name="OutputSchema">Schema do JSON que a ferramenta devolve em structuredContent, quando devolve.</param>
/// <param name="ReadOnly">Falso só na ferramenta que deixa registro no Spock (iac_validate grava uma operação no histórico).</param>
/// <param name="ContractVersion">A versão do contrato (entrada e saída). Sobe a cada mudança em um dos dois esquemas; o teste de contrato
/// recusa mudança sem versão nova. A IDE a lê em _meta (spock/contractVersion) no tools/list.</param>
/// <param name="ServerAudits">O servidor registra a chamada; as demais ferramentas registram a si mesmas, com o que entregaram.</param>
public sealed record McpToolInfo(string Name, string Title, string Description, JsonObject InputSchema, bool OpenWorld = false,
    JsonObject? OutputSchema = null, bool ReadOnly = true, bool ServerAudits = false, IReadOnlyList<string>? Aliases = null, int ContractVersion = 1);

/// <param name="Client">O nome que a IDE deu de si no initialize; é o que ela diz, não uma identidade conferida.</param>
public sealed record McpCall(JsonObject Arguments, string? Client, CancellationToken Ct)
{
    /// <summary>O projeto que a ferramenta resolveu; o servidor o usa para registrar a chamada.</summary>
    public string? ProjectId { get; set; }
}

/// <param name="Structured">A mesma resposta em JSON (structuredContent). O texto vai sempre junto: há cliente que descarta a
/// resposta que vem só estruturada.</param>
/// <param name="WarningCode">Aviso estável (ex.: SOURCE_STALE): a chamada deu certo; o código vai em _meta, sem isError.</param>
public sealed record McpReply(string Text, JsonObject? Structured = null, string? WarningCode = null);

public sealed record McpTool(McpToolInfo Info, Func<McpCall, Task<string>> Call)
{
    public McpTool(McpToolInfo info, Func<JsonObject, string> call) : this(info, request => Task.FromResult(call(request.Arguments)))
    {
    }

    // Nulo nas ferramentas que só respondem em texto.
    public Func<McpCall, Task<McpReply>>? Reply { get; private init; }

    public static McpTool Structured(McpToolInfo info, Func<McpCall, Task<McpReply>> reply) =>
        new(info, async call => (await reply(call)).Text) { Reply = reply };
}

// O erro volta para o modelo como resultado da ferramenta, não como falha do protocolo: ele lê e corrige o pedido.
public sealed class McpToolException(string message, string code = McpErrorCodes.InvalidArgument) : Exception(message)
{
    public string Code { get; } = code;
}

// Um código estável por tipo de recusa: quem chama decide pelo código, não pelo texto. Chega no texto entre colchetes e em
// _meta["spock/errorCode"]. "Fora do escopo" e "não existe" têm o mesmo código de propósito.
public static class McpErrorCodes
{
    public const string InvalidArgument = "INVALID_ARGUMENT";
    public const string ProjectNotFound = "PROJECT_NOT_FOUND";
    public const string ProjectAmbiguous = "PROJECT_AMBIGUOUS";
    public const string ProjectNotAuthorized = "PROJECT_NOT_AUTHORIZED";
    public const string PolicyDenied = "POLICY_DENIED";
    public const string Unavailable = "UNAVAILABLE";
    public const string ItemNotFound = "ITEM_NOT_FOUND";
    public const string Internal = "INTERNAL_ERROR";
    /// <summary>Um tempo estourou dentro da leitura (runtime de IA, índice) sem a IDE ter cancelado.</summary>
    public const string Timeout = "TIMEOUT";
    /// <summary>A conexão passou do limite de chamadas da ferramenta na janela; a recusa não toca a ferramenta.</summary>
    public const string RateLimited = "RATE_LIMITED";
    /// <summary>Aviso (não erro): sync incompleta ou asOf acima do frescor. Vai em _meta spock/warningCode.</summary>
    public const string SourceStale = "SOURCE_STALE";

    // As recusas do Spock à IDE (projeto fora do escopo, ambíguo, não autorizado ou política que nega); as demais são erro de uso ou de falha.
    public static bool IsDenial(string code) => code is ProjectNotFound or ProjectAmbiguous or ProjectNotAuthorized or PolicyDenied;
}
