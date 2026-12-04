using Mariliz.Application.Models;

namespace Mariliz.Application.Tests;

public class ModelPricesTests
{
    [Fact]
    public void Cada_modelo_do_catalogo_tem_preco_e_ids_nao_se_repetem()
    {
        Assert.Equal(ModelPrices.All.Count, ModelPrices.All.Select(price => price.Model).Distinct().Count());
        Assert.All(ModelProviders.All.SelectMany(provider => provider.Models), option =>
            Assert.True(ModelPrices.HasPrice(option.Id), option.Id));
        Assert.All(ModelCompatibleGateways.All.SelectMany(gateway => gateway.Models), option =>
            Assert.True(ModelPrices.HasPrice(option.Id), option.Id));
    }

    [Fact]
    public void Estimativa_usa_taxa_por_milhao_e_zera_modelo_desconhecido()
    {
        // 1M input a 0,15 + 1M output a 0,60 = 0,75
        Assert.Equal(0.75, ModelPrices.EstimateUsd("gpt-4o-mini", 1_000_000, 1_000_000));
        Assert.Equal(0.000495, ModelPrices.EstimateUsd("gpt-4o-mini", 1700, 400));
        Assert.Equal(0, ModelPrices.EstimateUsd("modelo-que-nao-existe", 1000, 1000));
        Assert.Equal(0, ModelPrices.EstimateUsd(null, 100, 100));
    }
}
