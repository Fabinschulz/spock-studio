using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Só o id do gateway allowlisted, nunca uma URL. Arquivo ilegível = sem escolha (volta ao padrão do catálogo).
public sealed class FileCompatibleGatewayStore(string dataRoot) : IModelCompatibleGatewayStore
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "models", ModelProviders.Compatible.Id, "gateway.json");

    public string? Read()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath)) return null;
            try
            {
                var id = (JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject)?["gateway"]?.GetValue<string>();
                return ModelCompatibleGateways.Find(id)?.Id;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
            {
                return null;
            }
        }
    }

    public void Write(string gateway)
    {
        lock (_gate)
        {
            if (ModelCompatibleGateways.Find(gateway) is null)
                throw new InvalidOperationException("Gateway OpenAI-compatible fora da allowlist.");
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFile.Write(FilePath, new JsonObject { ["gateway"] = gateway }.ToJsonString());
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (File.Exists(FilePath)) File.Delete(FilePath);
            var temp = FilePath + ".tmp";
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
