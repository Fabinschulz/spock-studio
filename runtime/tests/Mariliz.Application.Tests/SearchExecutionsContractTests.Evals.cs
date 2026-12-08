using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Tests;

// A medição do gabarito do projeto de ponta a ponta, com o Python de verdade: o gabarito mora no projeto, cada pergunta passa pelo índice e a
// área Busca lê estas respostas no Zod. O que sai na fixture é o que o índice devolveu; só os ids, a geração do índice e o tempo ficam fixos.
public partial class SearchExecutionsContractTests
{
    private const string GoldPath = ".spock/search-evals.json";

    private static readonly string Gold = new JsonObject
    {
        ["schema"] = "rag.ide-questions.external.v1",
        ["description"] = "Gabarito do projeto de teste.",
        ["project"] = new JsonObject { ["name"] = "loja", ["stacks"] = new JsonArray("dotnet") },
        ["cases"] = new JsonArray(
            new JsonObject
            {
                ["id"] = "romaneio", ["type"] = "structure", ["question"] = "onde o romaneio de despacho é consolidado",
                ["expect"] = new JsonArray("src/Loja/Pedidos/Fechamento.cs")
            },
            new JsonObject
            {
                ["id"] = "frete-padrao", ["type"] = "convention", ["question"] = "qual é a tabela padrão de frete",
                ["expect"] = new JsonArray("src/Loja/Frete/Tabela.cs", "docs/frete.md"), ["reject"] = new JsonArray("src/Loja/Pedidos/Fechamento.cs")
            },
            new JsonObject
            {
                ["id"] = "sem-resposta", ["type"] = "decision", ["question"] = "xilofone zarabatana",
                ["expect"] = new JsonArray("docs/frete.md"), ["note"] = "Nada no projeto fala disso: a busca volta vazia."
            })
    }.ToJsonString();

    [Fact]
    public async Task A_medicao_do_gabarito_passa_pelo_indice_de_verdade_e_as_fixtures_da_interface_saem_dela()
    {
        using var s = new Setup();
        s.Project.Write("docs/frete.md", "# Frete\n\nA tabela padrão de frete vale para todo pedido sem regra própria.\n");
        await s.Runtime.EnsureReadyAsync(CancellationToken.None);
        GoldenEval("search-evals-dataset-missing.json", s.Call(ProtocolMethods.SearchEvalsDataset), s.ProjectId);

        s.Project.Write(GoldPath, Gold.Replace("\"decision\"", "\"library\""));
        GoldenEval("search-evals-dataset-invalid.json", s.Call(ProtocolMethods.SearchEvalsDataset), s.ProjectId);

        s.Project.Write(GoldPath, Gold);
        await s.Index();
        GoldenEval("search-evals-dataset.json", s.Call(ProtocolMethods.SearchEvalsDataset), s.ProjectId);

        var result = s.Call(ProtocolMethods.SearchEvalsRun);
        var run = result["run"]!;

        var questions = run["questions"]!.AsArray();
        Assert.Equal(["romaneio", "frete-padrao", "sem-resposta"], questions.Select(item => item!["id"]!.GetValue<string>()));
        // O índice de verdade acha o arquivo do romaneio em primeiro, e não acha nada para a pergunta sem resposta.
        Assert.Equal(1, questions[0]!["firstPosition"]!.GetValue<int>());
        Assert.Equal((0, 0), (questions[2]!["firstPosition"]!.GetValue<int>(), questions[2]!["documents"]!.AsArray().Count));
        Assert.Equal((3, 4, 1), (run["summary"]!["questions"]!.GetValue<int>(), run["summary"]!["expected"]!.GetValue<int>(), run["summary"]!["empty"]!.GetValue<int>()));
        Assert.StartsWith("idx-", run["indexGeneration"]!.GetValue<string>());
        // O gabarito tem as perguntas escritas nele: se entrasse no índice, seria o primeiro resultado de todas.
        Assert.All(questions, item => Assert.DoesNotContain(GoldPath, item!["documents"]!.AsArray().Select(path => path!.GetValue<string>())));
        // As perguntas do gabarito não são uso da busca.
        Assert.Empty(s.Store.ListIds(s.ProjectId));
        var disk = string.Concat(Directory.GetFiles(Path.Combine(s.Project.DataDir, "projects", s.ProjectId, "search-evals")).Select(File.ReadAllText));
        Assert.DoesNotContain("romaneio de despacho", disk);
        Assert.DoesNotContain(Body, disk);

        GoldenEval("search-evals-run.json", result, s.ProjectId);
        GoldenEval("search-evals-runs-list.json", s.Call(ProtocolMethods.SearchEvalsRunsList), s.ProjectId);
    }

    private void GoldenEval(string name, JsonObject result, string projectId)
    {
        var text = EvalRunId().Replace(result.ToJsonString(), match =>
        {
            if (!_stable.TryGetValue(match.Value, out var id)) _stable[match.Value] = id = $"sev-20261207T120000000Z-{_stable.Count + 1:x8}";
            return id;
        });
        Golden(name, JsonNode.Parse(text)!.AsObject(), projectId);
    }

    [GeneratedRegex(@"sev-\d{8}T\d{9}Z-[0-9a-f]{8}")]
    private static partial Regex EvalRunId();
}
