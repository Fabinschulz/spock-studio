using Mariliz.Application.Boot;

namespace Mariliz.Application.Tests;

public class ProjectScopeTests
{
    [Theory]
    [InlineData("liste as tarefas do jira")]
    [InlineData("quero integrar pagamento neste projeto")]
    [InlineData("explique a arquitetura do sistema")]
    [InlineData("como funciona a autenticacao neste codigo")]
    [InlineData("configurar o harness")]
    public void Sinais_de_trabalho_no_projeto_contam_como_relacionados(string text)
    {
        Assert.True(ProjectScope.LooksRelated(IntentRecognizer.Tokens(text)));
    }

    [Theory]
    [InlineData("me fala sobre carros")]
    [InlineData("qual a previsao do tempo")]
    [InlineData("quero um bolo de chocolate")]
    [InlineData("ok")]
    [InlineData("conte uma piada")]
    public void Assunto_generico_nao_conta_como_projeto(string text)
    {
        Assert.False(ProjectScope.LooksRelated(IntentRecognizer.Tokens(text)));
    }
}
