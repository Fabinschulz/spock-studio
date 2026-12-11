using Mariliz.Application.Execution;
using Mariliz.Application.Repositories;

namespace Mariliz.Application.Tests;

// Cenário 7 (URL manual) e a segurança do que entra no clone: o endereço é validado antes de qualquer rede ou pasta.
public sealed class RepositoryRemoteParserTests
{
    [Theory]
    [InlineData("https://github.com/organizacao/projeto.git")]
    [InlineData("https://github.com/organizacao/projeto")]
    [InlineData("https://GitHub.com/organizacao/projeto/")]
    [InlineData("git@github.com:organizacao/projeto.git")]
    [InlineData("organizacao/projeto")]
    public void As_formas_do_mesmo_repositorio_viram_o_mesmo_endereco_https(string text)
    {
        var remote = RepositoryRemoteParser.Parse(text);

        Assert.Equal("https://github.com/organizacao/projeto.git", remote.CloneUrl);
        Assert.Equal("github.com/organizacao/projeto", remote.Key);
        Assert.Equal(RepositoryProviders.GitHub, remote.Provider);
        Assert.Equal("organizacao/projeto", remote.FullName);
    }

    [Theory]
    [InlineData("https://gitlab.com/grupo/sub/projeto.git", RepositoryProviders.GitLab, "grupo/sub", "projeto")]
    [InlineData("https://bitbucket.org/time/app", RepositoryProviders.Bitbucket, "time", "app")]
    [InlineData("https://git.empresa.com.br/time/app.git", RepositoryProviders.Other, "time", "app")]
    public void Identifica_o_provedor(string text, string provider, string owner, string name)
    {
        var remote = RepositoryRemoteParser.Parse(text);

        Assert.Equal(provider, remote.Provider);
        Assert.Equal(owner, remote.Owner);
        Assert.Equal(name, remote.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("file:///c:/repos/projeto")]
    [InlineData("ext::sh -c touch% /tmp/pwned")]
    [InlineData("ssh://git@github.com/org/projeto.git")]
    [InlineData("git://github.com/org/projeto.git")]
    [InlineData("http://github.com/org/projeto.git")]
    [InlineData("https://usuario:senha@github.com/org/projeto.git")]
    [InlineData("https://ghp_abcdef123456@github.com/org/projeto.git")]
    [InlineData("--upload-pack=touch pwned")]
    [InlineData("-oProxyCommand=calc")]
    [InlineData("https://localhost/org/projeto.git")]
    [InlineData("https://127.0.0.1/org/projeto.git")]
    [InlineData("https://[::1]/org/projeto.git")]
    [InlineData("https://github.com:8443/org/projeto.git")]
    [InlineData("https://github.com/org/projeto.git?token=1")]
    [InlineData("https://github.com/org/projeto.git#frag")]
    [InlineData("https://github.com/org")]
    [InlineData("https://github.com/org/../projeto")]
    [InlineData("https://github.com/org/pro jeto")]
    [InlineData("C:\\repos\\projeto")]
    [InlineData("/home/usuario/projeto")]
    public void Recusa_o_que_nao_da_para_clonar_sem_risco(string text)
    {
        var error = Assert.Throws<EngineException>(() => RepositoryRemoteParser.Parse(text));

        Assert.Equal(RepositoryRemoteParser.InvalidCode, error.Code);
    }

    [Fact]
    public void O_motivo_da_recusa_de_credencial_no_endereco_nao_repete_o_segredo()
    {
        RepositoryRemoteParser.TryParse("https://usuario:senha-secreta@github.com/org/projeto.git", out _, out var reason);

        Assert.DoesNotContain("senha-secreta", reason);
        Assert.Contains("token", reason);
    }

    [Theory]
    [InlineData("git@github.com:Org/Projeto.git", "github.com/org/projeto")]
    [InlineData("https://ghp_x:y@github.com/Org/Projeto.git", "github.com/org/projeto")]
    [InlineData("ssh://git@gitlab.com/grupo/app.git", "gitlab.com/grupo/app")]
    [InlineData("C:\\algum\\caminho", null)]
    [InlineData("", null)]
    public void A_chave_do_origin_ignora_credencial_protocolo_e_maiusculas(string origin, string? key)
    {
        Assert.Equal(key, RepositoryRemoteParser.KeyOf(origin));
    }

    [Fact]
    public void O_endereco_mostrado_nunca_traz_credencial()
    {
        Assert.Equal("https://github.com/Org/Projeto", RepositoryRemoteParser.Redact("https://ghp_segredo:x-oauth-basic@github.com/Org/Projeto.git"));
    }

    [Theory]
    [InlineData("develop,master,main", null, "develop")]
    [InlineData("master,main", null, "master")]
    [InlineData("main,feature/x", null, "main")]
    [InlineData("develop,main", "main", "main")]
    public void A_base_segue_develop_master_main_e_respeita_a_escolha_explicita(string available, string? requested, string expected)
    {
        var choice = BaseBranchPolicy.Choose(available.Split(','), requested);

        Assert.Equal(BaseChoiceStates.Chosen, choice.State);
        Assert.Equal(expected, choice.Name);
    }

    [Fact]
    public void Sem_nenhuma_das_tres_a_pessoa_escolhe_e_uma_branch_inexistente_e_invalida()
    {
        Assert.Equal(BaseChoiceStates.NeedsChoice, BaseBranchPolicy.Choose(["trunk", "release"], null).State);
        Assert.Equal(BaseChoiceStates.Invalid, BaseBranchPolicy.Choose(["develop"], "nao-existe").State);
        Assert.Equal("trunk", BaseBranchPolicy.Choose(["trunk"], "trunk").Name);
    }
}
