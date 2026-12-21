using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Engineering;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// O índice é um dublê em memória (FakeKnowledgeIndex) com a mesma regra do Python.
public class KnowledgeRefreshTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private sealed class Setup : IDisposable
    {
        public TempProject Project { get; } = new();
        public FakeKnowledgeIndex Index { get; }
        public string ProjectId { get; }
        public KnowledgeRefreshService Service { get; }
        public EngineSession Session { get; }

        public Setup()
        {
            Project.Write("README.md", "Guia do projeto: como calcular o frete do carrinho.");
            Project.Write("src/Frete.cs", "public class Frete { public decimal Calcular() => 10m; }");
            Index = new FakeKnowledgeIndex(Project.DataDir);

            var engine = LocalEngine.Create(Project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
            ProjectId = engine.Workspace.Authorize(Project.Root).Project!.ProjectId;
            var clock = new FakeClock { UtcNow = Now };
            var store = new FileKnowledgeRefreshStore(Project.DataDir);
            Service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), Index, Index, store, Project.DataDir, clock);
            var knowledge = new ProjectKnowledgeService(engine.Workspace, engine.Files, Index, Project.DataDir, clock, refreshes: store);
            var profiles = new TechnologyProfileService(engine.Configure, null!, engine.Workspace, null!, new FakeClock());
            Session = new EngineSession("test", profiles: profiles, knowledge: knowledge, knowledgeRefresh: Service);
        }

        public KnowledgeRefresh Refresh() => Service.RefreshAsync(ProjectId, CancellationToken.None).GetAwaiter().GetResult();

        public JsonObject Call(string method, string? projectId = null) =>
            Session.Handle(new JsonObject
            {
                ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method,
                ["params"] = new JsonObject { ["projectId"] = projectId ?? ProjectId }
            }.ToJsonString()).Response;

        public string IndexFile => Path.Combine(Project.DataDir, "projects", ProjectId, "knowledge", "index.sqlite");

        public void Dispose() => Project.Dispose();
    }

    [Fact]
    public void Projeto_que_nunca_rodou_fluxo_ganha_indice_e_a_visao_mostra_a_ultima_atualizacao()
    {
        using var s = new Setup();

        var result = s.Call("engineering.knowledge.refresh")["result"]!;

        Assert.Equal("updated", result["outcome"]!.GetValue<string>());
        Assert.Equal(0, result["pending"]!.GetValue<int>());
        Assert.Equal(s.Index.Documents.Count, result["updated"]!.GetValue<int>());
        Assert.Equal(s.Index.Documents.Count, result["documents"]!.GetValue<int>());
        Assert.Contains("README.md", s.Index.Documents.Keys);
        Assert.Contains("src/Frete.cs", s.Index.Documents.Keys);
        var request = Assert.Single(s.Index.Requests);
        Assert.Equal("ai.knowledge.sync.v1", request["schema"]!.GetValue<string>());
        Assert.Equal(s.Project.DataDir, request["knowledgeRoot"]!.GetValue<string>());
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("intelligence", "ai.knowledge.sync.v1.schema.json"), request), "O pedido saiu do contrato.");

        var last = s.Call("engineering.knowledge")["result"]!["lastRefresh"]!;
        Assert.Equal("updated", last["outcome"]!.GetValue<string>());
        Assert.Equal(Now, last["refreshedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal(s.Index.Documents.Count, last["sources"]!.GetValue<int>());
    }

    [Fact]
    public void Sem_mudanca_o_indice_nao_e_aberto_de_novo()
    {
        using var s = new Setup();
        s.Refresh();

        var again = s.Refresh();

        Assert.Equal("upToDate", again.Outcome);
        Assert.Equal((0, 0, 0), (again.Updated, again.Removed, again.Pending));
        Assert.Equal(s.Index.Documents.Count, again.Documents);
        Assert.Single(s.Index.Requests);
        Assert.Equal(0, s.Index.ManifestCalls);
    }

    [Fact]
    public void Arquivo_mudado_e_arquivo_apagado_entram_na_proxima_atualizacao()
    {
        using var s = new Setup();
        s.Refresh();
        var before = s.Index.Documents["README.md"];

        s.Project.Write("README.md", "Guia do projeto: o frete agora depende do peso.");
        File.Delete(Path.Combine(s.Project.Root, "src", "Frete.cs"));
        var result = s.Refresh();

        Assert.Equal("updated", result.Outcome);
        Assert.Equal((1, 1, 0), (result.Updated, result.Removed, result.Pending));
        Assert.NotEqual(before, s.Index.Documents["README.md"]);
        Assert.DoesNotContain("src/Frete.cs", s.Index.Documents.Keys);
    }

    [Fact]
    public void Indice_apagado_do_disco_e_refeito_mesmo_sem_mudanca_no_projeto()
    {
        using var s = new Setup();
        s.Refresh();

        File.Delete(s.IndexFile);
        s.Index.Documents.Clear();
        var result = s.Refresh();

        Assert.Equal("updated", result.Outcome);
        Assert.Equal(2, s.Index.Requests.Count);
        Assert.Contains("README.md", s.Index.Documents.Keys);
    }

    [Fact]
    public void Projeto_que_nao_cabe_em_uma_rodada_converge_em_varias()
    {
        using var s = new Setup();
        // 70 arquivos de uns 27 mil caracteres passam do 1,5 milhão que uma rodada leva.
        for (var i = 0; i < 70; i++)
            s.Project.Write($"docs/guia-{i:00}.md", string.Concat(Enumerable.Repeat($"Linha de texto comum do guia {i}, sem nada de especial.\n", 480)));

        var result = s.Refresh();

        Assert.Equal("updated", result.Outcome);
        Assert.Equal(0, result.Pending);
        Assert.True(s.Index.Requests.Count >= 2, $"Rodadas: {s.Index.Requests.Count}");
        Assert.Equal(s.Index.Requests.Count - 1, s.Index.ManifestCalls);
        Assert.Equal(70, s.Index.Documents.Keys.Count(path => path.StartsWith("docs/guia-", StringComparison.Ordinal)));
        Assert.Equal("upToDate", s.Refresh().Outcome);
    }

    [Fact]
    public void Fonte_que_o_indice_recusa_deixa_a_atualizacao_parcial_e_o_atalho_nao_vale()
    {
        using var s = new Setup();
        s.Index.Refused.Add("README.md");

        var result = s.Refresh();

        Assert.Equal("partial", result.Outcome);
        Assert.Equal(1, result.Pending);
        // A segunda rodada não gravou nada: insistir até o teto de rodadas não mudaria o resultado.
        Assert.Equal(2, s.Index.Requests.Count);

        s.Index.Refused.Clear();
        var retried = s.Refresh();

        Assert.Equal("updated", retried.Outcome);
        Assert.Equal(0, retried.Pending);
        Assert.Contains("README.md", s.Index.Documents.Keys);
    }

    [Fact]
    public void Projeto_que_nao_esta_aberto_e_recusado_sem_tocar_no_indice()
    {
        using var s = new Setup();

        var response = s.Call("engineering.knowledge.refresh", "p-ffffffffffff");

        Assert.NotNull(response["error"]);
        Assert.Empty(s.Index.Requests);
    }

    // A mesma resposta que a tela e o resumo do Boot leem.
    [Fact]
    public void A_resposta_do_protocolo_segue_a_fixture_do_contrato()
    {
        using var s = new Setup();

        var result = s.Call(ProtocolMethods.EngineeringKnowledgeRefresh)["result"]!;

        var text = result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).Replace(s.ProjectId, "p-000000000001").ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", "knowledge-refresh.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            File.WriteAllText(path, text + "\n");
            return;
        }
        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "knowledge.refresh: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    [Fact]
    public void O_indice_antigo_da_investigacao_e_apagado_e_a_falta_dele_nao_e_erro()
    {
        using var project = new TempProject();
        var old = Path.Combine(project.DataDir, "investigation-index", "projects", "p-aaaaaaaaaaaa", "knowledge");
        Directory.CreateDirectory(old);
        File.WriteAllText(Path.Combine(old, "index.sqlite"), "");
        var kept = Path.Combine(project.DataDir, "projects", "p-aaaaaaaaaaaa", "knowledge");
        Directory.CreateDirectory(kept);
        File.WriteAllText(Path.Combine(kept, "index.sqlite"), "");

        LegacyData.RemoveInvestigationIndex(project.DataDir);
        LegacyData.RemoveInvestigationIndex(project.DataDir);

        Assert.False(Directory.Exists(Path.Combine(project.DataDir, "investigation-index")));
        Assert.True(File.Exists(Path.Combine(kept, "index.sqlite")));
    }

    // De ponta a ponta com o Python do aplicativo: o que a atualização grava é o que a busca lê, sem fluxo nenhum no meio.
    [Fact]
    public async Task Atualizacao_de_verdade_monta_o_indice_e_a_busca_acha_o_que_mudou_depois()
    {
        using var project = new TempProject();
        project.Write("README.md", "# Loja\n\nGuia do projeto: como calcular o frete do carrinho.\n");
        var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        var projectId = engine.Workspace.Authorize(project.Root).Project!.ProjectId;
        var runtime = new LoopbackAiRuntime();
        var service = new KnowledgeRefreshService(engine.Workspace, new KnowledgeFeed(engine.Files), runtime, runtime,
            new FileKnowledgeRefreshStore(project.DataDir), project.DataDir, new FakeClock { UtcNow = Now });
        async Task<List<string>> SearchAsync(string query)
        {
            var reply = await runtime.SearchKnowledgeAsync(new JsonObject
            {
                ["schema"] = "ai.knowledge.search.v1", ["projectId"] = projectId, ["query"] = query, ["knowledgeRoot"] = project.DataDir, ["limit"] = 5
            }, CancellationToken.None);
            return reply["hits"]!.AsArray().Select(hit => hit!["filePath"]!.GetValue<string>()).ToList();
        }

        try
        {
            var first = await service.RefreshAsync(projectId, CancellationToken.None);

            Assert.Equal("updated", first.Outcome);
            Assert.Equal(0, first.Pending);
            Assert.True(first.Valid);
            Assert.Equal(first.Sources, first.Documents);
            Assert.Contains("README.md", await SearchAsync("frete do carrinho"));
            Assert.Equal("upToDate", (await service.RefreshAsync(projectId, CancellationToken.None)).Outcome);

            project.Write("docs/devolucao.md", "# Devolução\n\nO prazo de devolução é de sete dias corridos.\n");
            var second = await service.RefreshAsync(projectId, CancellationToken.None);

            Assert.Equal("updated", second.Outcome);
            Assert.True(second.Updated >= 1);
            Assert.Contains("docs/devolucao.md", await SearchAsync("prazo de devolução"));
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    [Fact]
    public void O_formato_do_indice_no_motor_e_o_do_python()
    {
        var source = File.ReadAllText(Path.Combine(ContractFiles.Root, "intelligence", "knowledge", "store.py"));

        var declared = int.Parse(Regex.Match(source, @"^SCHEMA_VERSION = (\d+)$", RegexOptions.Multiline).Groups[1].Value);

        Assert.Equal(KnowledgeRefreshService.IndexSchema, declared);
    }

    [Fact]
    public void O_resumo_dos_extratores_no_motor_e_o_do_python()
    {
        var source = File.ReadAllText(Path.Combine(ContractFiles.Root, "intelligence", "knowledge", "extract", "__init__.py"));

        var declared = Regex.Match(source, "^REVISION = \"([0-9a-f]{12})\"$", RegexOptions.Multiline).Groups[1].Value;

        Assert.Equal(KnowledgeRefreshService.ExtractorRevision, declared);
    }
}
