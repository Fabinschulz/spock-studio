using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using Mariliz.Core.Discovery;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// 6.6: o corte do orçamento mudou de "tudo depois do primeiro que não cabe" para "o resto da seção do que não cabe". Aqui fica a regressão das intenções sem
// foco: com folga nada muda, e apertado o pacote leva tudo o que o corte antigo levava e, além disso, o que coube das seções seguintes.
public sealed partial class ContextIntentsTests
{
    // Cada seção da esquerda só se lê com a da direita (ContextEngine.SectionNeeds), e o teste confere pelo resultado.
    private static readonly (string Section, string Needs)[] Together =
    [
        ("flow", "sources"), ("risks", "flow"), ("items", "risks"), ("milestones", "sources"), ("pending", "state"), ("unverifiable", "state"), ("verified", "state")
    ];

    [Theory]
    [InlineData(ContextIntents.Bootstrap)]
    [InlineData(ContextIntents.Development)]
    [InlineData(ContextIntents.Investigation)]
    [InlineData(ContextIntents.Management)]
    [InlineData(ContextIntents.Infrastructure)]
    [InlineData(ContextIntents.Delivery)]
    [InlineData(ContextIntents.Architecture)]
    public async Task O_corte_novo_so_acrescenta_ao_que_o_antigo_levava_e_nao_quebra_a_ordem_de_cada_secao(string intent)
    {
        var integration = await LinkGitHubAsync(IdeLevel.Items);
        SeedInvestigation(integration);
        for (var i = 0; i < 4; i++) Decide($"Decisão {i}", "Texto da decisão com algumas palavras para ocupar espaço no orçamento do pacote.", "Motivo também.");
        Profile([new ProfileTool("test", "dotnet test", "dotnet test")]);
        var full = Compose(intent, ContextEngine.MaxBudget);
        Assert.Empty(full.Omitted);

        for (var budget = ContextEngine.MinBudget; budget <= full.UsedTokens + 200; budget += 60)
        {
            var package = Compose(intent, budget);
            var kept = package.Items.Select(item => (item.Section, item.Ref, item.Text)).ToList();
            var all = full.Items.Select(item => (item.Section, item.Ref, item.Text)).ToList();

            // Sempre um subconjunto, na mesma ordem.
            Assert.Equal(all.Where(kept.Contains), kept);
            // O prefixo global até o primeiro que ficou de fora (o resultado do corte antigo) continua todo lá.
            var prefix = all.TakeWhile(kept.Contains).ToList();
            Assert.Equal(prefix, kept.Take(prefix.Count));
            // Dentro de cada seção, o que entrou é o começo dela: nunca um item de prioridade menor no lugar de um maior.
            foreach (var group in all.GroupBy(item => item.Section))
            {
                var taken = group.TakeWhile(kept.Contains).Count();
                Assert.Equal(taken, group.Count(kept.Contains));
            }
            foreach (var (section, needs) in Together)
                if (all.Any(item => item.Section == needs) && !kept.Any(item => item.Section == needs))
                    Assert.DoesNotContain(kept, item => item.Section == section);
            if (kept.Count < all.Count) Assert.NotEmpty(package.Omitted);
            if (package.Items.Count > 0) Assert.InRange(package.UsedTokens, 1, budget);
        }
    }

    [Fact]
    public void Um_item_grande_de_uma_secao_nao_leva_junto_o_que_vem_depois_dela()
    {
        Decide("Decisão longa", string.Join(' ', Enumerable.Repeat("palavra longa de decisão", 15)), "Motivo.");
        var full = Compose(ContextIntents.Development, ContextEngine.MaxBudget);
        var decision = Assert.Single(In(full, "decisions"));
        Assert.Contains(full.Items.SkipWhile(item => item != decision).Skip(1), item => item.Section == "warnings");
        var counter = new TiktokenTokenizers().For(null, null);

        var package = Compose(ContextIntents.Development, full.UsedTokens - counter.Count(decision.Text) + 20);

        Assert.DoesNotContain(package.Items, item => item.Section == "decisions");
        Assert.Contains(package.Items, item => item.Section == "warnings");
        Assert.Contains(package.Omitted, item => item.Section == "decisions");
    }
}
