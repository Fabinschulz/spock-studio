using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Models.Local;
using Mariliz.Application.Persistence;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Local;

public sealed class FileLocalAiPolicyStore(string dataRoot) : ILocalAiPolicyStore
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "local-ai", "policy.json");

    public string ReadProfile()
    {
        lock (_gate)
        {
            if (!File.Exists(FilePath)) return LocalAiProfiles.Default.Id;
            try
            {
                var id = (JsonNode.Parse(File.ReadAllText(FilePath)) as JsonObject)?["profile"]?.GetValue<string>();
                return LocalAiProfiles.Find(id).Id;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                       or InvalidOperationException or FormatException)
            {
                return LocalAiProfiles.Default.Id;
            }
        }
    }

    public void WriteProfile(string profile)
    {
        lock (_gate)
        {
            var id = LocalAiProfiles.Find(profile).Id;
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            AtomicFile.Write(FilePath, new JsonObject { ["profile"] = id }.ToJsonString());
        }
    }
}
