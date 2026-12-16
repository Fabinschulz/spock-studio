using System.Text.Json.Nodes;
using Mariliz.Application.Boot;
using Mariliz.Application.Conversation;
using Mariliz.Application.Management;

namespace Mariliz.Application.Tests;

// "Minhas tarefas" (L8): o Boot lê o pedido como filtro, e o resumo diz que a lista é da pessoa.
public class MineFilterTests
{
    [Theory]
    [InlineData("Liste minhas tarefas abertas no Jira")]
    [InlineData("quais tarefas estão atribuídas a mim?")]
    [InlineData("o que tem comigo para fazer")]
    public void O_pedido_minhas_vira_o_filtro_da_pessoa(string text)
    {
        var filter = Assert.Single(CapabilityParameters.ExtractFilters("management.open_items", text));

        Assert.Equal("assignee", filter.Filter.Name);
        Assert.Equal([ProjectOpenItems.MineValue], filter.Values);
    }

    [Theory]
    [InlineData("Liste as tarefas abertas")]
    [InlineData("tarefas abertas do meu time")]
    [InlineData("minha equipe tem tarefas atrasadas?")]
    public void Sem_pedir_as_suas_a_lista_fica_inteira(string text) =>
        Assert.Empty(CapabilityParameters.ExtractFilters("management.open_items", text));

    [Fact]
    public void O_filtro_so_aceita_o_valor_da_ficha()
    {
        Assert.Equal([ProjectOpenItems.MineValue], CapabilityParameters.BoundFilter("management.open_items", "assignee", ["me", "todos"]));
        Assert.Empty(CapabilityParameters.BoundFilter("management.open_items", "assignee", ["ana"]));
    }

    [Fact]
    public void O_resumo_diz_que_a_lista_e_da_pessoa()
    {
        var mine = CapabilitySummaries.Describe("management.open_items", Result(total: 2, mine: true));
        var none = CapabilitySummaries.Describe("management.open_items", Result(total: 0, mine: true));
        var all = CapabilitySummaries.Describe("management.open_items", Result(total: 2, mine: false));

        Assert.Equal("2 tarefas abertas em seu nome nas fontes do projeto.", mine.Headline);
        Assert.Equal("Nenhuma tarefa aberta em seu nome nas fontes do projeto.", none.Headline);
        Assert.Equal("2 tarefas abertas nas fontes do projeto.", all.Headline);
    }

    [Fact]
    public void A_ferramenta_da_conversa_oferece_o_filtro_e_devolve_so_ele_para_a_tela()
    {
        var registry = new CapabilityRegistry();
        var capability = registry.Find("management.open_items")!;

        var arguments = ConversationTools.Arguments(capability, new JsonObject { ["assignee"] = new JsonArray("me", "outra"), ["projectId"] = "x" }, "p-1");

        Assert.Equal("p-1", arguments["projectId"]!.GetValue<string>());
        var filters = ConversationTools.FiltersOf(arguments)!;
        Assert.Equal([ProjectOpenItems.MineValue], filters["assignee"]);
        Assert.Null(ConversationTools.FiltersOf(new JsonObject { ["projectId"] = "p-1", ["limit"] = 3 }));
    }

    private static JsonObject Result(int total, bool mine) => new()
    {
        ["items"] = new JsonArray([.. Enumerable.Range(0, total).Select(_ => (JsonNode)new JsonObject())]),
        ["total"] = total,
        ["complete"] = true,
        ["mine"] = mine
    };
}
