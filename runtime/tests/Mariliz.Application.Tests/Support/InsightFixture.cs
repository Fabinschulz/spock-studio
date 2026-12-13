using System.Security.Cryptography;
using System.Text;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests.Support;

// Um leitor de visão de mentira: conta as chamadas e guarda o que chegou, sem rede nem provedor.
internal sealed class FakeVisionReader : IVisionReader
{
    public ModelVisionTarget? Current { get; set; } = new("openai", "OpenAI", "gpt-4o-mini");
    public Func<VisionOutcome>? Outcome { get; set; }
    public List<(byte[] Image, string Mime)> Calls { get; } = [];
    public TaskCompletionSource? Gate { get; set; }

    public ModelVisionTarget? Target() => Current;

    public async Task<VisionOutcome> ReadAsync(byte[] image, string mimeType, CancellationToken ct)
    {
        Calls.Add((image, mimeType));
        if (Gate is not null) await Gate.Task;
        return Outcome?.Invoke() ?? Ok() with { Provider = Current?.ProviderId, Model = Current?.Model };
    }

    public static VisionOutcome Ok(string[]? visible = null, int masked = 0) => new(
        new VisionReading("form", [new VisionComponent("Botão pagar", "button", "Pagar")], [new VisionField("CEP", "text", null)], ["CEP vazio"],
            visible ?? ["Frete grátis"], ["CEP inválido"], ["preencher CEP", "pagar"], ["rodapé ilegível"]),
        null, "openai", "gpt-4o-mini", 1200, 300, masked);

    public static VisionOutcome Fails(string code) => new(null, code, "openai", "gpt-4o-mini", 0, 0, 0);
}

internal sealed class RecordingSink : IInsightArtifactSink
{
    public List<(string ProjectId, string Key, AttachmentInsight Insight)> Calls { get; } = [];

    public void Registered(string projectId, string key, AttachmentInsight insight) => Calls.Add((projectId, key, insight));
}

// O ticket APP-7 já sincronizado, com anexos baixados no disco, e um hub que guarda as leituras. Compartilha o diretório de dados do harness.
internal sealed class InsightFixture : IDisposable
{
    public const string Key = "APP-7";

    public IntegrationHarness H { get; } = new();
    public FileAttachmentStorage Storage { get; }
    public FileAttachmentInsightStore Store { get; }
    public IntegrationHub Hub { get; }
    public FakeVisionReader Vision { get; } = new();
    public RecordingSink Sink { get; } = new();
    public AttachmentInsightService Service { get; }
    private readonly List<WorkItemAttachmentMeta> _metas = [];
    private readonly List<AttachmentRecord> _records = [];

    public InsightFixture(bool withVision = true)
    {
        Storage = new FileAttachmentStorage(H.DataDir);
        Store = new FileAttachmentInsightStore(H.DataDir);
        Hub = new IntegrationHub(new FileIntegrationStore(H.DataDir), new FileSyncedDataStore(H.DataDir), H.Vault, H.Hub.Connectors, H.Workspace, H.Clock, H.Audit,
            attachments: Storage, insights: Store);
        Service = new AttachmentInsightService(H.Workspace, Hub, Storage, Store, withVision ? Vision : null, H.Clock, H.Audit, Sink);
    }

    public string ProjectId => H.ProjectId;

    public ProjectIntegration Integration { get; private set; } = null!;

    /// <summary>Grava o arquivo como o download do EP-1 faria e liga o anexo ao ticket sincronizado.</summary>
    public async Task Seed(params (string Id, string Name, string Mime, byte[] Content)[] files)
    {
        Integration = await H.LinkGitHubAsync();
        foreach (var (id, name, mime, content) in files) Add(id, name, mime, content);
        Persist();
    }

    public void Add(string id, string name, string mime, byte[] content)
    {
        var path = Storage.Save(ProjectId, Key, $"{id}__{name}", content);
        _metas.Add(new WorkItemAttachmentMeta(id, name, mime, content.Length, null, null));
        _records.Add(new AttachmentRecord(id, name, mime, content.Length, AttachmentStates.Downloaded, null, null, path, Sha(content), H.Clock.UtcNow));
    }

    public void AddNotDownloaded(string id, string name, string mime, long size)
    {
        _metas.Add(new WorkItemAttachmentMeta(id, name, mime, size, null, null));
        _records.Add(new AttachmentRecord(id, name, mime, size, AttachmentStates.Refused, AttachmentCodes.TooLarge, "grande", null, null, H.Clock.UtcNow));
    }

    public void Persist()
    {
        Storage.Write(ProjectId, Key, _records);
        var data = new SyncedData();
        var at = H.Clock.UtcNow.AddDays(-1);
        data.Upsert(new WorkItem(DataKinds.Issues, Key, "Cobrar frete por região", "Story", "In Progress", StatusCategories.InProgress, [], ["mobile"], at.AddDays(-4), at,
            null, null, null, $"https://acme.atlassian.net/browse/{Key}", [], [], [], "Descrição curta do ticket.", "High") with { Detail = new WorkItemDetail(Attachments: [.. _metas]) }, at);
        data.Record(new SyncExecution("sync-0000000000aa", at, at, SyncStatus.Succeeded, false, 1, 1, 1, 0, 0, null));
        new FileSyncedDataStore(H.DataDir).Write(ProjectId, Integration.Id, data);
    }

    public string PathOf(string id) => _records.Single(record => record.Id == id).LocalPath!;

    public static string Sha(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    // PNG que só o cabeçalho é de PNG: o leitor de mentira não decodifica.
    public static byte[] Png(byte tag = 1) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, tag, 2, 3, 4];

    public void Dispose() => H.Dispose();

    public string AllAudit() => string.Join("\n", H.Audit.Entries.Select(entry => entry.Action + " " + entry.Detail));

    public string AllStored()
    {
        var folder = Storage.Folder(ProjectId, Key);
        var insights = Path.Combine(folder, "insights.json");
        return File.Exists(insights) ? File.ReadAllText(insights, Encoding.UTF8) : "";
    }
}
