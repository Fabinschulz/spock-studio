using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Tests.Support;

// O contrato de saída das ferramentas MCP: contracts/schemas/mcp/<ferramenta>.output.schema.json.
internal static class McpContracts
{
    public const string CloudRead = "cloud_read";

    public static string FileName(string tool) => $"{tool}.output.schema.json";

    public static string Id(string tool) => $"https://mariliz.dev/schemas/mcp/{FileName(tool)}";

    // O schema do código com o cabeçalho que o arquivo versionado leva.
    public static string Render(string tool, JsonObject schema)
    {
        var copy = (JsonObject)schema.DeepClone();
        copy.Insert(0, "$schema", "https://json-schema.org/draft/2020-12/schema");
        copy.Insert(1, "$id", Id(tool));
        return copy.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
    }

    // Regenere com MARILIZ_UPDATE_GOLDEN=1 quando o schema mudar de propósito.
    public static void AssertSchemaIsContract(string tool, JsonObject schema)
    {
        var pretty = Render(tool, schema);
        var path = ContractFiles.Path_("schemas", "mcp", FileName(tool));
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{tool}: o schema de saída mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1.");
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
