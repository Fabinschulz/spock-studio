using System.Text.Json.Nodes;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Core.Text;

namespace Mariliz.Application.Tests;

// O hash da evidência é o do texto na indexação: a conferência diz se o arquivo de agora ainda tem esse conteúdo.
public class EvidenceFreshnessTests
{
    private const string Guide = "# Guia\nTexto do guia.\n";

    private readonly MemoryProjectFiles _files = new();

    private static string HashOf(string text) => Hashing.Sha256(text);

    private static JsonObject Item(string path, string? hash, string chunk = "1") => new()
    {
        ["documentId"] = path, ["chunkId"] = path + "#" + chunk, ["filePath"] = path, ["hash"] = hash, ["score"] = 1.5, ["excerpt"] = ""
    };

    private JsonObject Result(params JsonObject[] evidence)
    {
        var result = new JsonObject { ["kind"] = "workflow", ["evidence"] = new JsonArray([.. evidence.Select(item => (JsonNode)item)]) };
        EvidenceFreshness.Apply(result, _files);
        return result;
    }

    private static string Of(JsonObject result, int at = 0) => result["evidence"]![at]!["freshness"]!.GetValue<string>();

    [Fact]
    public void Arquivo_com_o_mesmo_conteudo_da_indexacao_esta_igual()
    {
        _files.Write("docs/guia.md", Guide);

        Assert.Equal("current", Of(Result(Item("docs/guia.md", HashOf(Guide)))));
    }

    [Fact]
    public void Arquivo_editado_depois_de_indexado_mudou()
    {
        _files.Write("docs/guia.md", Guide);
        var indexed = HashOf(Guide);
        _files.Write("docs/guia.md", Guide + "Uma linha nova.\n");

        Assert.Equal("changed", Of(Result(Item("docs/guia.md", indexed))));
    }

    [Fact]
    public void Arquivo_apagado_esta_ausente()
    {
        Assert.Equal("missing", Of(Result(Item("docs/guia.md", HashOf(Guide)))));
    }

    [Fact]
    public void Todos_os_trechos_do_mesmo_arquivo_recebem_o_mesmo_estado()
    {
        _files.Write("docs/guia.md", Guide);
        var hash = HashOf(Guide);

        var result = Result(Item("docs/guia.md", hash, "a"), Item("docs/guia.md", hash, "b"), Item("docs/apagado.md", hash));

        Assert.Equal(["current", "current", "missing"], Enumerable.Range(0, 3).Select(at => Of(result, at)));
    }

    [Fact]
    public void Arquivo_que_as_regras_de_hoje_excluem_ou_que_virou_segredo_fica_sem_conferir()
    {
        _files.Write(".gitignore", "docs/ignorado.md\n");
        _files.Write("docs/ignorado.md", Guide);
        _files.Write("docs/segredo.md", "password = abcd1234efgh5678\n");
        _files.Write("docs/vazio.md", "   \n");

        var result = Result(Item("docs/ignorado.md", HashOf(Guide)), Item("docs/segredo.md", HashOf(Guide)), Item("docs/vazio.md", HashOf(Guide)));

        Assert.All(Enumerable.Range(0, 3), at => Assert.Equal("unknown", Of(result, at)));
    }

    [Fact]
    public void Documento_virtual_do_motor_nao_e_conferido_na_primeira_versao()
    {
        _files.Write("@reference/guia.md", Guide);

        var result = Result(Item("@reference/guia.md", HashOf(Guide)), Item("@decision/d-1.md", HashOf(Guide)));

        Assert.Equal(["unknown", "unknown"], Enumerable.Range(0, 2).Select(at => Of(result, at)));
    }

    [Fact]
    public void Sem_hash_valido_nunca_e_igual()
    {
        _files.Write("docs/guia.md", Guide);

        var result = Result(Item("docs/guia.md", null), Item("docs/guia.md", "abc"));

        Assert.Equal(["unknown", "unknown"], Enumerable.Range(0, 2).Select(at => Of(result, at)));
    }

    [Fact]
    public void Sem_arquivos_do_projeto_tudo_fica_sem_conferir()
    {
        var result = new JsonObject { ["evidence"] = new JsonArray(Item("docs/guia.md", HashOf(Guide))) };

        EvidenceFreshness.Apply(result, null);

        Assert.Equal("unknown", Of(result));
    }

    [Fact]
    public void Resultado_sem_evidencia_continua_intocado()
    {
        var result = new JsonObject { ["kind"] = "workflow", ["evidence"] = new JsonArray() };

        EvidenceFreshness.Apply(result, _files);

        Assert.Equal("{\"kind\":\"workflow\",\"evidence\":[]}", result.ToJsonString());
    }

    [Fact]
    public void Arquivo_cortado_no_teto_da_indexacao_compara_pelo_mesmo_corte()
    {
        var big = new string('x', KnowledgeSources.MaxChars + 5000);
        _files.Write("docs/grande.md", big);
        var indexed = HashOf(big[..KnowledgeSources.MaxChars]);

        Assert.Equal("current", Of(Result(Item("docs/grande.md", indexed))));
    }
}
