using Mariliz.Application.Analysis;
using Mariliz.Application.Execution;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O adaptador de arquivo do relatório: um arquivo por revisão, gravação atômica, as últimas revisões, teto de bytes e versão do formato.
public sealed class FileArchitectureReportStoreTests : IDisposable
{
    private const string ProjectId = "p-aaaaaaaaaaaa";
    private readonly TempProject _project = new();

    public void Dispose() => _project.Dispose();

    private FileArchitectureReportStore Store() => new(_project.DataDir);

    private string Folder() => Path.Combine(_project.DataDir, "projects", ProjectId, "architecture");

    private ArchitectureReport Report()
    {
        _project.Write("Svc.Domain/Svc.Domain.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />");
        return ArchitectureAnalyzer.Analyze(ProjectId, new TestFilesFactory().Open(_project.Root), new DateTimeOffset(2026, 12, 21, 9, 0, 0, TimeSpan.Zero));
    }

    private StoredArchitectureReport Stored(int revision, ArchitectureReport? report = null) =>
        new(ArchitectureReportFormat.Version, revision, "abc123", report ?? Report());

    [Fact]
    public void Sem_arquivo_a_leitura_e_nula()
    {
        Assert.Null(Store().Read(ProjectId, 7));
    }

    [Fact]
    public void O_relatorio_gravado_volta_igual_e_fica_na_pasta_do_projeto_sem_sobra_temporaria()
    {
        var store = Store();
        var saved = Stored(7);

        store.Write(ProjectId, saved);
        var read = store.Read(ProjectId, 7);

        Assert.NotNull(read);
        Assert.Equal((saved.Version, saved.GraphRevision, saved.Fingerprint), (read.Version, read.GraphRevision, read.Fingerprint));
        Assert.Equal(saved.Report.Findings.Count, read.Report.Findings.Count);
        Assert.Equal(saved.Report.Provenance.Source, read.Report.Provenance.Source);
        Assert.Equal(saved.Report.Provenance.Limitations, read.Report.Provenance.Limitations);
        Assert.Equal(["report-7.json"], Directory.GetFiles(Folder()).Select(Path.GetFileName));
    }

    [Fact]
    public void Regravar_a_mesma_revisao_troca_o_arquivo()
    {
        var store = Store();
        store.Write(ProjectId, Stored(7));

        store.Write(ProjectId, Stored(7) with { Fingerprint = "outro" });

        Assert.Equal("outro", store.Read(ProjectId, 7)!.Fingerprint);
        Assert.Single(Directory.GetFiles(Folder()));
    }

    [Fact]
    public void So_as_ultimas_revisoes_ficam_no_disco_e_a_recem_gravada_nunca_e_apagada()
    {
        var store = Store();
        var report = Report();

        foreach (var revision in new[] { 2, 5, 3, 9, 4, 8 }) store.Write(ProjectId, Stored(revision, report));

        var left = Directory.GetFiles(Folder()).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(FileArchitectureReportStore.RetainedRevisions, left.Count);
        Assert.Contains("report-8.json", left);
        Assert.Contains("report-9.json", left);
        Assert.Contains("report-5.json", left);
    }

    [Fact]
    public void A_revisao_antiga_gravada_depois_nao_apaga_as_mais_novas()
    {
        var store = Store();
        var report = Report();
        foreach (var revision in new[] { 7, 8, 9 }) store.Write(ProjectId, Stored(revision, report));

        store.Write(ProjectId, Stored(1, report));

        var left = Directory.GetFiles(Folder()).Select(Path.GetFileName).Order().ToList();
        Assert.Equal(["report-1.json", "report-8.json", "report-9.json"], left);
    }

    [Fact]
    public void Relatorio_de_outra_versao_do_formato_e_ignorado_sem_mexer_no_arquivo()
    {
        var store = Store();
        store.Write(ProjectId, Stored(7) with { Version = ArchitectureReportFormat.Version + 1 });

        Assert.Null(store.Read(ProjectId, 7));
        Assert.Single(Directory.GetFiles(Folder()));
    }

    [Fact]
    public void Arquivo_ilegivel_vira_vazio_e_vai_para_a_quarentena()
    {
        var store = Store();
        store.Write(ProjectId, Stored(7));
        File.WriteAllText(Path.Combine(Folder(), "report-7.json"), "{ isto não é json");

        Assert.Null(store.Read(ProjectId, 7));
        Assert.Contains(Directory.GetFiles(Folder()), file => Path.GetFileName(file).StartsWith("report-7.json.corrupt-", StringComparison.Ordinal));
    }

    [Fact]
    public void Relatorio_acima_do_teto_de_bytes_nao_e_gravado()
    {
        var huge = Report() with { Findings = [new ArchitectureFinding("large-file", ArchitectureSeverities.Info, new string('x', FileArchitectureReportStore.MaxReportBytes), [])] };

        var error = Assert.Throws<InvalidOperationException>(() => Store().Write(ProjectId, Stored(7, huge)));

        Assert.Contains("teto", error.Message);
        Assert.False(Directory.Exists(Folder()));
    }

    [Fact]
    public void Projetos_diferentes_nao_se_misturam_e_id_fora_do_formato_e_recusado()
    {
        var store = Store();
        store.Write(ProjectId, Stored(7));

        Assert.Null(store.Read("p-bbbbbbbbbbbb", 7));
        Assert.Throws<EngineException>(() => store.Read("../fora", 7));
    }
}
