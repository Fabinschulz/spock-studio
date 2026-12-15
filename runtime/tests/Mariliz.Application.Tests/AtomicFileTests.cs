using Mariliz.Application.Persistence;

namespace Mariliz.Application.Tests;

public class AtomicFileTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mariliz-atomic-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Grava_criando_a_pasta_sem_deixar_arquivo_temporario()
    {
        var path = Path.Combine(_root, "a", "b", "dados.json");

        AtomicFile.Write(path, "{\"x\":1}");

        Assert.Equal("{\"x\":1}", File.ReadAllText(path));
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.tmp"));
    }

    [Fact]
    public void Regravar_troca_o_conteudo_inteiro()
    {
        var path = Path.Combine(_root, "dados.json");
        AtomicFile.Write(path, "um conteúdo bem mais longo do que o segundo");

        AtomicFile.Write(path, "curto");

        Assert.Equal("curto", File.ReadAllText(path));
    }

    [Fact]
    public void Arquivo_invalido_vai_para_a_quarentena_e_conta_como_ausente()
    {
        var path = Path.Combine(_root, "dados.json");
        AtomicFile.Write(path, "{ truncado");

        var read = AtomicFile.ReadJson<List<string>>(path, new System.Text.Json.JsonSerializerOptions());

        Assert.Null(read);
        Assert.False(File.Exists(path));
        Assert.Equal("{ truncado", File.ReadAllText(Assert.Single(Directory.GetFiles(_root, "dados.json.corrupt-*"))));
    }
}
