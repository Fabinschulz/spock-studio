using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Core.Discovery;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

public class SharedKnowledgeTests : IDisposable
{
    private static readonly KnowledgeOrigin Person = new("person", null, null);

    private readonly IntegrationHarness _harness = new();
    private readonly FileKnowledgeStore _registry;
    private readonly FileSharedKnowledgeStore _shared;
    private readonly FakeProfiles _profiles = new();
    private readonly KnowledgeRegistryService _knowledge;
    private readonly SharedKnowledgeService _service;
    private readonly SharedKnowledgeMemory _memory;

    public SharedKnowledgeTests()
    {
        var files = new LocalProjectFilesFactory();
        _registry = new FileKnowledgeStore(_harness.DataDir);
        _shared = new FileSharedKnowledgeStore(_harness.DataDir);
        _knowledge = new KnowledgeRegistryService(_harness.Workspace, _registry, files, _harness.Audit, _harness.Clock);
        _service = new SharedKnowledgeService(_harness.Workspace, _shared, _registry, _profiles, new ProjectIdentityReader(_harness.Workspace, files), _harness.Audit, _harness.Clock);
        _memory = new SharedKnowledgeMemory(_harness.Workspace, Access);
        _harness.Project.Write("src/Frete.cs", "public class Frete { }");
        _harness.Project.Write("package.json", "{\"name\":\"acme-orders\"}");
        _profiles.Set(SourceId, "dotnet", "react");
        _profiles.Set(ConsumerId, "dotnet");
    }

    public void Dispose() => _harness.Dispose();

    private string SourceId => _harness.ProjectId;
    private string ConsumerId => _harness.OtherProjectId;
    private SharedKnowledgeAccess Access => new(_shared, _profiles, _harness.Audit);

    private static string Code(Exception ex) => ((Mariliz.Application.Execution.EngineException)ex).Code;

    private KnowledgeEntry Approved(string kind = KnowledgeKinds.Pattern, string text = "Pedidos entram numa fila antes de calcular o frete.")
    {
        var candidate = _knowledge.Propose(SourceId, kind, "Fila de pedidos", text, ["src/Frete.cs"], Person);
        return _knowledge.Approve(SourceId, candidate.Id, null, null, null);
    }

    private static SharedDraft Draft(string whatIs = "Uma fila que absorve picos antes do processamento.", string problem = "O processamento sofre quando a chegada é irregular.",
        params string[] technologies) =>
        new("Fila para absorver picos", whatIs, problem, "Quando a chegada de trabalho é irregular.", "Quando cada pedido precisa de resposta imediata.",
            technologies.Length == 0 ? ["dotnet"] : technologies);

    private SharedKnowledgeEntry Promote(SharedDraft? draft = null, string? entryId = null) =>
        _service.Promote(SourceId, entryId ?? Approved().Id, draft ?? Draft());

    [Fact]
    public void A_conferencia_barra_segredo_nome_do_projeto_arquivo_e_bloco_de_codigo_e_mostra_todos_os_achados()
    {
        var source = Approved();
        var code = string.Join("\n", Enumerable.Range(1, 7).Select(i => $"linha{i}();"));
        var draft = Draft(
            whatIs: "Chave AKIAABCDEFGHIJKLMNOP no Acme Orders, veja Frete.cs.",
            problem: $"```\n{code}\n```");

        var findings = _service.Check(SourceId, source.Id, draft);

        Assert.Contains(findings, item => item is { Code: "secret", Field: "whatIs" });
        Assert.Contains(findings, item => item is { Code: "project-name", Field: "whatIs", Match: "acme-orders" });
        Assert.Contains(findings, item => item is { Code: "anchor", Match: "Frete.cs" });
        Assert.Contains(findings, item => item is { Code: "code-block", Field: "problem" });
        // O segredo nunca é repetido na resposta.
        Assert.DoesNotContain(findings, item => item.Message.Contains("AKIA") || item.Match?.Contains("AKIA") == true);
        Assert.Empty(_shared.List());
    }

    [Fact]
    public void A_conferencia_exige_campos_e_stack_declarada_que_o_projeto_de_origem_usa()
    {
        var source = Approved();

        var empty = _service.Check(SourceId, source.Id, Draft() with { WhenToUse = " ", Technologies = [] });
        var foreign = _service.Check(SourceId, source.Id, Draft(technologies: ["python", "tecnologia-inexistente"]));

        Assert.Contains(empty, item => item is { Code: "empty", Field: "whenToUse" });
        Assert.Contains(empty, item => item is { Code: "stack", Field: "technologies" });
        Assert.Contains(foreign, item => item is { Code: "stack", Match: "python" });
        Assert.Contains(foreign, item => item is { Code: "stack", Match: "tecnologia-inexistente" });
    }

    [Fact]
    public void Texto_geral_sem_nada_do_projeto_passa_na_conferencia_e_um_bloco_curto_de_codigo_e_aceito()
    {
        var source = Approved();

        var findings = _service.Check(SourceId, source.Id, Draft(whatIs: "Uma fila de mensagens, como `queue.Enqueue(item)`, para absorver picos."));

        Assert.Empty(findings);
    }

    [Fact]
    public void So_o_conhecimento_aprovado_e_valido_e_que_nao_e_regra_de_negocio_pode_ser_promovido()
    {
        var candidate = _knowledge.Propose(SourceId, KnowledgeKinds.Pattern, "Fila", "Pedidos entram numa fila.", ["src/Frete.cs"], Person);
        var rule = Approved(KnowledgeKinds.BusinessRule, "O frete arredonda para cima.");
        var rejected = _knowledge.Propose(SourceId, KnowledgeKinds.Convention, "Nomes", "Serviços terminam em Service.", ["src/Frete.cs"], Person);
        _knowledge.Reject(SourceId, rejected.Id, null);

        Assert.Equal("SHARED_SOURCE", Code(Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, candidate.Id, Draft()))));
        Assert.Equal("SHARED_SOURCE", Code(Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, rule.Id, Draft()))));
        Assert.Equal("SHARED_SOURCE", Code(Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, rejected.Id, Draft()))));
        Assert.Equal("KNOWLEDGE_NOT_FOUND", Code(Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, "kn-000000000000", Draft()))));
        Assert.Empty(_shared.List());
    }

    [Fact]
    public void Promover_guarda_de_onde_veio_marca_a_origem_como_compartilhavel_e_audita_sem_o_texto()
    {
        var source = Approved();

        var entry = _service.Promote(SourceId, source.Id, Draft());

        Assert.Equal(SharedStates.Active, entry.State);
        Assert.Equal(SourceId, entry.SourceProjectId);
        Assert.Equal(source.Id, entry.SourceEntryId);
        Assert.True(_registry.Get(SourceId, source.Id)!.Shareable);
        Assert.Contains(_harness.Audit.Entries, audit => audit.Action == "knowledge.shared_promoted" && !audit.Detail.Contains("fila", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("SHARED_ALREADY", Code(Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, source.Id, Draft()))));
    }

    [Fact]
    public void A_conferencia_roda_de_novo_na_promocao_e_nada_e_gravado_quando_ela_barra()
    {
        var source = Approved();

        var error = Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, source.Id, Draft(whatIs: "Como no Acme Orders.")));

        Assert.Equal("SHARED_CHECK", Code(error));
        Assert.Empty(_shared.List());
        Assert.False(_registry.Get(SourceId, source.Id)!.Shareable);
    }

    [Fact]
    public void Dois_conhecimentos_com_o_mesmo_texto_nao_convivem_na_biblioteca()
    {
        Promote();
        var other = Approved(KnowledgeKinds.Convention, "Serviços terminam em Service.");

        var error = Assert.ThrowsAny<Exception>(() => _service.Promote(SourceId, other.Id, Draft()));

        Assert.Equal("SHARED_DUPLICATE", Code(error));
    }

    [Fact]
    public void O_consumo_nasce_fechado_e_o_projeto_nao_recebe_nada_da_biblioteca_sem_ligar()
    {
        Promote();

        Assert.False(_service.Consumption(ConsumerId).Enabled);
        Assert.Empty(_memory.Documents(ConsumerId));
    }

    [Fact]
    public void Ligado_o_consumo_o_documento_entra_so_no_projeto_da_mesma_stack_e_sem_dizer_de_onde_veio()
    {
        var entry = Promote();
        _service.SetConsumption(ConsumerId, true);

        var document = Assert.Single(_memory.Documents(ConsumerId));

        Assert.Equal($"@shared/{entry.Id}.md", document.Path);
        Assert.StartsWith("---\ntechnologies: dotnet\n---\n", document.Text);
        Assert.Contains("Uma fila que absorve picos", document.Text);
        Assert.Contains("nunca convenção deste projeto", document.Text);
        Assert.DoesNotContain("acme", document.Text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_harness.Workspace.DisplayNameOf(SourceId), document.Text);
        Assert.Contains(_harness.Audit.Entries, audit => audit.Action == "knowledge.shared_consumption" && audit.Detail.Contains("true"));
        Assert.Equal(1, _service.Consumption(ConsumerId).Available);
    }

    [Fact]
    public void Projeto_de_outra_stack_projeto_sem_perfil_e_o_proprio_projeto_de_origem_nao_recebem()
    {
        Promote();
        _service.SetConsumption(ConsumerId, true);
        _service.SetConsumption(SourceId, true);

        _profiles.Set(ConsumerId, "python");
        Assert.Empty(_memory.Documents(ConsumerId));

        _profiles.Set(ConsumerId);
        Assert.Empty(_memory.Documents(ConsumerId));

        _profiles.Set(ConsumerId, "dotnet");
        Assert.Single(_memory.Documents(ConsumerId));
        // O projeto de onde saiu já tem o conhecimento dele no registro; repetir como "de outro projeto" seria ruído.
        Assert.Empty(_memory.Documents(SourceId));
    }

    [Fact]
    public void Um_projeto_nunca_ve_o_conhecimento_aprovado_de_outro_que_nao_foi_promovido()
    {
        Approved();
        _service.SetConsumption(ConsumerId, true);

        var consumerFeed = new KnowledgeFeed(new LocalProjectFilesFactory(), registry: new ApprovedKnowledgeMemory(_harness.Workspace, _registry, new LocalProjectFilesFactory()), shared: _memory);
        var paths = consumerFeed.Select(ConsumerId, _harness.OtherProject.Root, new Dictionary<string, string>()).Select(source => source.Path).ToList();

        Assert.DoesNotContain(paths, path => path.StartsWith("@knowledge/") || path.StartsWith("@shared/"));
    }

    [Fact]
    public void A_lista_de_fontes_do_indice_traz_o_compartilhado_so_do_projeto_que_ligou_e_o_projeto_nao_forja_o_prefixo()
    {
        var entry = Promote();
        var feed = new KnowledgeFeed(new LocalProjectFilesFactory(), shared: _memory);

        Assert.DoesNotContain(feed.Select(ConsumerId, _harness.OtherProject.Root, new Dictionary<string, string>()), source => source.Path.StartsWith("@shared/"));
        _service.SetConsumption(ConsumerId, true);
        Assert.Contains(feed.Select(ConsumerId, _harness.OtherProject.Root, new Dictionary<string, string>()), source => source.Path == $"@shared/{entry.Id}.md");
        Assert.True(KnowledgeSources.EngineDocument("@shared/sk-aaaaaaaaaaaa.md"));
    }

    [Fact]
    public void Despromover_tira_o_documento_de_todos_desmarca_a_origem_e_nada_e_apagado()
    {
        var source = Approved();
        var entry = _service.Promote(SourceId, source.Id, Draft());
        _service.SetConsumption(ConsumerId, true);

        var demoted = _service.Demote(entry.Id, "ficou específico demais");

        Assert.Equal(SharedStates.Demoted, demoted.State);
        Assert.Equal("ficou específico demais", demoted.Note);
        Assert.Empty(_memory.Documents(ConsumerId));
        Assert.False(_registry.Get(SourceId, source.Id)!.Shareable);
        Assert.NotNull(_shared.Get(entry.Id));
        Assert.Contains(_harness.Audit.Entries, audit => audit.Action == "knowledge.shared_demoted");
        Assert.Equal("SHARED_STATE", Code(Assert.ThrowsAny<Exception>(() => _service.Demote(entry.Id, null))));
        // Depois de despromovido o mesmo conhecimento pode ser promovido de novo, com outro texto.
        Assert.Equal(SharedStates.Active, _service.Promote(SourceId, source.Id, Draft(whatIs: "Uma fila que segura os picos de chegada.")).State);
    }

    private sealed class FakeSearch(params JsonObject[] hits) : IKnowledgeSearchRuntime
    {
        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct) => Task.FromResult(new JsonObject
        {
            ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = true,
            ["hits"] = new JsonArray(hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray())
        });
    }

    private static JsonObject Hit(string path, string hash, string body) =>
        new() { ["filePath"] = path, ["hash"] = hash, ["body"] = body, ["heading"] = "", ["startLine"] = 1 };

    private Task<IndexSearchResult> SearchAsync(MemoryDocumentInfo document) =>
        new ProjectIndexSearch(new LocalProjectFilesFactory(), new FileDecisionStore(_harness.DataDir), new FakeSearch(Hit(document.Path, document.Hash, "fila")),
                _harness.DataDir, _registry, Access)
            .SearchAsync(_harness.Workspace, ConsumerId, "fila", 5, ["dotnet"], CancellationToken.None);

    private sealed record MemoryDocumentInfo(string Path, string Hash);

    private MemoryDocumentInfo Indexed()
    {
        var document = Assert.Single(_memory.Documents(ConsumerId));
        return new MemoryDocumentInfo(document.Path, document.Hash);
    }

    [Fact]
    public async Task A_busca_entrega_o_compartilhado_como_referencia_audita_a_leitura_e_segura_o_que_foi_despromovido_ou_desligado()
    {
        var entry = Promote();
        _service.SetConsumption(ConsumerId, true);
        var document = Indexed();

        var found = await SearchAsync(document);

        var hit = Assert.Single(found.Delivered);
        Assert.Equal(IndexedHitKind.Shared, hit.Kind);
        Assert.False(hit.Stale);
        var read = Assert.Single(_harness.Audit.Entries, audit => audit.Action == "knowledge.shared_read");
        Assert.Contains(entry.Id, read.Detail);
        Assert.Contains(ConsumerId, read.Detail);
        // A trilha não diz de que projeto o conhecimento saiu.
        Assert.DoesNotContain(SourceId, read.Detail);

        // O índice ainda tem o texto antigo; a busca confere contra o que vale hoje.
        _service.SetConsumption(ConsumerId, false);
        var off = await SearchAsync(document);
        Assert.Empty(off.Delivered);
        Assert.Equal(1, off.Withheld);

        _service.SetConsumption(ConsumerId, true);
        _service.Demote(entry.Id, null);
        var demoted = await SearchAsync(document);
        Assert.Empty(demoted.Delivered);
        Assert.Equal(1, demoted.Withheld);
        Assert.Single(_harness.Audit.Entries, audit => audit.Action == "knowledge.shared_read");
    }

    [Fact]
    public async Task A_busca_da_medicao_do_gabarito_ve_o_compartilhado_na_lista_e_nao_registra_leitura()
    {
        Promote();
        _service.SetConsumption(ConsumerId, true);
        var document = Indexed();
        var search = new ProjectIndexSearch(new LocalProjectFilesFactory(), new FileDecisionStore(_harness.DataDir),
            new FakeSearch(Hit(document.Path, document.Hash, "fila")), _harness.DataDir, _registry, Access);

        var found = await search.ProbeAsync(_harness.Workspace, ConsumerId, "fila", 5, ["dotnet"], CancellationToken.None);

        // O documento ocupa posição na lista da medição, mas o corpo dele não chega a ninguém: não é leitura.
        Assert.Equal(IndexedHitKind.Shared, Assert.Single(found.Delivered).Kind);
        Assert.DoesNotContain(_harness.Audit.Entries, audit => audit.Action == "knowledge.shared_read");
    }

    [Fact]
    public async Task Um_conhecimento_do_compartilhado_forjado_no_indice_de_um_projeto_sem_consumo_nao_chega_a_ninguem()
    {
        var forged = new MemoryDocumentInfo("@shared/sk-ffffffffffff.md", "hash");

        var found = await SearchAsync(forged);

        Assert.Empty(found.Delivered);
        Assert.Equal(1, found.Withheld);
    }

    [Fact]
    public void O_protocolo_expoe_o_ciclo_e_so_a_tela_da_pessoa_enxerga_o_projeto_de_origem()
    {
        var source = Approved();
        var session = new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub, sharedKnowledge: _service);
        JsonObject Call(string method, JsonObject parameters) =>
            session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;
        JsonObject Params(JsonObject overrides)
        {
            var values = new JsonObject
            {
                ["projectId"] = SourceId,
                ["entryId"] = source.Id,
                ["title"] = "Fila para absorver picos",
                ["whatIs"] = "Uma fila que absorve picos.",
                ["problem"] = "Chegada irregular.",
                ["whenToUse"] = "Quando a chegada varia.",
                ["whenToAvoid"] = "Quando a resposta é imediata.",
                ["technologies"] = new JsonArray("dotnet")
            };
            foreach (var (key, value) in overrides.ToList())
            {
                overrides.Remove(key);
                values[key] = value;
            }

            return values;
        }

        var checkedDraft = Call("knowledge.shared.check", Params(new JsonObject { ["whatIs"] = "" }));
        Assert.Equal("empty", checkedDraft["result"]!["findings"]!.AsArray().Single()!["code"]!.GetValue<string>());

        var promoted = Call("knowledge.shared.promote", Params(new JsonObject()));
        var id = promoted["result"]!["entry"]!["id"]!.GetValue<string>();
        Assert.Equal("active", promoted["result"]!["entry"]!["state"]!.GetValue<string>());

        var list = Call("knowledge.shared.list", new JsonObject { ["state"] = "active" });
        var item = Assert.Single(list["result"]!["entries"]!.AsArray())!;
        Assert.Equal(_harness.Workspace.DisplayNameOf(SourceId), item["sourceProject"]!.GetValue<string>());
        Assert.Equal("valid", item["sourceState"]!.GetValue<string>());

        var consume = Call("knowledge.shared.consume", new JsonObject { ["projectId"] = ConsumerId, ["enabled"] = true });
        Assert.True(consume["result"]!["consumption"]!["enabled"]!.GetValue<bool>());
        Assert.Equal(1, Call("knowledge.shared.consumption", new JsonObject { ["projectId"] = ConsumerId })["result"]!["consumption"]!["available"]!.GetValue<int>());

        Assert.Equal("demoted", Call("knowledge.shared.demote", new JsonObject { ["entryId"] = id })["result"]!["entry"]!["state"]!.GetValue<string>());
        Assert.Equal(
            ["knowledge.shared.check", "knowledge.shared.promote", "knowledge.shared.demote", "knowledge.shared.list", "knowledge.shared.get", "knowledge.shared.consumption", "knowledge.shared.consume"],
            ProtocolMethods.KnowledgeShared);
    }

    [Fact]
    public void O_arquivo_da_biblioteca_so_aceita_identificadores_do_motor_e_o_consumo_ilegivel_fica_fechado()
    {
        Assert.Equal("INVALID_PARAMS", Code(Assert.ThrowsAny<Exception>(() => _shared.Get("../fora"))));
        Assert.Equal("INVALID_PARAMS", Code(Assert.ThrowsAny<Exception>(() => _shared.Consumes("../fora"))));

        _shared.SetConsumption(ConsumerId, true);
        File.WriteAllText(Path.Combine(_harness.DataDir, "projects", ConsumerId, "shared-consumption.json"), "{ quebrado");

        Assert.False(_shared.Consumes(ConsumerId));
    }

    private sealed class FakeProfiles : ITechnologyProfileStore
    {
        private readonly Dictionary<string, TechnologyProfile> _items = [];

        public void Set(string projectId, params string[] ids) =>
            _items[projectId] = new TechnologyProfile(projectId, DateTimeOffset.UtcNow,
                [.. ids.Select(id => new ProfileTechnology(id, id, "x", [], [], Confidence.High, []))], [], [], [], [], []);

        public TechnologyProfile? Read(string projectId) => _items.GetValueOrDefault(projectId);

        public void Write(TechnologyProfile profile) => _items[profile.ProjectId] = profile;
    }
}
