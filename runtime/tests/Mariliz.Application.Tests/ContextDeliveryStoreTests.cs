using Mariliz.Application.Context;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// PB-5: onde o registro das entregas de contexto fica (pasta de dados, um arquivo por entrega) e quanto dele fica.
public sealed class ContextDeliveryStoreTests : IDisposable
{
    private const string ProjectId = "p-0123456789ab";
    private const string OtherProjectId = "p-ba9876543210";
    private static readonly DateTimeOffset Start = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();

    public void Dispose() => _project.Dispose();

    private FileContextDeliveryStore Store => new(_project.DataDir);

    private string Folder(string projectId) => Path.Combine(_project.DataDir, "projects", projectId, "context-deliveries");

    private static ContextDeliveryRecord Sample(string projectId, DateTimeOffset at) => new(ContextDeliveryIds.New(at), at, projectId, ContextIntents.Development,
        new ContextFocusInfo(ContextFocusKinds.File, "src/Orders/OrderService.cs"), new ContextDestination(ContextChannels.McpTool, "claude-code"), ContextConsumer.Ide,
        "ctx-0123456789abcdef", "idx-0123456789ab", 6000, 420, "Estimativa.", at.AddSeconds(-5), true, "0123456789abcdef",
        [new ContextDeliverySource("identity", "spock", projectId, "fedcba9876543210", ContextClassifications.Declared, ContextFreshness.Fresh, at.AddHours(-1))], 2);

    private void Fill(string projectId, int count)
    {
        for (var i = 0; i < count; i++) Store.Append(Sample(projectId, Start.AddSeconds(i)));
    }

    [Fact]
    public void Guarda_cada_entrega_num_arquivo_e_lista_da_mais_nova_para_a_mais_antiga()
    {
        var old = Sample(ProjectId, Start);
        var recent = Sample(ProjectId, Start.AddMinutes(5));
        Store.Append(old);
        Store.Append(recent);
        Store.Append(Sample(OtherProjectId, Start));

        var listed = Store.List(ProjectId);

        Assert.Equal([recent.Id, old.Id], listed.Select(record => record.Id));
        Assert.Equal([recent.Id], Store.List(ProjectId, limit: 1).Select(record => record.Id));
        // O que foi gravado volta inteiro: é com isso que se responde "quais fontes entraram neste pacote".
        var read = Store.Find(ProjectId, old.Id)!;
        Assert.Equal(old with { Sources = [] }, read with { Sources = [] });
        Assert.Equal(old.Sources, read.Sources);
        Assert.Equal(2, Directory.GetFiles(Folder(ProjectId)).Length);
        Assert.Equal([ProjectId, OtherProjectId], Store.Projects());
    }

    // O id vira nome de arquivo e de pasta: nada que não tenha o formato exato chega ao disco.
    [Fact]
    public void Id_que_nao_e_de_entrega_ou_de_projeto_e_recusado()
    {
        var record = Sample(ProjectId, Start);
        Store.Append(record);

        Assert.Null(Store.Find(ProjectId, "..\\" + record.Id));
        Assert.Null(Store.Find(ProjectId, "ctxd-qualquer"));
        Assert.False(Store.Delete(ProjectId, "../" + record.Id));
        Assert.Throws<InvalidOperationException>(() => Store.Append(record with { Id = "../fora" }));
        Assert.Throws<InvalidOperationException>(() => Store.Append(record with { ProjectId = "../fora" }));
        Assert.Throws<InvalidOperationException>(() => Store.List("../fora"));
        Assert.NotNull(Store.Find(ProjectId, record.Id));
    }

    [Fact]
    public void Arquivo_estragado_ou_de_outro_projeto_nao_esconde_os_outros()
    {
        var good = Sample(ProjectId, Start);
        Store.Append(good);
        var broken = ContextDeliveryIds.New(Start.AddMinutes(1));
        File.WriteAllText(Path.Combine(Folder(ProjectId), broken + ".json"), "{ isto não é json");
        var foreign = Sample(OtherProjectId, Start.AddMinutes(2));
        File.WriteAllText(Path.Combine(Folder(ProjectId), foreign.Id + ".json"), File.ReadAllText(WriteElsewhere(foreign)));
        File.WriteAllText(Path.Combine(Folder(ProjectId), "anotacao.json"), "{}");

        Assert.Equal([good.Id], Store.List(ProjectId).Select(record => record.Id));
        Assert.Null(Store.Find(ProjectId, broken));
        Assert.Null(Store.Find(ProjectId, foreign.Id));
    }

    private string WriteElsewhere(ContextDeliveryRecord record)
    {
        Store.Append(record);
        return Path.Combine(Folder(record.ProjectId), record.Id + ".json");
    }

    [Fact]
    public void Dentro_da_folga_nada_sai_e_passando_dela_ficam_as_mais_novas()
    {
        Fill(ProjectId, ContextDeliveryRetention.Keep + ContextDeliveryRetention.Slack);

        ContextDeliveryRetention.PruneIfNeeded(Store, ProjectId);
        Assert.Equal(ContextDeliveryRetention.Keep + ContextDeliveryRetention.Slack, Store.ListIds(ProjectId).Count);

        Store.Append(Sample(ProjectId, Start.AddDays(1)));
        ContextDeliveryRetention.PruneIfNeeded(Store, ProjectId);

        var kept = Store.List(ProjectId);
        Assert.Equal(ContextDeliveryRetention.Keep, kept.Count);
        Assert.Equal(Start.AddDays(1), kept[0].DeliveredAt);
        Assert.Equal(Start.AddSeconds(ContextDeliveryRetention.Slack + 1), kept[^1].DeliveredAt);
    }

    [Fact]
    public void Ao_subir_o_motor_cada_projeto_fica_no_limite_exato()
    {
        Fill(ProjectId, ContextDeliveryRetention.Keep + 5);
        Fill(OtherProjectId, ContextDeliveryRetention.Keep + 2);
        // Pasta de projeto sem registro de entrega não entra na conta.
        Directory.CreateDirectory(Path.Combine(_project.DataDir, "projects", "p-ffffffffffff"));

        var removed = ContextDeliveryRetention.Apply(Store);

        Assert.Equal(7, removed);
        Assert.Equal(ContextDeliveryRetention.Keep, Store.ListIds(ProjectId).Count);
        Assert.Equal(ContextDeliveryRetention.Keep, Store.ListIds(OtherProjectId).Count);
        Assert.Equal(Start.AddSeconds(5), Store.List(ProjectId)[^1].DeliveredAt);
        Assert.Equal(0, ContextDeliveryRetention.Apply(Store));
    }

    [Fact]
    public void O_id_da_entrega_ordena_pelo_instante()
    {
        var first = ContextDeliveryIds.New(Start);
        var second = ContextDeliveryIds.New(Start.AddMilliseconds(1));

        Assert.True(ContextDeliveryIds.IsValid(first));
        Assert.True(string.CompareOrdinal(first, second) < 0);
        Assert.StartsWith("ctxd-20261204T120000000Z-", first);
        Assert.False(ContextDeliveryIds.IsValid(first + ".json"));
        Assert.False(ContextDeliveryIds.IsValid(null));
    }
}
