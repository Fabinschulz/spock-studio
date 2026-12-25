using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Scaffold;

namespace Mariliz.Application.Tests;

// O que o contrato diz antes da primeira tela: o identificador que toda leitura exige e a API não lista, os códigos que viram rótulo, os endereços
// sem mistura de idiomas e as peças que o esqueleto traz prontas.
public sealed class ScaffoldPiecesTests
{
    private static JsonObject Operation(params (string Name, string In, bool Required)[] parameters) => new()
    {
        ["parameters"] = new JsonArray([.. parameters.Select(parameter => (JsonNode)new JsonObject { ["name"] = parameter.Name, ["in"] = parameter.In, ["required"] = parameter.Required })]),
        ["responses"] = new JsonObject { ["200"] = new JsonObject { ["description"] = "ok" } }
    };

    private static string Contract(params (string Path, JsonObject Get)[] reads)
    {
        var paths = new JsonObject();
        foreach (var (path, get) in reads) paths[path] = new JsonObject { ["get"] = get };
        return new JsonObject { ["openapi"] = "3.0.4", ["paths"] = paths }.ToJsonString();
    }

    private static (string, string, bool) Tenant => ("tenantId", "query", true);

    [Fact]
    public void O_identificador_exigido_pelas_leituras_e_sem_rota_que_o_liste_e_o_contexto()
    {
        var context = OpenApiSurface.RequiredContext(Contract(
            ("/api/orders", Operation(Tenant)), ("/api/orders/{id}", Operation(("id", "path", true), Tenant)), ("/api/products", Operation(Tenant))));

        Assert.Equal("tenantId", context?.Parameter);
        Assert.Equal(2, context?.Resources.Count);
    }

    [Fact]
    public void Com_rota_que_lista_os_valores_ou_parametro_opcional_nao_ha_contexto()
    {
        Assert.Null(OpenApiSurface.RequiredContext(Contract(("/api/orders", Operation(Tenant)), ("/api/products", Operation(Tenant)), ("/api/tenants", Operation()))));
        Assert.Null(OpenApiSurface.RequiredContext(Contract(("/api/orders", Operation(("tenantId", "query", false))), ("/api/products", Operation(("tenantId", "query", false))))));
        Assert.Null(OpenApiSurface.RequiredContext(Contract(("/api/orders/{orderId}", Operation(("orderId", "path", true))), ("/api/products", Operation()))));
        Assert.Null(OpenApiSurface.RequiredContext(null));
    }

    [Fact]
    public void Os_codigos_saem_dos_enums_de_texto_sem_a_direcao_da_ordenacao()
    {
        const string contract = """
            {"openapi": "3.0.4", "paths": {"/a": {"get": {"parameters": [{"name": "order", "in": "query", "schema": {"type": "string", "enum": ["asc", "desc"]}}]}}},
             "components": {"schemas": {"Reason": {"type": "string", "enum": ["SKU_NOT_LINKED", "OUT_OF_STOCK"]}, "Level": {"type": "integer", "enum": [1, 2]},
              "Order": {"type": "object", "properties": {"state": {"type": "string", "enum": ["Active", "OUT_OF_STOCK"]}, "sort": {"type": "string", "enum": ["name"]}}}}}}
            """;

        Assert.Equal(["SKU_NOT_LINKED", "OUT_OF_STOCK", "Active"], OpenApiSurface.Codes(contract));
        Assert.Empty(OpenApiSurface.Codes(null));
    }

    [Theory]
    [InlineData("tenantId", "Tenant")]
    [InlineData("companyId", "Empresa")]
    [InlineData("organization_id", "Organização")]
    [InlineData("costCenterId", "Cost center")]
    public void O_nome_do_contexto_e_o_que_a_pessoa_le(string parameter, string label) => Assert.Equal(label, ScaffoldContext.Label(parameter));

    [Fact]
    public void Nome_em_ingles_dentro_de_area_em_portugues_nao_vira_endereco_misturado()
    {
        static ResourceSignal Signal(string name, string area) => new(name, Create: true, Update: true, Delete: true, Fields: 4, Filters: 1, Paginated: true, Area: area);
        var layout = InterfaceLayoutAnalyzer.Analyze(new InterfaceSignals(
            [Signal("catalog", "Catálogo"), Signal("tenants", "Operação do tenant"), Signal("onboarding", "Operação do tenant"), Signal("Pedidos", "Vendas")],
            ["Catálogo", "Operação do tenant", "Vendas"], 1, true, false, false, false, false, false, 12));

        var routes = layout.Resources.ToDictionary(resource => resource.Name, resource => resource.Route);

        Assert.Equal("/catalogo", routes["catalog"]);
        Assert.Equal("/tenants", routes["tenants"]);
        // Fora do glossário não dá para saber o idioma: fica sob a área, como antes.
        Assert.Equal("/operacao-do-tenant/onboarding", routes["onboarding"]);
        Assert.Equal("/vendas/pedidos", routes["Pedidos"]);
    }

    [Fact]
    public void As_pecas_prontas_trazem_os_rotulos_so_quando_o_contrato_tem_codigos()
    {
        var without = ScaffoldPieces.Files([]).Select(file => file.File).ToList();
        var with = ScaffoldPieces.Files(["SKU_NOT_LINKED"]).ToDictionary(file => file.File, file => file.Content);

        Assert.Equal([ScaffoldPieces.ListParamsFile, ScaffoldPieces.ListTableFile, ScaffoldPieces.FilterBarFile], without.Take(3));
        Assert.Contains(ScaffoldScreens.ConfirmDialogFile, without);
        Assert.DoesNotContain(ScaffoldPieces.CodeLabelsFile, without);
        Assert.Contains("'SKU_NOT_LINKED': '',", with[ScaffoldPieces.CodeLabelsFile]);
    }

    // Traço no lugar de dado e cor solta reprovam o teste de tema do projeto gerado: as peças do motor passam por ele.
    [Fact]
    public void As_pecas_e_o_contexto_saem_sem_travessao_e_sem_cor_solta()
    {
        var files = ScaffoldPieces.Files(["SKU_NOT_LINKED"]).Concat(ScaffoldContext.Files(new ScaffoldContextParameter("tenantId", "Tenant", ["orders"])));

        Assert.All(files, file =>
        {
            Assert.DoesNotContain('\u2014', file.Content);
            Assert.DoesNotContain('\u2013', file.Content);
            Assert.DoesNotMatch("#[0-9a-fA-F]{6}\\b|rgba?\\(", file.Content);
        });
    }
}
