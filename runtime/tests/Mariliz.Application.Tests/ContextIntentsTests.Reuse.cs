using Mariliz.Application.Context;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Text;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;

namespace Mariliz.Application.Tests;

// PB-5 (docs/project-brain/README.md §4.7): o registro do que foi entregue em cada pacote e o reaproveitamento do pacote enquanto o
// contextVersion, a geração do índice e o foco forem os mesmos. O motor é montado a cada pedido, como no servidor MCP; o cache é o que fica.
public sealed partial class ContextIntentsTests
{
    private static readonly ContextDestination FromIde = new(ContextChannels.McpTool, "claude-code");

    private sealed class IndexStore : IKnowledgeRefreshStore
    {
        public KnowledgeRefreshState? State { get; set; }
        public KnowledgeRefreshState? Read(string projectId) => State;
        public void Write(string projectId, KnowledgeRefreshState state) => State = state;
    }

    private sealed class MemoryDeliveries : IContextDeliveryStore
    {
        public List<ContextDeliveryRecord> Records { get; } = [];
        public Exception? Failure { get; init; }

        public void Append(ContextDeliveryRecord record)
        {
            if (Failure is not null) throw Failure;
            Records.Add(record);
        }

        public IReadOnlyList<ContextDeliveryRecord> List(string projectId, int? limit = null) => Records;
        public ContextDeliveryRecord? Find(string projectId, string deliveryId) => Records.FirstOrDefault(record => record.Id == deliveryId);
        public IReadOnlyList<string> ListIds(string projectId) => [.. Records.Select(record => record.Id)];
        public IReadOnlyList<string> Projects() => [.. Records.Select(record => record.ProjectId).Distinct()];
        public bool Delete(string projectId, string deliveryId) => Records.RemoveAll(record => record.Id == deliveryId) > 0;
    }

    // Conta quem perguntou e quantas vezes o texto foi contado: a versão sai sem contar nada, e o pacote nunca pergunta por provedor.
    private sealed class SpyTokenizers : ITokenizers
    {
        private readonly TiktokenTokenizers _real = new();
        public List<(string? Provider, string? Model)> Asked { get; } = [];
        public int Counted { get; private set; }

        public TokenCounter For(string? provider, string? model)
        {
            Asked.Add((provider, model));
            var real = _real.For(provider, model);
            return real with
            {
                Count = text =>
                {
                    Counted++;
                    return real.Count(text);
                }
            };
        }
    }

    private FileContextDeliveryStore Deliveries => new(_h.DataDir);

    private ContextEngine Recording(ContextPackageCache? cache = null, IKnowledgeSearchRuntime? search = null, IKnowledgeRefreshStore? index = null,
        IContextDeliveryStore? deliveries = null, ITokenizers? tokenizers = null) => new(_h.Workspace,
        new HarnessStatusService(_h.Workspace, new TestFilesFactory(), _h.Clock), new FileTechnologyProfileStore(_h.DataDir), tokenizers ?? new TiktokenTokenizers(),
        _h.Clock, _h.Hub, _cloud, sources: _composition.ContextSources(_h.Workspace, _h.Hub, search, new TestFilesFactory()), index: index,
        deliveries: deliveries ?? Deliveries, cache: cache);

    private KnowledgeRefreshState Indexed(string digest, int documents = 12, double hoursAgo = 1) =>
        new(digest, new KnowledgeRefresh(_h.ProjectId, "upToDate", _h.Clock.UtcNow.AddHours(-hoursAgo), 12, 0, 0, 0, documents, 40, 0, true));

    private void Later(TimeSpan time) => _h.Clock.UtcNow += time;

    private static string Fingerprint(string text) => Hashing.Sha256(text)[..16];

    // ---------- registro do contexto entregue ----------

    [Fact]
    public async Task Cada_pacote_entregue_deixa_o_registro_das_fontes_sem_guardar_o_texto()
    {
        var integration = await LinkGitHubAsync(IdeLevel.Items);
        Sync(integration);
        Decide("Adotar fila", "Usar fila para pedidos.", "Desacopla o checkout.");
        _h.Project.Write(OrderFile, OrderCode);
        var engine = Recording(search: new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService")), index: new IndexStore { State = Indexed("resumo-a") });

        var package = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, OrderFile, destination: FromIde);

        var record = Assert.Single(Deliveries.List(_h.ProjectId));
        Assert.Equal((ContextIntents.Development, new ContextFocusInfo(ContextFocusKinds.File, OrderFile)), (record.Intent, record.Focus));
        Assert.Equal((FromIde, ContextConsumer.Ide), (record.Destination, record.Consumer));
        Assert.Equal((package.ContextVersion, package.BudgetTokens, package.UsedTokens, package.TokenMethod),
            (record.ContextVersion, record.BudgetTokens, record.UsedTokens, record.TokenMethod));
        Assert.StartsWith("idx-", record.IndexGeneration);
        Assert.Equal((_h.Clock.UtcNow, _h.Clock.UtcNow, false), (record.DeliveredAt, record.ComposedAt, record.Reused));
        Assert.Equal((Fingerprint(package.Text), package.Omitted.Count), (record.PackageHash, record.Omitted));

        // "Quais fontes entraram neste pacote": uma por item, na ordem, com o resumo do que saiu.
        Assert.True(package.Items.Count > 3);
        Assert.Equal(package.Items.Select(item => new ContextDeliverySource(item.Section, item.Source, item.Ref, Fingerprint(item.Text), item.Classification,
            item.Freshness, item.ObservedAt)), Deliveries.Find(_h.ProjectId, record.Id)!.Sources);

        // O texto não fica: nem a decisão, nem o trecho de código, nem o título do item de terceiros.
        Assert.Contains("Usar fila para pedidos", package.Text);
        Assert.Contains("public Order Create", package.Text);
        var raw = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(_h.DataDir, "projects", _h.ProjectId, "context-deliveries"))));
        Assert.DoesNotContain("Usar fila para pedidos", raw);
        Assert.DoesNotContain("public Order Create", raw);
        Assert.DoesNotContain("Corrigir cobran", raw);
        Assert.DoesNotContain(Secret, raw);
        // E fica na pasta de dados, fora do repositório do projeto.
        Assert.Empty(Directory.EnumerateFiles(_h.Project.Root, ContextDeliveryIds.Prefix + "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void O_registro_diz_para_quem_o_pacote_foi_e_o_que_nao_sai_do_motor_nao_e_entrega()
    {
        var engine = Recording();

        engine.Compose(_h.ProjectId, ContextIntents.Bootstrap, destination: new ContextDestination(ContextChannels.Internal, "boot"));
        Later(TimeSpan.FromSeconds(1));
        engine.Compose(_h.ProjectId, ContextIntents.Management, consumer: ContextConsumer.App);
        Later(TimeSpan.FromSeconds(1));
        // A validação e o hook por prompt compõem para olhar, não para entregar; quem só quer a versão nem compõe.
        engine.Compose(_h.ProjectId, ContextIntents.Bootstrap, destination: ContextDestination.None);
        var version = engine.VersionOf(_h.ProjectId);

        var records = Deliveries.List(_h.ProjectId);
        Assert.Equal(2, records.Count);
        // Quem não disse para quem era fica marcado assim, para a falta aparecer.
        Assert.Equal((ContextIntents.Management, ContextDestination.Unspecified, ContextConsumer.App), (records[0].Intent, records[0].Destination, records[0].Consumer));
        Assert.Equal((ContextIntents.Bootstrap, new ContextDestination(ContextChannels.Internal, "boot"), version),
            (records[1].Intent, records[1].Destination, records[1].ContextVersion));
    }

    [Fact]
    public async Task Perguntar_so_a_versao_nao_conta_tokens_nao_registra_e_da_a_mesma_do_pacote()
    {
        Sync(await LinkGitHubAsync(IdeLevel.Items));
        Decide("Adotar fila", "Usar fila para pedidos.");
        var tokenizers = new SpyTokenizers();
        var deliveries = new MemoryDeliveries();
        var engine = Recording(deliveries: deliveries, tokenizers: tokenizers);

        var versions = ContextIntents.Available.ToDictionary(intent => intent, intent => engine.VersionOf(_h.ProjectId, intent));

        Assert.Equal(0, tokenizers.Counted);
        Assert.Empty(deliveries.Records);
        Assert.All(ContextIntents.Available, intent => Assert.Equal(engine.Compose(_h.ProjectId, intent).ContextVersion, versions[intent]));
        Assert.Equal(ContextIntents.Available.Count, versions.Values.Distinct().Count());
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Assert.Throws<EngineException>(() => engine.VersionOf("p-ffffffffffff")).Code);
    }

    [Fact]
    public void Falha_ao_gravar_o_registro_nao_derruba_a_entrega()
    {
        var package = Recording(deliveries: new MemoryDeliveries { Failure = new IOException("disco cheio") }).Compose(_h.ProjectId, ContextIntents.Bootstrap);

        Assert.StartsWith("# Contexto do projeto", package.Text);
    }

    [Fact]
    public void Passando_do_limite_com_folga_a_entrega_seguinte_tira_os_registros_mais_antigos()
    {
        var store = Deliveries;
        var sample = Recording().Compose(_h.ProjectId, ContextIntents.Bootstrap, destination: ContextDestination.None);
        var start = _h.Clock.UtcNow.AddDays(-1);
        var before = ContextDeliveryRetention.Keep + ContextDeliveryRetention.Slack;
        for (var i = 0; i < before; i++)
            store.Append(ContextDeliveryRecord.Of(sample, new ContextDestination(ContextChannels.Cli), ContextConsumer.App, null, start.AddSeconds(i), false));

        // No limite da folga nada saiu; a entrega que passa dele recolhe o excesso de uma vez.
        Assert.Equal(before, store.ListIds(_h.ProjectId).Count);
        Recording().Compose(_h.ProjectId, ContextIntents.Bootstrap, destination: FromIde);

        var kept = store.List(_h.ProjectId);
        Assert.Equal(ContextDeliveryRetention.Keep, kept.Count);
        Assert.Equal((_h.Clock.UtcNow, FromIde), (kept[0].DeliveredAt, kept[0].Destination));
        Assert.Equal(start.AddSeconds(ContextDeliveryRetention.Slack + 1), kept[^1].DeliveredAt);
    }

    // ---------- pacote reaproveitado ----------

    [Fact]
    public async Task Pedido_repetido_sem_mudanca_reaproveita_o_pacote_e_nem_consulta_o_indice()
    {
        _h.Project.Write(OrderFile, OrderCode);
        var search = new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService"));
        var index = new IndexStore { State = Indexed("resumo-a") };
        Task<ContextPackage> Ask(ContextPackageCache? cache) =>
            Recording(cache, search, index).ComposeAsync(_h.ProjectId, ContextIntents.Development, null, OrderFile, destination: FromIde);
        var cache = new ContextPackageCache();

        var first = await Ask(cache);
        var searched = search.Calls;
        Later(TimeSpan.FromSeconds(30));
        var second = await Ask(cache);

        Assert.True(searched > 0);
        Assert.Same(first, second);
        Assert.Equal(searched, search.Calls);
        // As duas entregas ficam no registro, e a segunda diz que o pacote já estava composto.
        var records = Deliveries.List(_h.ProjectId);
        Assert.Equal([true, false], records.Select(record => record.Reused));
        Assert.Equal((records[1].PackageHash, records[1].ComposedAt), (records[0].PackageHash, records[0].ComposedAt));
        Assert.Equal(TimeSpan.FromSeconds(30), records[0].DeliveredAt - records[0].ComposedAt);

        // Sem o cache, o mesmo pedido compõe e busca de novo.
        Assert.NotSame(first, await Ask(null));
        Assert.Equal(searched * 2, search.Calls);
    }

    [Fact]
    public void Mudar_o_que_define_a_versao_troca_o_pacote_guardado()
    {
        var cache = new ContextPackageCache();
        ContextPackage Ask() => Recording(cache).Compose(_h.ProjectId, ContextIntents.Development);

        var before = Ask();
        Assert.Same(before, Ask());
        Decide("Adotar fila", "Usar fila para pedidos.");
        var after = Ask();

        Assert.NotEqual(before.ContextVersion, after.ContextVersion);
        Assert.DoesNotContain("Adotar fila", before.Text);
        Assert.Contains("Adotar fila", after.Text);
        Assert.Same(after, Ask());
    }

    [Fact]
    public void Indice_que_mudou_troca_o_pacote_mesmo_com_a_mesma_versao()
    {
        var cache = new ContextPackageCache();
        var index = new IndexStore { State = Indexed("resumo-a") };
        var deliveries = new MemoryDeliveries();
        ContextPackage Ask() => Recording(cache, index: index, deliveries: deliveries).Compose(_h.ProjectId, ContextIntents.Bootstrap, destination: FromIde);

        var first = Ask();
        // Conferir de novo sem achar mudança não é outra geração.
        index.State = Indexed("resumo-a", hoursAgo: 0);
        Assert.Same(first, Ask());
        index.State = Indexed("resumo-b");
        var otherSources = Ask();
        index.State = Indexed("resumo-b", documents: 13);
        var moreDocuments = Ask();
        index.State = null;
        var withoutIndex = Ask();

        Assert.Equal(4, new[] { first, otherSources, moreDocuments, withoutIndex }.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Single(new[] { first, otherSources, moreDocuments, withoutIndex }.Select(package => package.ContextVersion).Distinct());
        Assert.Contains("13 documentos", moreDocuments.Text);
        Assert.Contains("ainda não montado", withoutIndex.Text);
        // No registro, a geração do índice diz qual deles valia em cada entrega.
        Assert.Equal(4, deliveries.Records.Select(record => record.IndexGeneration).Distinct().Count());
        Assert.Null(deliveries.Records[^1].IndexGeneration);
        Assert.Equal(deliveries.Records[0].IndexGeneration, deliveries.Records[1].IndexGeneration);
    }

    [Fact]
    public async Task Foco_orcamento_e_consumidor_diferentes_nao_dividem_o_pacote()
    {
        _h.Project.Write(OrderFile, OrderCode);
        _h.Project.Write("src/Billing/Invoice.cs", "public class Invoice {}\n");
        var cache = new ContextPackageCache();
        var engine = Recording(cache, new FakeIndex());

        var order = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, OrderFile);
        var invoice = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, "src/Billing/Invoice.cs");
        var plain = await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, null);
        var small = engine.Compose(_h.ProjectId, ContextIntents.Development, ContextEngine.MinBudget);
        var forApp = engine.Compose(_h.ProjectId, ContextIntents.Development, consumer: ContextConsumer.App);

        Assert.Equal(5, cache.Count);
        Assert.Equal(5, new[] { order, invoice, plain, small, forApp }.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Same(plain, engine.Compose(_h.ProjectId, ContextIntents.Development));
        Assert.Same(invoice, await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, "src/Billing/Invoice.cs"));
        // O mesmo arquivo dito pelo caminho absoluto é o mesmo foco.
        Assert.Same(order, await engine.ComposeAsync(_h.ProjectId, ContextIntents.Development, null, Path.Combine(_h.Project.Root, "src", "Orders", "OrderService.cs")));
    }

    // O frescor das fontes e os números da gestão ficam fora do contextVersion: o teto de idade é o que impede o pacote guardado de
    // dizer "em dia" de um dado que já envelheceu.
    [Fact]
    public void Pacote_guardado_vale_por_pouco_tempo()
    {
        var cache = new ContextPackageCache();
        ContextPackage Ask() => Recording(cache).Compose(_h.ProjectId, ContextIntents.Management);

        var first = Ask();
        Later(ContextPackageCache.MaxAge);
        Assert.Same(first, Ask());
        Later(TimeSpan.FromSeconds(1));
        var later = Ask();

        Assert.NotSame(first, later);
        Assert.Equal((first.ContextVersion, _h.Clock.UtcNow), (later.ContextVersion, later.ComposedAt));
    }

    [Fact]
    public async Task Pacote_composto_com_o_indice_fora_do_ar_nao_e_guardado()
    {
        _h.Project.Write(OrderFile, OrderCode);
        var cache = new ContextPackageCache();
        Task<ContextPackage> Ask(FakeIndex search) => Recording(cache, search).ComposeAsync(_h.ProjectId, ContextIntents.Development, null, OrderFile);

        var broken = await Ask(new FakeIndex { Failure = EngineErrors.AiRuntimeUnavailable("fora do ar") });
        Assert.Contains(broken.Limitations, text => text.Contains("Não foi possível consultar o índice agora"));
        Assert.Equal(0, cache.Count);

        var healthy = await Ask(new FakeIndex(IndexedHit(OrderFile, OrderCode, 1, "OrderService")));
        Assert.DoesNotContain(healthy.Limitations, text => text.Contains("Não foi possível consultar o índice agora"));
        Assert.Equal(broken.ContextVersion, healthy.ContextVersion);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void O_cache_tem_teto_e_larga_o_pacote_mais_antigo()
    {
        var cache = new ContextPackageCache(capacity: 2);
        var engine = Recording(cache);

        var bootstrap = engine.Compose(_h.ProjectId, ContextIntents.Bootstrap);
        var management = engine.Compose(_h.ProjectId, ContextIntents.Management);
        var delivery = engine.Compose(_h.ProjectId, ContextIntents.Delivery);

        Assert.Equal(2, cache.Count);
        Assert.Same(management, engine.Compose(_h.ProjectId, ContextIntents.Management));
        Assert.Same(delivery, engine.Compose(_h.ProjectId, ContextIntents.Delivery));
        Assert.NotSame(bootstrap, engine.Compose(_h.ProjectId, ContextIntents.Bootstrap));
    }
}
