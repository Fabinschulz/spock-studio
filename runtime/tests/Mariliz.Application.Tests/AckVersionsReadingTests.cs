using System.Text.Json.Nodes;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O ai.ack.v3 (grafo de impacto de um salto) segue aceito na leitura ao lado do v4 (grafo com distância e força): runtime de IA de antes e retrato guardado.
public class AckVersionsReadingTests
{
    private static JsonObject Ack(string name) => (JsonObject)ContractFiles.ReadFixture(Path.Combine("intelligence", "valid"), name + ".json")!;

    [Fact]
    public void A_borda_aceita_os_dois_acks_do_fluxo_de_engenharia_e_nenhum_outro()
    {
        Assert.Equal(["ai.ack.v3", "ai.ack.v4"], LoopbackAiRuntime.WorkflowAckSchemas);
    }

    [Theory]
    [InlineData("ai.ack.v3--completed")]
    [InlineData("ai.ack.v4--completed")]
    [InlineData("ai.ack.v3--failed")]
    [InlineData("ai.ack.v4--failed")]
    [InlineData("ai.ack.v3--interrupted")]
    [InlineData("ai.ack.v4--interrupted")]
    public void Os_dois_acks_viram_o_mesmo_retorno_do_fluxo(string name)
    {
        var ack = Ack(name);

        var read = AiWire.ReadAck(ack);

        Assert.Equal(ack["runId"]!.GetValue<string>(), read.RunId);
        Assert.Equal(ack["projectId"]!.GetValue<string>(), read.ProjectId);
    }

    [Fact]
    public void O_ack_v3_com_grafo_de_um_salto_e_o_v4_com_o_transitivo_chegam_ao_resultado_cada_um_com_o_seu_formato()
    {
        var v3 = WorkflowResult.From(AiWire.ReadAck(Ack("ai.ack.v3--com-grafo")));
        var v4 = WorkflowResult.From(AiWire.ReadAck(Ack("ai.ack.v4--com-grafo-transitivo")));

        Assert.Equal("engineering.impact.graph.v1", v3["dependencyGraph"]!["schema"]!.GetValue<string>());
        Assert.Null(v3["dependencyGraph"]!["blindSpots"]);
        Assert.Equal("engineering.impact.graph.v2", v4["dependencyGraph"]!["schema"]!.GetValue<string>());
        var nodes = v4["dependencyGraph"]!["files"]!.AsArray().SelectMany(file => file!["dependents"]!["items"]!.AsArray()).ToList();
        Assert.Contains(nodes, node => node!["distance"]!.GetValue<int>() == 2 && node["strength"]!.GetValue<string>() == "probable");
        Assert.All(nodes, node => Assert.NotNull(node!["via"]));
        Assert.NotEmpty(v4["dependencyGraph"]!["blindSpots"]!.AsArray());
        Assert.Equal(4, v4["dependencyGraph"]!["cut"]!["omitted"]!.GetValue<int>());
    }
}
