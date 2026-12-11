using System.Reflection;
using Mariliz.Application.Harness;
using Mariliz.Application.Mcp;

namespace Mariliz.Application.Tests;

// INT-04: o texto do servidor MCP e o bloco dos arquivos da equipe saem da mesma fonte, e uma ferramenta do catálogo não fica invisível.
public sealed class McpToolGuideTests
{
    private static string Block => Static("ClaudeBlock");

    private static string Cursor => Static("CursorRule");

    private static string Static(string field) =>
        (string)typeof(HarnessComposition).GetField(field, BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    private static IEnumerable<string> Tools(McpGuideTier tier) => McpToolGuide.Entries.Where(entry => entry.Tier == tier).Select(entry => entry.Name);

    [Fact]
    public void Toda_ferramenta_do_catalogo_tem_orientacao_e_toda_orientacao_aponta_para_uma_ferramenta()
    {
        var catalog = McpCatalog.Fixed.Select(info => info.Name).ToList();
        var guide = McpToolGuide.Entries.Select(entry => entry.Name).ToList();

        Assert.Empty(catalog.Except(guide));
        Assert.Empty(guide.Except(catalog));
        Assert.Equal(guide.Count, guide.Distinct(StringComparer.Ordinal).Count());
        Assert.All(McpToolGuide.Entries, entry => Assert.False(string.IsNullOrWhiteSpace(entry.When)));
    }

    [Fact]
    public void O_texto_do_servidor_cita_toda_ferramenta_do_catalogo()
    {
        var instructions = McpToolGuide.ServerInstructions();

        Assert.All(McpCatalog.Fixed, info => Assert.Contains(info.Name, instructions));
        Assert.Contains("spock://project/", instructions);
    }

    [Fact]
    public void O_bloco_da_equipe_e_a_regra_do_Cursor_citam_as_ferramentas_de_uso_espontaneo()
    {
        foreach (var text in new[] { Block, Cursor })
        {
            Assert.All(Tools(McpGuideTier.Core), name => Assert.Contains($"`{name}`", text));
            Assert.Contains("spock_boot", text);
            Assert.Contains("spock_knowledge_propose", text);
            Assert.Contains("`focus`", text);
            Assert.Contains("`development`", text);
        }
    }

    [Fact]
    public void O_bloco_nao_arrasta_as_ferramentas_de_jornada_nem_as_de_assunto()
    {
        Assert.All(Tools(McpGuideTier.Journey).Concat(Tools(McpGuideTier.Situational)), name => Assert.DoesNotContain(name, Block));
        Assert.Contains("instruções do servidor MCP", Block);
    }

    [Fact]
    public void O_bloco_continua_curto()
    {
        Assert.InRange(Block.Length, 1, 5000);
        Assert.InRange(Block.Split('\n').Length, 1, 40);
        Assert.InRange(McpToolGuide.ServerInstructions().Length, 1, 8000);
    }

    [Fact]
    public void A_unica_escrita_do_servidor_e_dita_como_proposta_nas_duas_saidas()
    {
        var instructions = McpToolGuide.ServerInstructions();

        Assert.Contains("candidato", instructions);
        Assert.Contains("candidato", Block);
        Assert.False(McpCatalog.Fixed.Single(info => info.Name == "spock_knowledge_propose").ReadOnly);
    }

    [Fact]
    public void O_texto_e_o_mesmo_em_toda_chamada_para_o_hash_do_bloco_nao_oscilar()
    {
        Assert.Equal(McpToolGuide.ServerInstructions(), McpToolGuide.ServerInstructions());
        Assert.Equal(McpToolGuide.CoreBullets(), McpToolGuide.CoreBullets());
        Assert.DoesNotContain("\r", Block);
        Assert.DoesNotContain("\r", Cursor);
    }
}
