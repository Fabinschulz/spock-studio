using System.Text.RegularExpressions;
using Mariliz.Application.Databases;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// O cofre falso dos outros testes aceita qualquer chave; os cofres de verdade (DPAPI, Keychain, Secret Service) só aceitam o formato dos
// identificadores do motor. Estes testes seguram a regra que deixou de valer uma vez: salvar um banco de rede falhava com "Identificador
// fora do formato esperado" porque a chave da senha era "db:projeto:banco".
public sealed partial class DatabaseSecretsTests
{
    [GeneratedRegex(@"^conn-[0-9a-f]{12}\z")]
    private static partial Regex VaultKey();

    [Theory]
    [InlineData("proj-abc", "loja")]
    [InlineData("proj-abc", "banco_relatorios")]
    [InlineData("um id estável com espaço", "banco:com:dois-pontos")]
    public void A_chave_da_senha_tem_o_formato_que_os_cofres_aceitam(string project, string database)
    {
        Assert.Matches(VaultKey(), DatabaseSecrets.KeyOf(project, database));
    }

    [Fact]
    public void A_chave_e_estavel_e_muda_com_o_projeto_e_com_o_banco()
    {
        Assert.Equal(DatabaseSecrets.KeyOf("proj-a", "loja"), DatabaseSecrets.KeyOf("proj-a", "loja"));
        Assert.NotEqual(DatabaseSecrets.KeyOf("proj-a", "loja"), DatabaseSecrets.KeyOf("proj-a", "estoque"));
        Assert.NotEqual(DatabaseSecrets.KeyOf("proj-a", "loja"), DatabaseSecrets.KeyOf("proj-b", "loja"));
    }

    [Fact]
    public void A_chave_nao_deixa_o_id_do_banco_no_nome_do_arquivo_do_cofre()
    {
        Assert.DoesNotContain("loja", DatabaseSecrets.KeyOf("proj-a", "loja"));
    }

    [Fact]
    public void O_cofre_do_windows_guarda_e_devolve_a_senha_do_banco()
    {
        if (!OperatingSystem.IsWindows()) return;
        var dataRoot = Path.Combine(Path.GetTempPath(), "spock-db-secret-" + Guid.NewGuid().ToString("N"));
        try
        {
            var vault = new DpapiSecretVault(dataRoot);
            var key = DatabaseSecrets.KeyOf("proj-abc", "banco_relatorios");

            vault.Store(key, "senha-que-nao-pode-voltar-na-tela");

            Assert.True(vault.TryRead(key, out var secret));
            Assert.Equal("senha-que-nao-pode-voltar-na-tela", secret);
            vault.Remove(key);
            Assert.False(vault.TryRead(key, out _));
        }
        finally
        {
            if (Directory.Exists(dataRoot)) Directory.Delete(dataRoot, recursive: true);
        }
    }
}
