using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// F3: toda ferramenta fixa devolve texto e JSON juntos, e o JSON tem schema versionado em contracts/schemas/mcp/.
// L12: a entrada também tem contrato, a versão vai no $id e no tools/list, e o contrato só muda com versão nova.
public sealed class McpStructuredOutputTests
{
    public static IEnumerable<object[]> FixedTools() => McpCatalog.Fixed.Select(info => new object[] { info.Name });

    [Fact]
    public void Toda_ferramenta_fixa_declara_o_schema_de_saida()
    {
        var withoutSchema = McpCatalog.Fixed.Where(info => info.OutputSchema is null).Select(info => info.Name).ToList();

        Assert.True(withoutSchema.Count == 0, $"Sem outputSchema: {string.Join(", ", withoutSchema)}");
    }

    [Theory]
    [MemberData(nameof(FixedTools))]
    public void O_schema_de_saida_e_o_do_contrato(string name)
    {
        var info = McpCatalog.Fixed.Single(item => item.Name == name);

        McpContracts.AssertSchemaIsContract(name, info.OutputSchema!, info.ContractVersion);
    }

    [Theory]
    [MemberData(nameof(FixedTools))]
    public void O_schema_de_entrada_e_o_do_contrato(string name)
    {
        var info = McpCatalog.Fixed.Single(item => item.Name == name);

        McpContracts.AssertSchemaIsContract(name, info.InputSchema, info.ContractVersion, McpContracts.Input);
    }

    [Fact]
    public void Um_contrato_so_muda_com_versao_nova()
    {
        var entries = McpCatalog.Fixed
            .Select(info => new McpContracts.Entry(info.Name, info.ContractVersion, info.InputSchema, info.OutputSchema!))
            .Append(new McpContracts.Entry(McpContracts.CloudRead, CloudMcpTools.ReadContractVersion, null, CloudMcpTools.ReadSchema()))
            .ToList();

        McpContracts.AssertVersions(entries);
    }

    [Fact]
    public void As_leituras_de_nuvem_dividem_um_contrato_so()
    {
        McpContracts.AssertSchemaIsContract(McpContracts.CloudRead, CloudMcpTools.ReadSchema(), CloudMcpTools.ReadContractVersion);
    }

    [Fact]
    public void Nenhum_contrato_fica_sem_ferramenta()
    {
        var expected = McpCatalog.Fixed.SelectMany(info => new[] { McpContracts.FileName(info.Name), McpContracts.FileName(info.Name, McpContracts.Input) })
            .Append(McpContracts.FileName(McpContracts.CloudRead)).ToHashSet();
        var files = Directory.GetFiles(ContractFiles.Path_("schemas", "mcp"), "*.schema.json").Select(Path.GetFileName).ToList();

        Assert.Empty(files.Where(file => !expected.Contains(file!)));
    }

    [Theory]
    [MemberData(nameof(FixedTools))]
    public void O_schema_de_saida_e_um_objeto_fechado_com_todos_os_campos_obrigatorios(string name)
    {
        // O contrato do bootstrap é anterior a esta regra e não a cumpre inteiro; mexer nele muda o que a IDE já recebe.
        if (name == "spock_context_bootstrap") return;
        var schema = McpCatalog.Fixed.Single(item => item.Name == name).OutputSchema!;

        AssertClosed(schema, name);
    }

    // Campos acrescentados a um contrato que já existia (INT-08, INT-07): declarados e fora do required, para o JSON do contrato
    // antigo seguir válido. Um campo novo só entra aqui de propósito. O brief de spock_boot só vem em pedido de mudança ou investigação.
    private static readonly Dictionary<string, string[]> AddedLater = new()
    {
        ["search_project"] = ["endLine", "score", "channel"],
        ["spock_search_project"] = ["endLine", "score", "channel"],
        ["spock_boot"] = ["brief", "selection", "toolsConsulted", "model", "judges", "requestAttachments", "attachmentRefs", "harness", "verdicts"],
        // Versão 3 de spock_review_changes e de spock_delivery_check: o resumo do impacto do diff, só nas revisões que o gravaram.
        ["spock_delivery_check"] = ["evaluation", "impact"],
        ["spock_review_changes"] = ["impact"],
        // Versão 2 de spock_architecture_state (relatório por revisão, com confiança e ciclos): tudo é enviado sempre. Só blindSpots é obrigatório, de propósito, como em spock_impact.
        ["spock_architecture_state"] = ["confidence", "source", "origin", "fallbackReason", "graphRevision", "storeProblem", "cycles", "attention", "limitations"],
        // Versão 2 de spock_impact (a travessia): tudo é enviado sempre. Só blindSpots é obrigatório, de propósito: é a garantia da versão, e por isso o
        // JSON da versão 1 (que não o tem) deixa de valer; os demais campos são opcionais. Versão 3: attention e attentionRules só vêm quando o pedido traz
        // include "attention"; sem ele o JSON é o da versão 2. Versão 4: entryPoints só vem com include "entryPoints" ou "capabilities", e a capability de cada
        // ponto de entrada listado só com "capabilities"; sem eles o JSON é o da versão 3.
        ["spock_impact"] =
        [
            "depth", "graphRevision", "tests", "testsTotal", "cut", "stale", "distance", "strength", "pathConfidence", "route", "evidence", "candidates", "candidatesTotal", "attention",
            "attentionRules", "entryPoints", "capability"
        ]
    };

    // Um campo que falta ou um campo a mais no JSON é erro de contrato, não detalhe: nenhum objeto aceita chave desconhecida, e
    // toda chave declarada é obrigatória (o que não se aplica vai como nulo), salvo as de AddedLater.
    private static void AssertClosed(JsonNode? node, string where)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj["properties"] is JsonObject properties)
                {
                    Assert.True(obj["additionalProperties"]?.GetValue<bool>() == false, $"{where}: objeto aberto");
                    var required = obj["required"]!.AsArray().Select(item => item!.GetValue<string>()).ToHashSet();
                    var declared = properties.Select(pair => pair.Key).ToHashSet();
                    var optional = AddedLater.GetValueOrDefault(where.Split('.')[0]) ?? [];
                    Assert.True(required.IsSubsetOf(declared) && declared.Except(required).All(optional.Contains), $"{where}: required difere de properties");
                }
                foreach (var (key, value) in obj) AssertClosed(value, $"{where}.{key}");
                break;
            case JsonArray array:
                foreach (var item in array) AssertClosed(item, where);
                break;
        }
    }
}
