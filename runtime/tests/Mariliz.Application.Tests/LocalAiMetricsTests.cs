using Mariliz.Application.Models.Local;
using Mariliz.Infrastructure.Local;

namespace Mariliz.Application.Tests;

public class FileLocalAiMetricsStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "spock-metrics-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Guarda_no_maximo_duzentos_e_devolve_os_mais_recentes_primeiro()
    {
        var store = new FileLocalAiMetricsStore(_root);
        for (var i = 0; i < FileLocalAiMetricsStore.Kept + 5; i++)
            store.Append(new LocalAiMetricRecord($"id-{i}", "2026-12-15T00:00:00Z", "qwen3:4b", "automatico", false, 0, i, null, true, null));

        var recent = store.Recent(20);

        Assert.Equal(20, recent.Count);
        Assert.Equal($"id-{FileLocalAiMetricsStore.Kept + 4}", recent[0].Id);
        Assert.Equal(FileLocalAiMetricsStore.Kept, new FileLocalAiMetricsStore(_root).Recent(500).Count);
    }

    [Fact]
    public void Arquivo_corrompido_vira_lista_vazia_sem_explodir()
    {
        var folder = Path.Combine(_root, "local-ai");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "metrics.json"), "{nao-json");

        Assert.Empty(new FileLocalAiMetricsStore(_root).Recent());
    }
}

public class LocalAiGovernorMetricsTests
{
    [Fact]
    public async Task Lease_grava_metrica_com_unload_apos_idle()
    {
        var inner = new FakeServer();
        var metrics = new MemoryMetrics();
        var governor = new LocalAiGovernor(inner, new MemoryPolicy("economico"), metrics);

        await using (await governor.LeaseAsync("llama3.2:3b", CancellationToken.None))
            Assert.Empty(metrics.Records);

        await Task.Delay(2000);
        Assert.Single(metrics.Records);
        Assert.True(metrics.Records[0].Ok);
        Assert.Equal("llama3.2:3b", metrics.Records[0].Model);
        Assert.NotNull(metrics.Records[0].UnloadMs);
    }

    private sealed class MemoryPolicy(string profile) : ILocalAiPolicyStore
    {
        public string ReadProfile() => profile;
        public void WriteProfile(string next) => profile = next;
    }

    private sealed class MemoryMetrics : ILocalAiMetricsStore
    {
        public List<LocalAiMetricRecord> Records { get; } = [];
        public void Append(LocalAiMetricRecord record) => Records.Add(record);
        public IReadOnlyList<LocalAiMetricRecord> Recent(int limit = 20) => Records.TakeLast(limit).Reverse().ToList();
    }

    private sealed class FakeServer : ILocalModelServer
    {
        public Task EnsureLoadedAsync(string modelRef, CancellationToken ct) => Task.CompletedTask;
        public Task UnloadAsync(CancellationToken ct) => Task.CompletedTask;
        public async Task<IAsyncDisposable> LeaseAsync(string modelRef, CancellationToken ct)
        {
            await EnsureLoadedAsync(modelRef, ct);
            return new Noop();
        }

        private sealed class Noop : IAsyncDisposable
        {
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
