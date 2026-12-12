using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Handoff;

namespace Mariliz.Application.Protocol;

// A passagem da tarefa implementada para o QA. Só a interface chama (o ambiente remoto e as credenciais são decisão da pessoa): nenhum destes métodos
// entra no catálogo do Boot nem no MCP. Nada aqui executa o navegador, instala dependência, inicia a aplicação ou publica no provedor.
internal sealed class QualityHandoffRequestHandler(QaHandoffService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.QualityHandoff;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.QualityHandoffPrepare => Prepared(await service.PrepareAsync(Target(p), p.OptionalStr("base"), ct)),
        ProtocolMethods.QualityHandoffGet => new JsonObject { ["handoff"] = IntegrationJson.Node(service.Get(Target(p))) },
        ProtocolMethods.QualityHandoffEnvironment => new JsonObject { ["environment"] = IntegrationJson.Node(await service.EnvironmentAsync(Target(p), Remote(p), ct)) },
        ProtocolMethods.QualityHandoffReport => new JsonObject
        {
            ["link"] = IntegrationJson.Node(service.LinkReport(p.Str("projectId"), p.OptionalStr("taskId"), p.OptionalStr("key"), p.Str("assessmentId")))
        },
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static HandoffTarget Target(RequestParams p) => new(p.Str("projectId"), p.OptionalStr("taskId"), p.OptionalStr("key"), p.OptionalStr("branch"));

    private static JsonObject Prepared(HandoffOutcome outcome) => new()
    {
        ["handoff"] = IntegrationJson.Node(outcome.Handoff),
        ["registered"] = IntegrationJson.Node(outcome.Registered),
        ["notRegisteredReason"] = outcome.NotRegisteredReason
    };

    // O ambiente remoto é opcional: sem o objeto, só a prontidão do local é lida.
    private static EnvironmentInput? Remote(RequestParams p)
    {
        if (!p.Has("remote")) return null;
        if (p.Object("remote") is not { } node) throw new ParamException("'remote' precisa ser um objeto com kind e baseUrl.");
        var fields = new RequestParams(node);
        return new EnvironmentInput(fields.Str("kind"), fields.Str("baseUrl"), fields.StringList("allowedOrigins"), fields.StringList("readOnlyOrigins"), fields.Flag("allowPrivateNetwork"));
    }
}
