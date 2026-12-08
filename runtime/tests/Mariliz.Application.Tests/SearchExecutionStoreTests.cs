using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Onde o registro das buscas fica (pasta de dados, um arquivo por busca), quanto dele fica e a preferência de guardar ou não o texto da consulta.
public sealed class SearchExecutionStoreTests : IDisposable
{
    private const string ProjectId = "p-0123456789ab";
    private const string OtherProjectId = "p-ba9876543210";
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);
    private readonly TempProject _project = TempProject.Dotnet();

    public void Dispose() => _project.Dispose();

    private FileSearchExecutionStore Store => new(_project.DataDir);

    private string Folder(string projectId) => Path.Combine(_project.DataDir, "projects", projectId, "search-executions");

    private static SearchExecutionRecord Sample(string projectId, DateTimeOffset at) => new(SearchExecutionIds.New(at), at, projectId, SearchOrigins.IdeSearch,
        "claude-code", "calculo de frete", false, "0123456789abcdef", 16, 3, 5, ["dotnet"], "idx-0123456789ab", SearchOutcomes.Delivered, null, 12.5,
        new SearchExecutionStages(8, 4.5), 2, 1, 1,
        [
            new SearchExecutionResult(1, IndexedHitKind.File, true, "src/Frete.cs", 3, "Frete", false, 0),
            new SearchExecutionResult(2, IndexedHitKind.File, false, null, null, null, false, 0)
        ],
        new JsonObject { ["rounds"] = new JsonArray(new JsonObject { ["kind"] = "whole" }), ["results"] = new JsonArray() });

    private static string Json(SearchExecutionRecord record) => JsonSerializer.Serialize(record, IntegrationJson.Options);

    private void Fill(string projectId, int count)
    {
        for (var i = 0; i < count; i++) Store.Append(Sample(projectId, Start.AddSeconds(i)));
    }

    [Fact]
    public void Guarda_cada_busca_num_arquivo_e_lista_da_mais_nova_para_a_mais_antiga()
    {
        var old = Sample(ProjectId, Start);
        var recent = Sample(ProjectId, Start.AddMinutes(5));
        Store.Append(old);
        Store.Append(recent);
        Store.Append(Sample(OtherProjectId, Start));

        Assert.Equal([recent.Id, old.Id], Store.List(ProjectId).Select(record => record.Id));
        Assert.Equal([recent.Id], Store.List(ProjectId, limit: 1).Select(record => record.Id));
        // O que foi gravado volta inteiro, com o rastro: é com isso que a tela explica por que cada trecho apareceu.
        Assert.Equal(Json(old), Json(Store.Find(ProjectId, old.Id)!));
        Assert.Equal(2, Directory.GetFiles(Folder(ProjectId)).Length);
        Assert.Equal([ProjectId, OtherProjectId], Store.Projects());
    }

    // O id vira nome de arquivo e de pasta: nada que não tenha o formato exato chega ao disco.
    [Fact]
    public void Id_que_nao_e_de_busca_ou_de_projeto_e_recusado()
    {
        var record = Sample(ProjectId, Start);
        Store.Append(record);

        Assert.Null(Store.Find(ProjectId, "..\\" + record.Id));
        Assert.Null(Store.Find(ProjectId, "srch-qualquer"));
        Assert.False(Store.Delete(ProjectId, "../" + record.Id));
        Assert.Throws<InvalidOperationException>(() => Store.Append(record with { Id = "../fora" }));
        Assert.Throws<InvalidOperationException>(() => Store.Append(record with { ProjectId = "../fora" }));
        Assert.Throws<InvalidOperationException>(() => Store.List("../fora"));
        Assert.Throws<InvalidOperationException>(() => Store.ReadPreferences("../fora"));
        Assert.NotNull(Store.Find(ProjectId, record.Id));
    }

    [Fact]
    public void Arquivo_estragado_de_outro_projeto_ou_a_preferencia_nao_escondem_as_buscas()
    {
        var good = Sample(ProjectId, Start);
        Store.Append(good);
        Store.WritePreferences(ProjectId, new SearchExecutionPreferences(false));
        var broken = SearchExecutionIds.New(Start.AddMinutes(1));
        File.WriteAllText(Path.Combine(Folder(ProjectId), broken + ".json"), "{ isto não é json");
        var foreign = Sample(OtherProjectId, Start.AddMinutes(2));
        Store.Append(foreign);
        File.Copy(Path.Combine(Folder(OtherProjectId), foreign.Id + ".json"), Path.Combine(Folder(ProjectId), foreign.Id + ".json"));

        Assert.Equal([good.Id], Store.List(ProjectId).Select(record => record.Id));
        Assert.Null(Store.Find(ProjectId, broken));
        Assert.Null(Store.Find(ProjectId, foreign.Id));
        Assert.False(Store.ReadPreferences(ProjectId).KeepQueryText);
    }

    [Fact]
    public void Dentro_da_folga_nada_sai_e_passando_dela_ficam_as_mais_novas()
    {
        Fill(ProjectId, SearchExecutionRetention.Keep + SearchExecutionRetention.Slack);

        SearchExecutionRetention.PruneIfNeeded(Store, ProjectId);
        Assert.Equal(SearchExecutionRetention.Keep + SearchExecutionRetention.Slack, Store.ListIds(ProjectId).Count);

        Store.Append(Sample(ProjectId, Start.AddDays(1)));
        SearchExecutionRetention.PruneIfNeeded(Store, ProjectId);

        var kept = Store.List(ProjectId);
        Assert.Equal(SearchExecutionRetention.Keep, kept.Count);
        Assert.Equal(Start.AddDays(1), kept[0].ExecutedAt);
        Assert.Equal(Start.AddSeconds(SearchExecutionRetention.Slack + 1), kept[^1].ExecutedAt);
    }

    [Fact]
    public void Ao_subir_o_motor_cada_projeto_fica_no_limite_exato_e_a_preferencia_fica()
    {
        Fill(ProjectId, SearchExecutionRetention.Keep + 5);
        Fill(OtherProjectId, SearchExecutionRetention.Keep + 2);
        Store.WritePreferences(ProjectId, new SearchExecutionPreferences(false));
        // Pasta de projeto sem registro de busca não entra na conta.
        Directory.CreateDirectory(Path.Combine(_project.DataDir, "projects", "p-ffffffffffff"));

        var removed = SearchExecutionRetention.Apply(Store);

        Assert.Equal(7, removed);
        Assert.Equal(SearchExecutionRetention.Keep, Store.ListIds(ProjectId).Count);
        Assert.Equal(SearchExecutionRetention.Keep, Store.ListIds(OtherProjectId).Count);
        Assert.Equal(Start.AddSeconds(5), Store.List(ProjectId)[^1].ExecutedAt);
        Assert.False(Store.ReadPreferences(ProjectId).KeepQueryText);
        Assert.Equal(0, SearchExecutionRetention.Apply(Store));
    }

    [Fact]
    public void Sem_preferencia_gravada_o_texto_da_consulta_e_guardado_e_arquivo_estragado_volta_ao_padrao()
    {
        Assert.True(Store.ReadPreferences(ProjectId).KeepQueryText);

        Store.WritePreferences(ProjectId, new SearchExecutionPreferences(false));
        Assert.False(Store.ReadPreferences(ProjectId).KeepQueryText);

        File.WriteAllText(Path.Combine(Folder(ProjectId), "preferences.json"), "{ estragado");
        Assert.True(Store.ReadPreferences(ProjectId).KeepQueryText);
    }

    [Fact]
    public void O_id_da_busca_ordena_pelo_instante()
    {
        var first = SearchExecutionIds.New(Start);
        var second = SearchExecutionIds.New(Start.AddMilliseconds(1));

        Assert.True(SearchExecutionIds.IsValid(first));
        Assert.True(string.CompareOrdinal(first, second) < 0);
        Assert.StartsWith("srch-20261207T120000000Z-", first);
        Assert.False(SearchExecutionIds.IsValid(first + ".json"));
        Assert.False(SearchExecutionIds.IsValid(null));
    }
}
