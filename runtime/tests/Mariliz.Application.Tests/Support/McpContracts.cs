using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Tests.Support;

// O contrato das ferramentas MCP: contracts/schemas/mcp/<ferramenta>.output.schema.json e .input.schema.json, com a versão no $id,
// e contracts/schemas/mcp/versions.json, que guarda a impressão de cada esquema na versão em que ele foi publicado.
internal static class McpContracts
{
    public const string CloudRead = "cloud_read";
    public const string Output = "output";
    public const string Input = "input";

    public static string FileName(string tool, string kind = Output) => $"{tool}.{kind}.schema.json";

    public static string Id(string tool, int version, string kind = Output) => $"https://mariliz.dev/schemas/mcp/v{version}/{FileName(tool, kind)}";

    private static bool Updating => Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1";

    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    // O schema do código com o cabeçalho que o arquivo versionado leva.
    public static string Render(string tool, JsonObject schema, int version, string kind = Output)
    {
        var copy = (JsonObject)schema.DeepClone();
        copy.Insert(0, "$schema", "https://json-schema.org/draft/2020-12/schema");
        copy.Insert(1, "$id", Id(tool, version, kind));
        return copy.ToJsonString(Pretty).ReplaceLineEndings("\n");
    }

    // A impressão do esquema sem cabeçalho: muda quando o contrato muda, não quando a versão sobe.
    public static string Fingerprint(JsonObject schema) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(schema.ToJsonString())))[..16];

    // Regenere com MARILIZ_UPDATE_GOLDEN=1 quando o schema mudar de propósito (e suba a versão: ver AssertVersions).
    public static void AssertSchemaIsContract(string tool, JsonObject schema, int version, string kind = Output)
    {
        var pretty = Render(tool, schema, version, kind);
        var path = ContractFiles.Path_("schemas", "mcp", FileName(tool, kind));
        if (Updating || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{tool}: o schema de {kind} mudou. Se foi deliberado, suba ContractVersion e regenere com MARILIZ_UPDATE_GOLDEN=1.");
    }

    public sealed record Entry(string Tool, int Version, JsonObject? InputSchema, JsonObject OutputSchema);

    /// <summary>
    /// Um contrato só muda com versão nova: a impressão gravada para a versão atual tem de bater. Versão nova (ou ferramenta nova)
    /// grava a impressão; MARILIZ_UPDATE_GOLDEN não basta para trocar o esquema sem subir a versão.
    /// </summary>
    public static void AssertVersions(IReadOnlyList<Entry> entries)
    {
        var path = ContractFiles.Path_("schemas", "mcp", "versions.json");
        var recorded = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path))!.AsObject() : [];
        var problems = new List<string>();
        var next = new JsonObject();
        foreach (var entry in entries.OrderBy(entry => entry.Tool, StringComparer.Ordinal))
        {
            var current = new JsonObject
            {
                ["version"] = entry.Version,
                ["input"] = entry.InputSchema is null ? null : Fingerprint(entry.InputSchema),
                ["output"] = Fingerprint(entry.OutputSchema)
            };
            next[entry.Tool] = current;
            if (recorded[entry.Tool] is not JsonObject before) continue;
            var version = before["version"]!.GetValue<int>();
            if (entry.Version < version) problems.Add($"{entry.Tool}: a versão {entry.Version} é menor que a publicada ({version}).");
            else if (entry.Version == version && !JsonNode.DeepEquals(before, current))
                problems.Add($"{entry.Tool}: o contrato mudou na versão {version}; suba ContractVersion para {version + 1}.");
        }

        Assert.True(problems.Count == 0, string.Join("\n", problems));
        var rendered = next.ToJsonString(Pretty).ReplaceLineEndings("\n") + "\n";
        if (Updating || !File.Exists(path) || recorded.Count != next.Count || !JsonNode.DeepEquals(recorded, next))
        {
            // Sem MARILIZ_UPDATE_GOLDEN, só ferramenta nova ou versão nova chega aqui: o arquivo acompanha.
            File.WriteAllText(path, rendered);
        }
    }

    public static void AssertValid(string tool, JsonNode? structured)
    {
        Assert.NotNull(structured);
        Assert.True(ContractFiles.IsValid(ContractFiles.Schema("mcp", FileName(tool)), structured), $"{tool}: {structured!.ToJsonString()}");
    }

    // Chama a ferramenta e confere o JSON contra o contrato; devolve a resposta inteira para o teste olhar o conteúdo.
    // As leituras de nuvem (aws_*, azure_*, gcp_*) dividem um contrato só: passe CloudRead em 'contract'.
    public static async Task<McpReply> ReplyAsync(McpTool tool, McpCall call, string? contract = null)
    {
        Assert.NotNull(tool.Reply);
        var reply = await tool.Reply!(call);
        AssertValid(contract ?? tool.Info.Name, reply.Structured);
        return reply;
    }
}
