using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Protocol;

// A resposta nunca leva a imagem, o arquivo nem o texto bruto do provedor: só a leitura já validada, com o rótulo que diz de onde ela veio.
internal sealed class AttachmentInsightRequestHandler(AttachmentInsightService service) : IRequestHandler
{
    public IReadOnlyList<string> Methods => ProtocolMethods.AttachmentInsights;

    public async Task<JsonObject> HandleAsync(string method, RequestParams p, CancellationToken ct) => method switch
    {
        ProtocolMethods.IntegrationAttachmentList => List(service.List(p.Str("projectId"), p.Str("key"))),
        ProtocolMethods.IntegrationAttachmentGet => new JsonObject
        {
            ["insight"] = service.Get(p.Str("projectId"), p.Str("key"), p.Str("attachmentId")) is { } insight ? Full(insight) : null
        },
        ProtocolMethods.IntegrationAttachmentInterpret => Result(await service.InterpretAsync(
            p.Str("projectId"), p.Str("key"), p.Str("attachmentId"), p.OptionalFlag("confirmImageUpload") ?? false, p.OptionalStr("provider"), ct)),
        _ => throw new InvalidOperationException($"Método sem tratador: {method}.")
    };

    private static JsonObject Result(InterpretResult result) => new()
    {
        ["status"] = result.Status,
        ["cached"] = result.Cached,
        ["code"] = result.Code,
        ["reason"] = result.Reason,
        ["insight"] = result.Insight is null ? null : Full(result.Insight)
    };

    private static JsonObject List(AttachmentInsightList list) => new()
    {
        ["key"] = list.Key,
        ["vision"] = new JsonObject
        {
            ["available"] = list.Vision.Available, ["provider"] = list.Vision.Provider, ["providerName"] = list.Vision.ProviderName,
            ["model"] = list.Vision.Model, ["code"] = list.Vision.Code, ["reason"] = list.Vision.Reason
        },
        ["attachments"] = new JsonArray(list.Attachments.Select(row => (JsonNode)Row(row)).ToArray())
    };

    private static JsonObject Row(AttachmentInsightRow row)
    {
        var record = row.Attachment;
        return new JsonObject
        {
            ["id"] = record.Id, ["name"] = record.Name, ["mimeType"] = record.MimeType, ["size"] = record.Size, ["state"] = record.State,
            ["code"] = record.Code, ["reason"] = record.Reason, ["sha256"] = record.Sha256,
            ["reader"] = row.Reader, ["stale"] = row.Stale,
            ["insight"] = row.Insight is null ? null : Summary(row.Insight)
        };
    }

    // A lista leva o cabeçalho e o resumo; o texto extraído e a leitura completa vêm de integration.attachment.get.
    private static JsonObject Summary(AttachmentInsight insight) => new()
    {
        ["kind"] = insight.Kind, ["basis"] = insight.Basis, ["label"] = insight.Label, ["status"] = insight.Status, ["code"] = insight.Code,
        ["reason"] = insight.Reason, ["method"] = insight.Method, ["provider"] = insight.Provider, ["model"] = insight.Model,
        ["createdAt"] = insight.CreatedAt.ToString("O", CultureInfo.InvariantCulture), ["summary"] = insight.Summary,
        ["secretsMasked"] = insight.SecretsMasked, ["chars"] = insight.Text?.Chars, ["pages"] = insight.Text?.Pages, ["truncated"] = insight.Text?.Truncated
    };

    private static JsonObject Full(AttachmentInsight insight)
    {
        var json = Summary(insight);
        json["projectId"] = insight.ProjectId;
        json["key"] = insight.Key;
        json["attachmentId"] = insight.AttachmentId;
        json["attachmentName"] = insight.AttachmentName;
        json["attachmentSha256"] = insight.AttachmentSha256;
        json["size"] = insight.Size;
        json["mimeType"] = insight.MimeType;
        json["text"] = insight.Text is null ? null : IntegrationJson.Node(insight.Text);
        json["vision"] = insight.Vision is null ? null : IntegrationJson.Node(insight.Vision);
        return json;
    }
}
