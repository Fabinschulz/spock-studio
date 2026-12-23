using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Quality;
using static Mariliz.Application.Mcp.McpSchema;

namespace Mariliz.Application.Mcp;

// O resumo do impacto do diff que spock_review_changes e spock_delivery_check devolvem (contrato versão 3, campo opcional "impact"): o mesmo JSON nas duas,
// lido do que a revisão gravou. Revisão sem o resumo (as anteriores à versão 3) não leva o campo, e a resposta é a de antes.
internal static class ReviewImpactView
{
    public const string Key = "impact";

    private const string Notice =
        "Impacto lido do mapa do índice: dependentes de código que ficaram fora da alteração. \"Sem teste direto\" é o que o mapa mostra (o teste que só importa o arquivo, " +
        "sem a convenção de teste, não aparece), não prova de que o dependente não é testado. Informa e nunca muda o veredito.";

    public static JsonObject Schema() => Object("O impacto dos arquivos alterados no mapa do índice, como a revisão o leu. Só aparece nas revisões feitas a partir da versão 3 do contrato.", new JsonObject
    {
        ["state"] = Enum("read (o mapa respondeu), unavailable (o mapa foi consultado e não respondeu) ou not_run (o mapa não foi consultado: sem mapa nesta sessão ou nenhum arquivo de código alterado).",
            ReviewImpactStates.Read, ReviewImpactStates.Unavailable, ReviewImpactStates.NotRun),
        ["reason"] = NullableText("Por que o mapa não respondeu; nulo quando respondeu."),
        ["seeds"] = Count("Quantos arquivos alterados foram perguntados ao mapa."),
        ["depth"] = Count("Quantos saltos a travessia seguiu (0 quando o mapa não respondeu)."),
        ["graphRevision"] = NullableCount("A revisão do grafo que respondeu; nula quando não houve resposta do motor."),
        ["total"] = Count("Quantos dependentes de código, fora da alteração, o mapa alcançou. 'dependents' traz os primeiros."),
        ["dependents"] = List(Object("Um dependente fora da alteração.", new JsonObject
        {
            ["path"] = Text("Arquivo do projeto."),
            ["kind"] = Enum("A relação do último salto: uses (usa o nome) ou imports (importa).", MapKinds.Uses, MapKinds.Imports),
            ["distance"] = Count("Quantos saltos o separam do arquivo alterado (1 é dependente direto)."),
            ["strength"] = Enum("A faixa do caminho: strong (todas as relações explícitas no código), probable (alguma inferida) ou possible (há dúvida). É faixa, não probabilidade.",
                ImpactStrength.Strong, ImpactStrength.Probable, ImpactStrength.Possible),
            ["route"] = Strings("Do arquivo alterado até o dependente, os arquivos do caminho (os dois pontas incluídas)."),
            ["test"] = Enum("direct (o mapa liga um teste a ele), none (a travessia chegou até onde o teste dele apareceria e não achou) ou not_verifiable (está no último salto: o teste dele ficaria além da profundidade lida).",
                DependentTestStates.Direct, DependentTestStates.None, DependentTestStates.NotVerifiable)
        }), $"Até {ReviewImpactSummary.MaxDependents}, do mais perto e firme ao mais longe e fraco."),
        ["withoutTest"] = Count("Quantos dependentes o mapa não liga a nenhum teste, dentro do que a travessia alcançou."),
        ["withoutTestPaths"] = Strings($"Os primeiros deles (até {ReviewImpactSummary.MaxWithoutTest}), do mais perto e firme ao mais longe e fraco."),
        ["notVerifiable"] = Count("Quantos dependentes estão no último salto e por isso não dá para dizer se têm teste."),
        ["cut"] = Object("O que os tetos do motor cortaram.", new JsonObject
        {
            ["omitted"] = Count("Arquivos que a travessia viu e não mostrou, os de menor força primeiro, com vagas guardadas para testes. Zero é 'nada cortado'; com corte, um teste que não apareceu pode existir.")
        }),
        ["blindSpots"] = List(Object("O que o mapa não enxerga neste diff.", new JsonObject
        {
            ["kind"] = Text("O tipo (approximation, reflection, stale_map, dependents_cut, not_indexed e outros que o motor declara)."),
            ["detail"] = Text("A frase que diz o que não é visto."),
            ["where"] = NullableText("O arquivo ou a linguagem a que se refere; nulo quando vale para o diff inteiro.")
        }), "Sempre presente e nunca vazio: uma resposta sem ponto cego pareceria uma garantia que o mapa não dá."),
        ["stale"] = Object("Se o mapa conferiu o disco e o que mudou depois da indexação.", new JsonObject
        {
            ["checked"] = Flag("A análise conferiu o disco. Falso é 'não conferido', não 'nada mudou'."),
            ["files"] = Strings("Arquivos do caminho que mudaram depois da indexação: a relação que o mapa tem deles pode estar velha.")
        }),
        ["notice"] = Text("O que o resumo mede e o que não mede.")
    }, nullable: false);

    public static void Add(JsonObject structured, ReviewImpact? impact)
    {
        if (impact is not null) structured[Key] = Of(impact);
    }

    public static JsonObject Of(ReviewImpact impact) => new()
    {
        ["state"] = impact.State, ["reason"] = impact.Reason, ["seeds"] = impact.Seeds, ["depth"] = impact.Depth, ["graphRevision"] = impact.GraphRevision,
        ["total"] = impact.Total,
        ["dependents"] = new JsonArray(impact.Dependents.Select(item => (JsonNode)new JsonObject
        {
            ["path"] = item.Path, ["kind"] = item.Kind, ["distance"] = item.Distance, ["strength"] = item.Strength, ["route"] = StringArray(item.Route), ["test"] = item.Test
        }).ToArray()),
        ["withoutTest"] = impact.WithoutTest, ["withoutTestPaths"] = StringArray(impact.WithoutTestPaths), ["notVerifiable"] = impact.NotVerifiable,
        ["cut"] = new JsonObject { ["omitted"] = impact.CutOmitted },
        ["blindSpots"] = new JsonArray(impact.BlindSpots.Select(spot => (JsonNode)new JsonObject { ["kind"] = spot.Kind, ["detail"] = spot.Detail, ["where"] = spot.Where }).ToArray()),
        ["stale"] = new JsonObject { ["checked"] = impact.StaleChecked, ["files"] = StringArray(impact.StaleFiles) },
        ["notice"] = Notice
    };

    /// <summary>A linha de texto que o agente lê: o que o mapa alcançou, quem ficou sem teste direto e os pontos cegos, sem repetir a lista.</summary>
    public static string Sentence(ReviewImpact impact)
    {
        if (impact.State != ReviewImpactStates.Read) return $"Impacto: não lido. {impact.Reason}";
        var spots = DependencyImpact.BlindSpotSummary(impact.BlindSpots);
        var blind = spots.Length > 0 ? $" Pontos cegos: {spots}." : " O mapa é uma aproximação: confira os pontos cegos em impact.blindSpots.";
        var cut = impact.CutOmitted > 0 ? $" A travessia cortou {impact.CutOmitted} arquivo(s)." : "";
        var stale = impact.StaleFiles.Count > 0 ? $" {impact.StaleFiles.Count} arquivo(s) do caminho mudaram depois da indexação." : "";
        if (impact.Total == 0)
            return $"Impacto: nenhum dependente de código fora da alteração no mapa (até {impact.Depth} saltos); isso não prova que ninguém usa.{cut}{stale}{blind}";

        var without = impact.WithoutTest == 0 ? "todos os conferidos têm teste direto no mapa"
            : $"{impact.WithoutTest} sem teste direto no mapa ({string.Join(", ", impact.WithoutTestPaths.Take(3))}{(impact.WithoutTest > 3 ? $" e mais {impact.WithoutTest - 3}" : "")})";
        var unchecked_ = impact.NotVerifiable > 0 ? $"; {impact.NotVerifiable} no último salto sem conferência" : "";
        return $"Impacto: {impact.Total} dependente(s) de código fora da alteração (até {impact.Depth} saltos); {without}{unchecked_}. Informa, não muda o veredito.{cut}{stale}{blind}";
    }
}
