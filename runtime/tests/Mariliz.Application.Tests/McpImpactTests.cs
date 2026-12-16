using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Engineering;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// INT-08: "quem usa X?" devolve os chamadores reais, com arquivo e linha, e diz o que a análise não cobre.
public sealed class McpImpactTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private const string Tabela = "namespace Loja.Frete;\n\npublic class Tabela\n{\n    public int Padrao => 1;\n}\n";
    private const string Fechamento = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Fechamento\n{\n    public int Total() => new Tabela().Padrao;\n}\n";
    private const string Cotacao = "using Loja.Frete;\n\nnamespace Loja.Pedidos;\n\npublic class Cotacao\n{\n    private readonly Tabela _tabela = new();\n\n    public int Valor() => _tabela.Padrao;\n}\n";
    private const string TabelaTests = "using Loja.Frete;\n\nnamespace Loja.Tests;\n\npublic class TabelaTests\n{\n    public void Padrao() { new Tabela(); }\n}\n";
    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private string Authorize() => Workspace().Authorize(_project.Root).Project!.ProjectId;

    private McpServer Server(IKnowledgeSearchRuntime? search) => new("1.2.3", new ProjectContextTools(
        Workspace, new TestFilesFactory(), new FakeClock { UtcNow = Now }, new FileTechnologyProfileStore(_project.DataDir),
        new FileDecisionStore(_project.DataDir), _project.Root, McpScope.For(_project.Root), search, _project.DataDir, _audit).Tools());

    private static JsonObject Impact(McpServer server, JsonObject arguments) =>
        McpWire.Exchange(server, McpWire.Initialize(), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ImpactTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();

    private static string TextOf(JsonObject result) => result["content"]![0]!["text"]!.GetValue<string>();

    private static JsonObject Hit(string path, string body, int line = 1) => new()
    {
        ["filePath"] = path, ["hash"] = Hashing.Sha256(body), ["heading"] = "", ["startLine"] = line, ["kind"] = "code", ["body"] = body,
        ["indexedAt"] = "2026-12-11T09:00:00+00:00"
    };

    // Um projeto em que se sabe quem usa a Tabela: Fechamento e Cotacao a usam e TabelaTests a testa.
    private FakeMap Known()
    {
        _project.Write("src/Frete/Tabela.cs", Tabela);
        _project.Write("src/Pedidos/Fechamento.cs", Fechamento);
        _project.Write("src/Pedidos/Cotacao.cs", Cotacao);
        _project.Write("tests/TabelaTests.cs", TabelaTests);
        return new FakeMap
        {
            Definitions = { ["tabela"] = [("src/Frete/Tabela.cs", 3, "Tabela")] },
            Dependents =
            {
                ["src/Frete/Tabela.cs"] = ([("tests/TabelaTests.cs", "tests"), ("src/Pedidos/Fechamento.cs", "uses"), ("src/Pedidos/Cotacao.cs", "uses")], false)
            }
        };
    }

    [Fact]
    public void Quem_usa_um_nome_devolve_os_chamadores_com_arquivo_e_linha_e_os_testes_por_ultimo()
    {
        Authorize();

        var result = Impact(Server(Known()), new JsonObject { ["target"] = "Tabela" });

        Assert.False(result["isError"]!.GetValue<bool>());
        var structured = result["structuredContent"]!;
        Assert.Equal("symbol", structured["mode"]!.GetValue<string>());
        var definition = Assert.Single(structured["definitions"]!.AsArray())!;
        Assert.Equal(("src/Frete/Tabela.cs", 3), (definition["path"]!.GetValue<string>(), definition["line"]!.GetValue<int>()));
        var dependents = structured["dependents"]!.AsArray().Select(item => item!).ToList();
        Assert.Equal(["src/Pedidos/Cotacao.cs", "src/Pedidos/Fechamento.cs", "tests/TabelaTests.cs"], dependents.Select(item => item["path"]!.GetValue<string>()));
        Assert.Equal(["uses", "uses", "tests"], dependents.Select(item => item["kind"]!.GetValue<string>()));
        var closing = dependents[1]["lines"]!.AsArray().Single()!;
        Assert.Equal(7, closing["line"]!.GetValue<int>());
        Assert.Equal("public int Total() => new Tabela().Padrao;", closing["text"]!.GetValue<string>());
        Assert.Equal(7, dependents[0]["lines"]![0]!["line"]!.GetValue<int>());
        Assert.Equal(3, structured["total"]!.GetValue<int>());
        Assert.False(structured["truncated"]!.GetValue<bool>());
        var text = TextOf(result);
        Assert.Contains("src/Pedidos/Fechamento.cs [uses]", text);
        Assert.Contains("L7: public int Total() => new Tabela().Padrao;", text);
        Assert.Contains("Declarado em: src/Frete/Tabela.cs:3", text);
    }

    [Fact]
    public void O_proprio_arquivo_que_declara_o_nome_nao_entra_como_dependente()
    {
        Authorize();
        var map = Known();
        map.Dependents["src/Frete/Tabela.cs"] = ([("src/Frete/Tabela.cs", "uses"), ("src/Pedidos/Fechamento.cs", "uses")], false);

        var paths = Impact(Server(map), new JsonObject { ["target"] = "Tabela" })["structuredContent"]!["dependents"]!.AsArray()
            .Select(item => item!["path"]!.GetValue<string>()).ToList();

        Assert.Equal(["src/Pedidos/Fechamento.cs"], paths);
    }

    [Fact]
    public void Um_arquivo_como_alvo_acha_as_linhas_pelo_nome_dele()
    {
        Authorize();

        var structured = Impact(Server(Known()), new JsonObject { ["target"] = "./src/Frete/Tabela.cs" })["structuredContent"]!;

        Assert.Equal("file", structured["mode"]!.GetValue<string>());
        Assert.Equal("src/Frete/Tabela.cs", structured["definitions"]![0]!["path"]!.GetValue<string>());
        Assert.Equal(3, structured["dependents"]!.AsArray().Count);
        Assert.Contains("Tabela", structured["dependents"]![0]!["lines"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public void Nome_que_ninguem_declara_diz_que_nao_achou_e_manda_buscar_por_texto()
    {
        Authorize();

        var result = Impact(Server(Known()), new JsonObject { ["target"] = "Inexistente" });

        var structured = result["structuredContent"]!;
        Assert.Equal("none", structured["mode"]!.GetValue<string>());
        Assert.True(structured["indexed"]!.GetValue<bool>());
        Assert.Empty(structured["dependents"]!.AsArray());
        Assert.Contains("search_project", TextOf(result));
    }

    [Fact]
    public void Arquivo_que_nao_existe_ou_saiu_das_regras_nao_vira_alvo()
    {
        Authorize();
        _project.Write(".gitignore", "segredos/\n");
        _project.Write("segredos/chave.cs", Tabela);

        foreach (var target in new[] { "src/Nada/Mesmo.cs", "segredos/chave.cs" })
        {
            var structured = Impact(Server(Known()), new JsonObject { ["target"] = target })["structuredContent"]!;
            Assert.Equal("none", structured["mode"]!.GetValue<string>());
            Assert.Empty(structured["definitions"]!.AsArray());
            Assert.Contains("não existe no projeto", structured["limitations"]![0]!.GetValue<string>());
        }
    }

    [Fact]
    public void Sem_indice_diz_que_nao_ha_mapa()
    {
        Authorize();

        var structured = Impact(Server(new FakeMap { Indexed = false }), new JsonObject { ["target"] = "Tabela" })["structuredContent"]!;

        Assert.False(structured["indexed"]!.GetValue<bool>());
        Assert.Equal("none", structured["mode"]!.GetValue<string>());
        Assert.Contains("ainda não foi montado", structured["limitations"]![0]!.GetValue<string>());
    }

    [Fact]
    public void Dependente_que_saiu_das_regras_de_agora_fica_de_fora_e_e_contado()
    {
        Authorize();
        var map = Known();
        _project.Write(".gitignore", "interno/\n");
        _project.Write("interno/Usa.cs", Fechamento);
        _project.Write("docs/chave.md", "Tabela com ghp_abcdefghijklmnopqrstuvwxyz0123456789\n");
        map.Dependents["src/Frete/Tabela.cs"] = ([("interno/Usa.cs", "uses"), ("docs/chave.md", "uses"), ("src/Apagado.cs", "uses"), ("src/Pedidos/Fechamento.cs", "uses")], false);

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela" });

        var structured = result["structuredContent"]!;
        Assert.Equal(["src/Pedidos/Fechamento.cs"], structured["dependents"]!.AsArray().Select(item => item!["path"]!.GetValue<string>()));
        Assert.Equal(3, structured["withheld"]!.GetValue<int>());
        var everything = structured.ToJsonString() + TextOf(result);
        foreach (var hidden in new[] { "interno/Usa.cs", "chave.md", "Apagado", "ghp_" }) Assert.DoesNotContain(hidden, everything);
    }

    [Fact]
    public void O_limite_corta_a_lista_e_o_total_diz_quantos_havia()
    {
        Authorize();

        var structured = Impact(Server(Known()), new JsonObject { ["target"] = "Tabela", ["limit"] = 1 })["structuredContent"]!;

        Assert.Single(structured["dependents"]!.AsArray());
        Assert.Equal(3, structured["total"]!.GetValue<int>());
        Assert.True(structured["truncated"]!.GetValue<bool>());
    }

    [Fact]
    public void A_resposta_tem_orcamento_proprio_e_os_limites_sempre_saem()
    {
        Authorize();
        var map = Known();
        var many = Enumerable.Range(0, 30).Select(n => $"src/Muitos/Usa{n:00}.cs").ToList();
        var line = "    var t = new Tabela(); // " + new string('x', 400) + "\n";
        foreach (var path in many) _project.Write(path, "namespace Loja;\npublic class X\n{\n" + line + line + line + line + "}\n");
        map.Dependents["src/Frete/Tabela.cs"] = ([.. many.Select(path => (path, "uses"))], true);

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela", ["limit"] = 30 });

        var text = TextOf(result);
        var structured = result["structuredContent"]!;
        Assert.True(text.Length <= ImpactTool.MaxChars + 200, $"{text.Length} caracteres");
        Assert.True(structured["truncated"]!.GetValue<bool>());
        Assert.Equal(30, structured["total"]!.GetValue<int>());
        Assert.True(structured["dependents"]!.AsArray().Count < 30);
        Assert.Contains("## Limites", text);
        Assert.Contains("há mais do que a lista mostra", text);
        Assert.All(structured["dependents"]!.AsArray().SelectMany(item => item!["lines"]!.AsArray()), line => Assert.True(line!["text"]!.GetValue<string>().Length <= 163));
    }

    [Fact]
    public void Diz_o_que_a_analise_nao_cobre_mesmo_quando_acha_dependentes()
    {
        Authorize();

        var limits = Impact(Server(Known()), new JsonObject { ["target"] = "Tabela" })["structuredContent"]!["limitations"]!.AsArray()
            .Select(item => item!.GetValue<string>()).ToList();

        Assert.Contains(limits, item => item.Contains("reflexão") && item.Contains("aproximação"));
        Assert.Contains(limits, item => item.Contains("palavra inteira") && item.Contains("até 3"));
    }

    [Fact]
    public void Sem_dependente_no_mapa_nao_diz_que_ninguem_usa()
    {
        Authorize();
        var map = Known();
        map.Dependents["src/Frete/Tabela.cs"] = ([], false);

        var result = Impact(Server(map), new JsonObject { ["target"] = "Tabela" });

        Assert.Empty(result["structuredContent"]!["dependents"]!.AsArray());
        Assert.Contains("Isso não prova que ninguém usa", TextOf(result));
        Assert.Contains("Nenhum arquivo dependente achado", TextOf(result));
    }

    [Fact]
    public void Linguagem_que_o_mapa_nao_le_so_traz_mencoes_e_avisa()
    {
        Authorize();
        var go = "package frete\n\nfunc Tabela() int { return 1 }\n";
        var caller = "package pedidos\n\nfunc Total() int {\n\treturn frete.Tabela()\n}\n";
        _project.Write("frete/tabela.go", go);
        _project.Write("pedidos/total.go", caller);
        var map = new FakeMap { Definitions = { ["tabela"] = [("frete/tabela.go", 3, "Tabela")] }, Dependents = { ["frete/tabela.go"] = ([], false) } };
        map.Hits.Add(Hit("pedidos/total.go", caller, 1));

        var structured = Impact(Server(map), new JsonObject { ["target"] = "Tabela" })["structuredContent"]!;

        var mention = Assert.Single(structured["dependents"]!.AsArray())!;
        Assert.Equal(("pedidos/total.go", "mention"), (mention["path"]!.GetValue<string>(), mention["kind"]!.GetValue<string>()));
        Assert.Equal(4, mention["lines"]![0]!["line"]!.GetValue<int>());
        var limits = structured["limitations"]!.AsArray().Select(item => item!.GetValue<string>()).ToList();
        Assert.Contains(limits, item => item.Contains(".go") && item.Contains("só aparecem as menções"));
        Assert.Contains(limits, item => item.Contains("'mention'"));
    }

    [Fact]
    public void Mencao_de_arquivo_que_mudou_depois_da_indexacao_fica_de_fora()
    {
        Authorize();
        var map = Known();
        map.Dependents["src/Frete/Tabela.cs"] = ([], false);
        _project.Write("docs/frete.md", "# Frete\n\nA Tabela mudou depois.\n");
        map.Hits.Add(Hit("docs/frete.md", "# Frete\n\nA Tabela antiga.\n"));

        var structured = Impact(Server(map), new JsonObject { ["target"] = "Tabela" })["structuredContent"]!;

        Assert.Empty(structured["dependents"]!.AsArray());
        Assert.Contains(structured["limitations"]!.AsArray(), item => item!.GetValue<string>().Contains("mudaram depois da indexação"));
    }

    [Fact]
    public void So_le_o_projeto_e_a_trilha_guarda_os_arquivos_sem_o_alvo()
    {
        var projectId = Authorize();
        var map = Known();
        var before = _project.Fingerprint();

        Impact(Server(map), new JsonObject { ["target"] = "Tabela" });

        Assert.Equal(before, _project.Fingerprint());
        Assert.True(ImpactTool.Info.ReadOnly);
        var (action, detail) = Assert.Single(_audit.Entries);
        Assert.Equal(ProjectContextTools.ReadAction, action);
        Assert.Contains("src/Pedidos/Fechamento.cs", detail);
        Assert.Contains(projectId, detail);
        Assert.DoesNotContain("\"Tabela\"", detail);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"target":"   "}""")]
    [InlineData("""{"target":"../fora/Segredo.cs"}""")]
    [InlineData("""{"target":"C:/Windows/system.ini"}""")]
    [InlineData("""{"target":"Tabela; DROP TABLE"}""")]
    [InlineData("""{"target":"Tabela","limit":31}""")]
    public void Pedido_invalido_volta_como_erro_da_ferramenta(string arguments)
    {
        Authorize();

        var result = Impact(Server(Known()), JsonNode.Parse(arguments)!.AsObject());

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("INVALID_ARGUMENT", TextOf(result));
    }

    [Fact]
    public void Sem_runtime_de_busca_diz_que_nao_esta_disponivel()
    {
        Authorize();

        var result = Impact(Server(null), new JsonObject { ["target"] = "Tabela" });

        Assert.True(result["isError"]!.GetValue<bool>());
        Assert.Contains("não está disponível", TextOf(result));
    }

    [Fact]
    public void O_contrato_do_schema_e_a_entrada_do_guia_existem()
    {
        McpContracts.AssertSchemaIsContract(ImpactTool.Name, ImpactTool.Info.OutputSchema!, ImpactTool.Info.ContractVersion);
        Assert.Contains(McpToolGuide.Entries, entry => entry.Name == ImpactTool.Name && entry.Tier == McpGuideTier.Core);
    }

    // De ponta a ponta: o índice que o Python do aplicativo monta é o que o mapa lê, e a pergunta "quem usa a Tabela?" acha os chamadores.
    [Fact]
    public async Task Com_o_indice_de_verdade_quem_usa_a_tabela_acha_os_chamadores_e_nao_so_a_definicao()
    {
        _project.Write("src/Frete/Tabela.cs", Tabela);
        _project.Write("src/Pedidos/Fechamento.cs", Fechamento);
        _project.Write("src/Pedidos/Cotacao.cs", Cotacao);
        _project.Write("tests/TabelaTests.cs", TabelaTests);
        _project.Write("src/Relatorios/Resumo.cs", "namespace Loja.Relatorios;\n\npublic class Resumo\n{\n    public string Texto => \"sem relacao\";\n}\n");
        _project.Write("docs/frete.md", "# Frete\n\nO calculo fica na Tabela de frete.\n");
        var projectId = Authorize();
        var runtime = new LoopbackAiRuntime();
        try
        {
            var sources = new JsonArray(KnowledgeSources.Select(new TestFilesFactory().Open(_project.Root), new Dictionary<string, string>())
                .Select(source => (JsonNode)new JsonObject { ["path"] = source.Path, ["hash"] = source.Hash, ["text"] = source.Text }).ToArray());
            await runtime.PreviewContextAsync(new JsonObject
            {
                ["schema"] = "ai.context.preview.v1",
                ["projectId"] = projectId,
                ["goal"] = "frete",
                ["context"] = new JsonObject { ["stacks"] = new JsonArray(), ["knowledgeRoot"] = _project.DataDir, ["sources"] = sources }
            }, CancellationToken.None);

            var result = Impact(Server(runtime), new JsonObject { ["target"] = "Tabela" });

            Assert.False(result["isError"]!.GetValue<bool>(), TextOf(result));
            var structured = result["structuredContent"]!;
            Assert.Equal("symbol", structured["mode"]!.GetValue<string>());
            Assert.Equal("src/Frete/Tabela.cs", structured["definitions"]![0]!["path"]!.GetValue<string>());
            var byPath = structured["dependents"]!.AsArray().ToDictionary(item => item!["path"]!.GetValue<string>(), item => item!);
            Assert.Equal(7, byPath["src/Pedidos/Fechamento.cs"]["lines"]![0]!["line"]!.GetValue<int>());
            Assert.Equal(7, byPath["src/Pedidos/Cotacao.cs"]["lines"]![0]!["line"]!.GetValue<int>());
            Assert.Equal("tests", byPath["tests/TabelaTests.cs"]["kind"]!.GetValue<string>());
            Assert.DoesNotContain("src/Relatorios/Resumo.cs", byPath.Keys);
            Assert.DoesNotContain("src/Frete/Tabela.cs", byPath.Keys);

            var file = Impact(Server(runtime), new JsonObject { ["target"] = "src/Frete/Tabela.cs" })["structuredContent"]!;
            Assert.Equal("file", file["mode"]!.GetValue<string>());
            Assert.Contains("src/Pedidos/Fechamento.cs", file["dependents"]!.AsArray().Select(item => item!["path"]!.GetValue<string>()));
        }
        finally
        {
            await runtime.ShutdownAsync();
        }
    }

    // O mapa e a busca, como o Python os responde; cada teste monta só o que a pergunta usa.
    private sealed class FakeMap : IKnowledgeSearchRuntime
    {
        public bool Indexed { get; init; } = true;
        public Dictionary<string, List<(string Path, int Line, string Heading)>> Definitions { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, (List<(string Path, string Kind)> Items, bool Cut)> Dependents { get; } = new(StringComparer.Ordinal);
        public List<JsonObject> Hits { get; } = [];

        public Task<JsonObject> SearchKnowledgeAsync(JsonObject request, CancellationToken ct)
        {
            var reply = new JsonObject { ["schema"] = "ai.knowledge.search.ack.v1", ["indexed"] = Indexed, ["hits"] = new JsonArray() };
            if (request["graph"] is not JsonObject graph)
            {
                reply["hits"] = new JsonArray(Hits.Select(hit => (JsonNode)hit.DeepClone()).ToArray());
                return Task.FromResult(reply);
            }
            var paths = graph["paths"]?.AsArray().Select(item => item!.GetValue<string>()).ToList() ?? [];
            reply["graph"] = graph["op"]!.GetValue<string>() switch
            {
                "definitions" => new JsonObject
                {
                    ["definitions"] = new JsonArray(paths.SelectMany(name => Definitions.GetValueOrDefault(name) ?? []).Select(item => (JsonNode)new JsonObject
                    {
                        ["path"] = item.Path, ["line"] = item.Line, ["heading"] = item.Heading, ["indexedAt"] = "2026-12-11T09:00:00+00:00"
                    }).ToArray())
                },
                "dependents" => new JsonObject
                {
                    ["dependents"] = new JsonObject(paths.Where(Dependents.ContainsKey).Select(path => KeyValuePair.Create(path, (JsonNode?)new JsonObject
                    {
                        ["dependents"] = new JsonArray(Dependents[path].Items.Select(item => (JsonNode)new JsonObject { ["path"] = item.Path, ["kind"] = item.Kind }).ToArray()),
                        ["cut"] = Dependents[path].Cut
                    })))
                },
                "depends" => new JsonObject { ["depends"] = new JsonObject() },
                _ => new JsonObject { ["relations"] = new JsonObject(), ["files"] = 0 }
            };
            return Task.FromResult(reply);
        }
    }
}
