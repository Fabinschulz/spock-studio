using Mariliz.Core.Reporting;

namespace Mariliz.Application.Tests;

public class ReportScrubberTests
{
    // Os valores abaixo são inventados e só têm a forma de uma chave.
    [Theory]
    [InlineData("falhou com a chave sk-abcdefghijklmnop1234", "falhou com a chave [segredo]")]
    [InlineData("token ghp_abcdefghijklmnopqrstuvwxyz0123456789 recusado", "token [segredo] recusado")]
    [InlineData("enviou Bearer abc.def-ghi", "enviou Bearer [segredo]")]
    [InlineData("api_key=meuvalor123 enviada", "api_key=[segredo] enviada")]
    [InlineData("Password: \"senha com espaço\"", "Password: [segredo]")]
    [InlineData("jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.c2lnbmF0dXJl fim", "jwt [segredo] fim")]
    [InlineData("hash 0123456789abcdef0123456789abcdef0123 fim", "hash [segredo] fim")]
    [InlineData("conexão https://usuario:senhaSecreta@host.example/db caiu", "conexão [segredo]/db caiu")]
    public void Segredos_viram_marcador(string input, string expected) =>
        Assert.Equal(expected, ReportScrubber.Text(input));

    [Theory]
    [InlineData(@"não achei C:\Users\ana\loja\app.cs", "não achei [caminho]")]
    [InlineData(@"sem acesso a \\servidor\pasta\projeto.json", "sem acesso a [caminho]")]
    [InlineData("não achei /home/ana/loja/app.cs", "não achei [caminho]")]
    [InlineData("pasta /Users/ana/loja inexistente", "pasta [caminho] inexistente")]
    [InlineData("falha em 'C:\\Users\\ana\\loja\\x.txt'", "falha em '[caminho]'")]
    public void Caminhos_viram_marcador(string input, string expected) =>
        Assert.Equal(expected, ReportScrubber.Text(input));

    [Fact]
    public void O_valor_do_cabecalho_Authorization_some()
    {
        var result = ReportScrubber.Text("Authorization: Bearer abc.def.ghi");

        Assert.DoesNotContain("abc.def.ghi", result);
        Assert.Contains(ReportScrubber.Secret, result);
    }

    [Fact]
    public void Email_vira_marcador() =>
        Assert.Equal("convite para [email] falhou", ReportScrubber.Text("convite para ana.souza+loja@exemplo.com.br falhou"));

    [Theory]
    [InlineData("Falha interna ao ler o manifesto")]
    [InlineData("Object reference not set to an instance of an object.")]
    [InlineData("Valor 42 fora do intervalo de 1 a 10 em Mariliz.Application.Plan.PlanBuilder")]
    [InlineData("https://exemplo.com/docs/erro")]
    public void Texto_comum_passa_intacto(string text) => Assert.Equal(text, ReportScrubber.Text(text));

    [Fact]
    public void Localizacao_limpa_caminho_e_email_mas_nao_confunde_nome_de_arquivo_comprido_com_segredo()
    {
        const string longName = "SomeVeryLongGeneratedFileNameThatKeepsGoingAndGoingForwardAndMore.cs";

        Assert.Equal(longName, ReportScrubber.Location(longName));
        Assert.Equal("[caminho]", ReportScrubber.Location(@"C:\Users\ana\Spock\" + longName));
        Assert.Equal("[email]", ReportScrubber.Location("ana@exemplo.com"));
    }

    [Fact]
    public void Marcadores_sao_os_mesmos_da_interface()
    {
        Assert.Equal("[segredo]", ReportScrubber.Secret);
        Assert.Equal("[caminho]", ReportScrubber.Path);
        Assert.Equal("[email]", ReportScrubber.Email);
    }
}
