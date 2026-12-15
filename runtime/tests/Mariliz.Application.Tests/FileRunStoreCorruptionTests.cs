using Mariliz.Application.Execution;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class FileRunStoreCorruptionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mariliz-runstore-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private string RunDir => Path.Combine(_root, "projects", "proj-1", "runs", "run-1");

    private string Corrupt(string fileName)
    {
        Directory.CreateDirectory(RunDir);
        var path = Path.Combine(RunDir, fileName);
        File.WriteAllText(path, "{ truncado");
        return path;
    }

    [Fact]
    public void Ligacoes_ilegiveis_vao_para_a_quarentena_e_nao_somem_na_proxima_gravacao()
    {
        var path = Corrupt("links.json");
        var store = new FileRunStore(_root);

        Assert.Empty(store.LoadLinks("proj-1", "run-1"));

        Assert.False(File.Exists(path));
        var preserved = Assert.Single(Directory.GetFiles(RunDir, "links.json.corrupt-*"));
        Assert.Equal("{ truncado", File.ReadAllText(preserved));
    }

    [Fact]
    public void Diario_ilegivel_vai_para_a_quarentena()
    {
        var path = Corrupt("journal.json");
        var store = new FileRunStore(_root);

        Assert.Null(store.LoadJournal("proj-1", "run-1"));

        Assert.False(File.Exists(path));
        Assert.Single(Directory.GetFiles(RunDir, "journal.json.corrupt-*"));
    }

    [Fact]
    public void Arquivo_ausente_continua_sendo_vazio_sem_criar_quarentena()
    {
        var store = new FileRunStore(_root);

        Assert.Empty(store.LoadLinks("proj-1", "run-1"));
        Assert.Null(store.LoadJournal("proj-1", "run-1"));
        Assert.False(Directory.Exists(RunDir));
    }
}
