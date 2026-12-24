using System.Text.Json.Nodes;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// O motor falso do entryReach: responde com a resposta que o teste montou (em geral uma fixture do contrato, que é o que o Python escreve), recortada para os arquivos
// pedidos como o motor faria, e deixa as outras perguntas para o motor de dentro (o FakeMap do impacto ou o da atenção).
internal sealed class FakeEntryReachEngine(IKnowledgeSearchRuntime inner) : IKnowledgeSearchRuntime
{
    /// <summary>Nulo é o motor que não conhece a operação: a resposta sai sem ela.</summary>
    public JsonObject? Answer { get; set; }

    public List<JsonObject> Requests { get; } = [];

    public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
    {
        var graph = request["graph"] as JsonObject;
        if (graph?["op"]?.GetValue<string>() != "entryReach") return inner.SearchKnowledgeAsync(request, ct);
        Requests.Add((JsonObject)request.DeepClone());
        var reply = new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true, ["graph"] = new JsonObject() };
        if (Answer is not null) reply["graph"]!["entryReach"] = Cut(Answer, [.. graph["paths"]!.AsArray().Select(item => item!.GetValue<string>())]);
        return Task.FromResult(reply);
    }

    private static JsonObject Cut(JsonObject answer, List<string> paths)
    {
        var cut = (JsonObject)answer.DeepClone();
        var files = cut["files"]!.AsArray().Where(file => paths.Contains(file!["file"]!.GetValue<string>())).Select(file => file!.DeepClone()).ToList();
        var cited = files.SelectMany(file => file["entryPoints"]!.AsArray().Select(hit => hit!["capability"]!.GetValue<string>())).ToHashSet(StringComparer.Ordinal);
        cut["files"] = new JsonArray([.. files]);
        cut["capabilities"] = new JsonArray([.. cut["capabilities"]!.AsArray().Where(item => cited.Contains(item!["id"]!.GetValue<string>())).Select(item => item!.DeepClone())]);
        return cut;
    }
}
