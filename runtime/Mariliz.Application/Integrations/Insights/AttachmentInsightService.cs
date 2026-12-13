using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Integrations;

/// <summary>Quem recebe a notícia de uma leitura gravada: o ciclo da tarefa a registra como artefato (tipo e hash, nunca o conteúdo).</summary>
public interface IInsightArtifactSink
{
    void Registered(string projectId, string key, AttachmentInsight insight);
}

/// <param name="Provider">O provedor que leria a imagem agora, ou nulo.</param>
public sealed record VisionAvailability(bool Available, string? Provider, string? ProviderName, string? Model, string? Code, string? Reason);

/// <param name="Reader"><c>text</c> (extração sem modelo), <c>vision</c> (modelo com visão, com confirmação) ou nulo (sem leitor para o tipo).</param>
/// <param name="Insight">A leitura gravada, quando há; <paramref name="Stale"/> diz que o arquivo mudou depois dela.</param>
public sealed record AttachmentInsightRow(AttachmentRecord Attachment, string? Reader, AttachmentInsight? Insight, bool Stale);

public sealed record AttachmentInsightList(string ProjectId, string Key, VisionAvailability Vision, IReadOnlyList<AttachmentInsightRow> Attachments);

/// <param name="Status"><c>ready</c> (leitura pronta), <c>unavailable</c> (sem leitura, com o motivo) ou <c>failed</c> (falha passageira do provedor: nada foi gravado).</param>
public sealed record InterpretResult(string Status, bool Cached, string? Code, string? Reason, AttachmentInsight? Insight);

/// <summary>
/// Lê o conteúdo dos anexos baixados do ticket: texto de PDF e de arquivos de texto pelo motor (nada sai do computador) e imagem por um modelo com
/// visão, só com a confirmação explícita da pessoa e só para o provedor que ela viu. Cada leitura fica presa ao ticket, ao anexo (id, nome, hash), ao
/// método e ao modelo, e é gravada de forma atômica; o mesmo anexo no mesmo método e modelo não é lido de novo.
/// </summary>
public sealed partial class AttachmentInsightService(
    WorkspaceAuthorizer workspace,
    IntegrationHub hub,
    IAttachmentStorage storage,
    IAttachmentInsightStore store,
    IVisionReader? vision,
    IClock clock,
    IAuditLog audit,
    IInsightArtifactSink? sink = null)
{
    private readonly Dictionary<string, Lazy<Task<InterpretResult>>> _flights = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public AttachmentInsightList List(string projectId, string key)
    {
        var (records, _) = Attachments(projectId, key);
        var insights = store.Read(projectId, key);
        var rows = records.Select(record =>
        {
            var reader = ReaderOf(record.MimeType);
            var found = insights.Where(item => item.AttachmentId == record.Id).OrderByDescending(item => item.CreatedAt).FirstOrDefault(item => item.Kind == KindOf(reader));
            return new AttachmentInsightRow(record, reader, found, found is not null && record.Sha256 is not null && found.AttachmentSha256 != record.Sha256);
        }).ToList();
        return new AttachmentInsightList(projectId, key, Availability(), rows);
    }

    /// <summary>A leitura completa de um anexo (texto extraído ou leitura da imagem), ou nula se ainda não há.</summary>
    public AttachmentInsight? Get(string projectId, string key, string attachmentId)
    {
        var (records, _) = Attachments(projectId, key);
        if (records.All(record => record.Id != attachmentId)) throw new EngineException(AttachmentCodes.NotFound, "O anexo não existe neste ticket.");
        return store.Read(projectId, key).Where(item => item.AttachmentId == attachmentId).OrderByDescending(item => item.CreatedAt).FirstOrDefault();
    }

    public Task<InterpretResult> InterpretAsync(string projectId, string key, string attachmentId, bool confirmImageUpload, string? provider, CancellationToken ct)
    {
        var (records, _) = Attachments(projectId, key);
        var record = records.FirstOrDefault(item => item.Id == attachmentId) ?? throw new EngineException(AttachmentCodes.NotFound, "O anexo não existe neste ticket.");

        // Dois pedidos para o mesmo anexo e a mesma imagem se juntam em uma só chamada: a imagem não sai duas vezes.
        var flight = $"{projectId}|{key}|{record.Id}|{record.Sha256}";
        Lazy<Task<InterpretResult>> lazy;
        lock (_gate)
        {
            if (!_flights.TryGetValue(flight, out lazy!))
            {
                lazy = new Lazy<Task<InterpretResult>>(() => RunAsync(projectId, key, record, confirmImageUpload, provider, ct));
                _flights[flight] = lazy;
            }
        }
        return Finish(flight, lazy);
    }

    private async Task<InterpretResult> Finish(string flight, Lazy<Task<InterpretResult>> lazy)
    {
        try
        {
            return await lazy.Value;
        }
        finally
        {
            lock (_gate)
            {
                if (_flights.TryGetValue(flight, out var current) && ReferenceEquals(current, lazy)) _flights.Remove(flight);
            }
        }
    }

    private async Task<InterpretResult> RunAsync(string projectId, string key, AttachmentRecord record, bool confirm, string? provider, CancellationToken ct)
    {
        if (record.State != AttachmentStates.Downloaded || record.LocalPath is null || record.Sha256 is null)
            return Unavailable(InsightCodes.NotDownloaded);

        var reader = ReaderOf(record.MimeType);
        if (reader is null) return Unavailable(InsightCodes.TypeUnsupported);

        var kind = KindOf(reader)!;
        var target = reader == "vision" ? vision?.Target() : null;
        var method = reader == "vision" ? AttachmentVisionPrompt.Version : AttachmentTextExtractor.Method;

        var existing = store.Read(projectId, key).FirstOrDefault(item => item.AttachmentId == record.Id && item.Kind == kind);
        if (existing is not null && existing.AttachmentSha256 == record.Sha256 && existing.Method == method
            && (reader == "text" || (target is not null && existing.Provider == target.ProviderId && existing.Model == target.Model)))
            return new InterpretResult(existing.Status, true, existing.Code, existing.Reason, existing);

        if (reader == "vision")
        {
            if (vision is null || target is null) return Unavailable(InsightCodes.VisionUnavailable);
            if (!confirm) throw new EngineException(InsightCodes.ConfirmationRequired, InsightCodes.Reason(InsightCodes.ConfirmationRequired));
            if (!string.Equals(provider, target.ProviderId, StringComparison.Ordinal)) throw new EngineException(InsightCodes.TargetChanged, InsightCodes.Reason(InsightCodes.TargetChanged));
        }

        var bytes = ReadFile(projectId, key, record, out var problem);
        if (bytes is null) return Unavailable(problem!);

        AttachmentInsight? insight;
        if (reader == "text") insight = FromText(projectId, key, record, bytes);
        else
        {
            var (read, failure) = await FromVisionAsync(projectId, key, record, bytes, vision!, target!, ct);
            if (read is null) return new InterpretResult("failed", false, failure, InsightCodes.Reason(failure ?? ""), null);
            insight = read;
        }

        store.Upsert(projectId, key, insight);
        sink?.Registered(projectId, key, insight);
        return new InterpretResult(insight.Status, false, insight.Code, insight.Reason, insight);
    }

    private AttachmentInsight FromText(string projectId, string key, AttachmentRecord record, byte[] bytes)
    {
        var extraction = AttachmentTextExtractor.Extract(record.MimeType!, bytes);
        var ready = extraction.Code is null;
        var summary = ready ? TextSummary(extraction.Text!) : null;
        var insight = Base(projectId, key, record, InsightKinds.Text, InsightBasis.DeterministicExtraction, AttachmentTextExtractor.Method, null, null) with
        {
            Status = ready ? InsightStatuses.Ready : InsightStatuses.Unavailable,
            Code = extraction.Code,
            Reason = extraction.Code is null ? null : InsightCodes.Reason(extraction.Code),
            Summary = summary,
            Text = ready ? new AttachmentTextExcerpt(extraction.Text!, extraction.Pages, extraction.Chars, extraction.Truncated) : null,
            SecretsMasked = extraction.SecretsMasked
        };
        RecordAudit(insight, false, 0, 0);
        return insight;
    }

    private async Task<(AttachmentInsight? Insight, string? Failure)> FromVisionAsync(string projectId, string key, AttachmentRecord record, byte[] bytes, IVisionReader reader, ModelVisionTarget target, CancellationToken ct)
    {
        var outcome = await reader.ReadAsync(bytes, record.MimeType!, ct);
        if (outcome.Reading is null)
        {
            // Falha do provedor ou saída fora da forma: nada é gravado (a próxima tentativa pode dar certo) e só o motivo sobe.
            var failure = outcome.Code ?? InsightCodes.ProviderUnavailable;
            audit.Record(AuditActions.IntegrationAttachmentInterpreted, new JsonObject
            {
                ["projectId"] = projectId, ["kind"] = InsightKinds.Vision, ["status"] = "failed", ["code"] = failure, ["bytes"] = record.Size,
                ["mime"] = record.MimeType, ["sha256"] = record.Sha256, ["provider"] = outcome.Provider ?? target.ProviderId, ["model"] = outcome.Model ?? target.Model
            });
            return (null, failure);
        }

        var insight = Base(projectId, key, record, InsightKinds.Vision, InsightBasis.ModelInterpretation, AttachmentVisionPrompt.Version,
            outcome.Provider ?? target.ProviderId, outcome.Model ?? target.Model) with
        {
            Status = InsightStatuses.Ready,
            Summary = VisionReadingParser.Summarize(outcome.Reading),
            Vision = outcome.Reading,
            SecretsMasked = outcome.SecretsMasked
        };
        RecordAudit(insight, true, outcome.InputTokens, outcome.OutputTokens);
        return (insight, null);
    }

    private AttachmentInsight Base(string projectId, string key, AttachmentRecord record, string kind, string basis, string method, string? provider, string? model) =>
        new(AttachmentInsight.ContractId, projectId, key, record.Id, record.Name, record.Sha256!, record.Size, record.MimeType ?? "", kind, basis,
            InsightStatuses.Ready, null, null, method, provider, model, clock.UtcNow, null, null, null, 0);

    // Só hash, tamanho, tipo e contagens: nunca o nome do arquivo, a chave do ticket, o texto nem a imagem.
    private void RecordAudit(AttachmentInsight insight, bool external, int inputTokens, int outputTokens)
    {
        var detail = new JsonObject
        {
            ["projectId"] = insight.ProjectId, ["kind"] = insight.Kind, ["status"] = insight.Status, ["code"] = insight.Code, ["bytes"] = insight.Size,
            ["mime"] = insight.MimeType, ["sha256"] = insight.AttachmentSha256, ["secretsMasked"] = insight.SecretsMasked,
            ["chars"] = insight.Text?.Chars ?? 0, ["pages"] = insight.Text?.Pages ?? 0, ["leftComputer"] = external
        };
        if (external)
        {
            detail["provider"] = insight.Provider;
            detail["model"] = insight.Model;
            detail["inputTokens"] = inputTokens;
            detail["outputTokens"] = outputTokens;
        }
        audit.Record(AuditActions.IntegrationAttachmentInterpreted, detail);
    }

    private byte[]? ReadFile(string projectId, string key, AttachmentRecord record, out string? problem)
    {
        problem = null;
        var folder = Path.GetFullPath(storage.Folder(projectId, key));
        var path = Path.GetFullPath(record.LocalPath!);
        if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
        {
            problem = InsightCodes.FileMissing;
            return null;
        }

        try
        {
            if (new FileInfo(path).Length > hub.Tickets.Limits.MaxBytes)
            {
                problem = InsightCodes.FileChanged;
                return null;
            }
            var bytes = File.ReadAllBytes(path);
            if (!string.Equals(Convert.ToHexStringLower(SHA256.HashData(bytes)), record.Sha256, StringComparison.Ordinal))
            {
                problem = InsightCodes.FileChanged;
                return null;
            }
            return bytes;
        }
        catch (IOException)
        {
            problem = InsightCodes.FileMissing;
            return null;
        }
    }

    private static InterpretResult Unavailable(string code) => new(InsightStatuses.Unavailable, false, code, InsightCodes.Reason(code), null);

    private VisionAvailability Availability()
    {
        if (vision?.Target() is not { } target)
            return new VisionAvailability(false, null, null, null, InsightCodes.VisionUnavailable, InsightCodes.Reason(InsightCodes.VisionUnavailable));
        return new VisionAvailability(true, target.ProviderId, target.ProviderName, target.Model, null, null);
    }

    public static string? ReaderOf(string? mime) =>
        mime is not null && mime.StartsWith("image/", StringComparison.Ordinal) ? "vision" : AttachmentTextExtractor.Reads(mime) ? "text" : null;

    private static string? KindOf(string? reader) => reader switch { "vision" => InsightKinds.Vision, "text" => InsightKinds.Text, _ => null };

    private static string TextSummary(string text)
    {
        var flat = Spaces().Replace(text, " ").Trim();
        return flat.Length <= 400 ? flat : flat[..399].TrimEnd() + "…";
    }

    // Os anexos do ticket como o hub os vê (registro do disco), a partir do item sincronizado do projeto. Só projeto autorizado; só chave do formato esperado.
    private (IReadOnlyList<AttachmentRecord> Records, WorkItem Item) Attachments(string projectId, string key)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        if (key is null || !KeyPattern().IsMatch(key)) throw new EngineException("INVALID_PARAMS", "Identificador fora do formato esperado.");

        foreach (var integration in hub.Projects.List(projectId).OrderBy(link => link.LinkedAt))
        {
            var item = hub.Projects.Data(integration).Items.Values.Select(stored => stored.Item)
                .FirstOrDefault(candidate => candidate.Kind == DataKinds.Issues && string.Equals(candidate.ExternalId, key, StringComparison.OrdinalIgnoreCase));
            if (item is null) continue;
            return (hub.Tickets.Compose(projectId, item.ExternalId, item.Detail?.Attachments), item);
        }
        throw TicketErrors.ItemNotSynced();
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$", RegexOptions.None, 1000)]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\s+", RegexOptions.None, 1000)]
    private static partial Regex Spaces();

    /// <summary>O hash que o ciclo registra: do que a leitura diz, sem o texto. Mudar o anexo, o método ou o modelo muda o hash.</summary>
    public static string ArtifactHash(AttachmentInsight insight) =>
        Hashing.Sha256($"{insight.AttachmentSha256}|{insight.Kind}|{insight.Method}|{insight.Provider}|{insight.Model}|{insight.Status}|{insight.Code}|{insight.Summary}");
}
