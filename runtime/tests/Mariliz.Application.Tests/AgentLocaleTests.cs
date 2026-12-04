using Mariliz.Application.Settings;

namespace Mariliz.Application.Tests;

public sealed class AgentLocaleTests
{
    [Fact]
    public void Normaliza_e_aplica_instrucao_sem_duplicar()
    {
        Assert.Equal("en", AgentLocale.Normalize("EN"));
        Assert.Equal("pt-BR", AgentLocale.Normalize(null));

        var basePrompt = "Você é um assistente.";
        var once = AgentLocale.Apply(basePrompt, "en");
        Assert.Contains("Reply in English", once, StringComparison.Ordinal);
        Assert.Equal(once, AgentLocale.Apply(once, "en"));
    }
}
