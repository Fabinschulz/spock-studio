using System.Text.Json.Nodes;
using Mariliz.Application.Permissions;
using Mariliz.Core.Text;

namespace Mariliz.Application.Protocol;

internal sealed class PermissionRequestHandler(PermissionRuleService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.Permission;

    Task<JsonObject> IRequestHandler.HandleAsync(string method, RequestParams p, CancellationToken ct) => Task.FromResult(Handle(method, p));

    public JsonObject Handle(string method, RequestParams p) => method switch
    {
        ProtocolMethods.PermissionRuleList => new JsonObject
        {
            ["rules"] = new JsonArray(service.List(p.Str("projectId")).Select(Rule).ToArray())
        },
        ProtocolMethods.PermissionRuleAdd => new JsonObject
        {
            ["rule"] = Rule(service.Add(p.Str("projectId"), Id(p, "runId", "run-"), Approval(p), p.Str("kind")))
        },
        ProtocolMethods.PermissionRuleRevoke => Revoke(p),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private JsonObject Revoke(RequestParams p)
    {
        service.Revoke(p.Str("projectId"), Id(p, "ruleId", "rul-"));
        return new JsonObject { ["revoked"] = true };
    }

    // Só o que a tela precisa: o projeto e a versão da política ficam no motor.
    private static JsonNode Rule(PermissionRule rule) => new JsonObject
    {
        ["id"] = rule.Id,
        ["kind"] = rule.Kind,
        ["scope"] = rule.Scope,
        ["createdAt"] = rule.CreatedAt.ToString("O")
    };

    private static string Approval(RequestParams p) =>
        Ids.IsApprovalId(p.Str("approvalId")) ? p.Str("approvalId") : throw new ParamException("'approvalId' não tem o formato esperado.");

    private static string Id(RequestParams p, string name, string prefix) =>
        Ids.Is(p.Str(name), prefix) ? p.Str(name) : throw new ParamException($"'{name}' não tem o formato esperado.");
}
