using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Repositories;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

/// <summary>Uma evidência do envelope: o arquivo e, quando o motor a tem, as linhas. Nulo é "Sem dado", nunca um valor de enchimento.</summary>
/// <param name="Stale">Só quando a consulta conferiu o disco: <c>true</c> se o arquivo mudou depois da indexação. Nulo é "não conferido".</param>
/// <param name="Basis">O que sustenta o arquivo na resposta (os nomes dos sinais, por exemplo).</param>
internal sealed record BrainEvidence(string File, int? StartLine, int? EndLine, bool? Stale, string Basis);

/// <param name="ByTotal">O que o teto do motor ou da ferramenta tirou da lista.</param>
/// <param name="ByOutput">O que o orçamento de texto da resposta deixou fora.</param>
/// <param name="ByDepth">O que o teto por salto tirou, nas ferramentas que percorrem o grafo.</param>
internal sealed record BrainCut(int ByTotal, int ByOutput, IReadOnlyList<ReachDepthCut>? ByDepth = null);

/// <param name="IndexState">Um de <see cref="IndexStates"/> (a base do projeto contra o commit do índice) ou <see cref="BrainEnvelope.NotIndexed"/>.</param>
/// <param name="Confidence">A menor classe de confiança usada no resultado (<see cref="MapConfidence"/>); nulo quando o resultado não afirma nada.</param>
internal sealed record BrainEnvelopeData(
    string ProjectId, string Name, int? GraphRevision, DateTimeOffset GeneratedAt, string IndexState, string? Confidence, IReadOnlyList<BrainEvidence> Evidence,
    IReadOnlyList<ReachBlindSpot> BlindSpots, BrainCut Cut, ReachStale Stale);

/// <param name="State">Um de <see cref="IndexStates"/> ou <see cref="BrainEnvelope.NotIndexed"/>.</param>
/// <param name="Notes">O que a conferência do índice disse (atrasado em relação ao git, atualização em curso): vira ponto cego, não erro.</param>
internal sealed record BrainIndexState(string State, IReadOnlyList<ReachBlindSpot> Notes);

/// <summary>
/// O envelope comum das ferramentas <c>spock_brain_*</c> (documento 8, seção 3): revisão do grafo, hora, estado do índice, confiança como classe, evidência, pontos
/// cegos (sempre, e nunca vazios), o que foi cortado e o que mudou depois da indexação. O resultado próprio de cada ferramenta vai em <c>result</c>. Nenhum campo é
/// probabilidade.
/// </summary>
internal static class BrainEnvelope
{
    public const string NotIndexed = "not_indexed";

    // Da mais fraca para a mais forte: a confiança da raiz é a menor classe usada.
    private static readonly string[] Weakest = [MapConfidence.Broken, MapConfidence.Ambiguous, MapConfidence.Inferred, MapConfidence.Extracted, MapConfidence.Declared];

    public static string? Lowest(IEnumerable<string> classes) =>
        classes.Where(Weakest.Contains).MinBy(name => Array.IndexOf(Weakest, name));

    public static JsonObject Schema(JsonObject result) => Root(new JsonObject
    {
        ["projectId"] = Text("Id da cópia de trabalho (p-)."),
        ["name"] = Text("Nome de exibição do projeto."),
        ["graphRevision"] = NullableCount("A revisão do grafo que respondeu; nula quando o motor não respondeu."),
        ["generatedAt"] = Text("A hora da resposta, em UTC (ISO 8601)."),
        ["indexState"] = Enum("A base do projeto contra o commit que o índice leu: current (igual), behind (a base andou), ahead, diverged, unrelated, unknown (não há como comparar) ou not_indexed (não há índice).",
            IndexStates.Current, IndexStates.Behind, IndexStates.Ahead, IndexStates.Diverged, IndexStates.Unrelated, IndexStates.Unknown, NotIndexed),
        ["confidence"] = new JsonObject
        {
            ["type"] = new JsonArray("string", "null"),
            ["enum"] = new JsonArray(MapConfidence.Extracted, MapConfidence.Inferred, MapConfidence.Declared, MapConfidence.Ambiguous, MapConfidence.Broken, null),
            ["description"] = "A menor classe de confiança usada no resultado, como o índice a guarda; nula quando o resultado não afirma nada. É classe, não probabilidade."
        },
        ["evidence"] = List(Object("De onde veio um item do resultado.", new JsonObject
        {
            ["file"] = Text("O arquivo do projeto."),
            ["startLine"] = NullableCount("Primeira linha, quando o motor a tem; nula é 'Sem dado'."),
            ["endLine"] = NullableCount("Última linha, quando o motor a tem; nula é 'Sem dado'."),
            ["stale"] = new JsonObject { ["type"] = new JsonArray("boolean", "null"), ["description"] = "O arquivo mudou depois da indexação; nulo quando a consulta não conferiu o disco." },
            ["basis"] = Text("O que sustenta o arquivo no resultado.")
        }), "Um por arquivo listado no resultado: nada é afirmado sem origem."),
        ["blindSpots"] = List(Object("O que o mapa não enxerga nesta análise.", new JsonObject
        {
            ["kind"] = Text("O tipo (approximation, tests_convention, quality_dependencies e outros que o motor declara); um tipo novo chega como texto."),
            ["detail"] = Text("A frase que diz o que não é visto."),
            ["where"] = NullableText("O arquivo ou a linguagem a que se refere; nulo quando vale para a análise inteira.")
        }), "Sempre presente e nunca vazio: uma resposta sem ponto cego pareceria uma garantia que o mapa não dá."),
        ["cut"] = Object("O que foi cortado e não está no resultado.", new JsonObject
        {
            ["byDepth"] = List(Object("O que o teto por salto tirou de um salto.", new JsonObject
            {
                ["depth"] = Count("O salto."),
                ["omitted"] = Count("Arquivos vistos e não mostrados nesse salto.")
            }), "Vazio nas ferramentas que não percorrem o grafo."),
            ["byTotal"] = Count("O que o teto da lista tirou (o 'top' pedido ou o teto da análise)."),
            ["omitted"] = Count("A soma de tudo o que ficou fora. Zero é 'nada cortado'."),
            ["byOutput"] = Count("O que o orçamento de texto da resposta deixou fora do resultado.")
        }),
        ["stale"] = Object("Se a consulta conferiu o disco e o que mudou depois da indexação.", new JsonObject
        {
            ["checked"] = Flag("A consulta conferiu o disco. Falso é 'não conferido', não 'nada mudou'."),
            ["files"] = Strings("Arquivos do resultado que mudaram depois da indexação.")
        }),
        ["result"] = result
    });

    public static JsonObject Build(BrainEnvelopeData data, JsonObject result) => new()
    {
        ["projectId"] = data.ProjectId, ["name"] = data.Name, ["graphRevision"] = data.GraphRevision,
        ["generatedAt"] = data.GeneratedAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
        ["indexState"] = data.IndexState, ["confidence"] = data.Confidence,
        ["evidence"] = new JsonArray(data.Evidence.Select(item => (JsonNode)new JsonObject
        {
            ["file"] = item.File, ["startLine"] = item.StartLine, ["endLine"] = item.EndLine, ["stale"] = item.Stale, ["basis"] = item.Basis
        }).ToArray()),
        ["blindSpots"] = new JsonArray(data.BlindSpots.Select(spot => (JsonNode)new JsonObject { ["kind"] = spot.Kind, ["detail"] = spot.Detail, ["where"] = spot.Where }).ToArray()),
        ["cut"] = new JsonObject
        {
            ["byDepth"] = new JsonArray((data.Cut.ByDepth ?? []).Select(step => (JsonNode)new JsonObject { ["depth"] = step.Depth, ["omitted"] = step.Omitted }).ToArray()),
            ["byTotal"] = data.Cut.ByTotal, ["omitted"] = data.Cut.ByTotal + data.Cut.ByOutput + (data.Cut.ByDepth ?? []).Sum(step => step.Omitted), ["byOutput"] = data.Cut.ByOutput
        },
        ["stale"] = new JsonObject { ["checked"] = data.Stale.Checked, ["files"] = StringArray(data.Stale.Files) },
        ["result"] = result
    };
}
