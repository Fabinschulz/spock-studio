using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Mcp;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure.Mcp;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O agente dispara a revisão simples pela ferramenta. Ela grava o relatório na pasta de dados e não muda o projeto.
public sealed class ReviewChangesTests : IDisposable
{
    private static readonly string Token = "ghp_" + new string('q', 36);
    private readonly TempProject _project = new();
    private readonly MemoryAudit _audit = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;
    private readonly FileReviewStore _store;

    public ReviewChangesTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
        _store = new FileReviewStore(_project.DataDir);
    }

    public void Dispose() => _project.Dispose();

    private McpServer Server() => new("1.2.3", new ReviewChangesTool(
        () => _workspace,
        authorizer => new CodeReviewService(authorizer, new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory()), _store, new SystemClock(), new TestFilesFactory(), _audit),
        _project.Root, McpScope.Of(_projectId)).Tools(), _audit);

    private McpServer Server(IKnowledgeSearchRuntime index) => new("1.2.3", new ReviewChangesTool(
        () => _workspace,
        authorizer => new CodeReviewService(authorizer, new GitChangeReader(new SystemProcessRunner(), new TestFilesFactory()), _store, new SystemClock(), new TestFilesFactory(), _audit,
            structure: new ProjectStructureMap(index, _project.DataDir)),
        _project.Root, McpScope.Of(_projectId)).Tools(), _audit);

    private JsonObject Call(IKnowledgeSearchRuntime index) => McpWire.Exchange(Server(index), McpWire.Initialize(client: "cursor"), McpWire.Initialized,
        McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ReviewChangesTool.Name, ["arguments"] = new JsonObject() }))[^1]["result"]!.AsObject();

    private JsonObject Call() => McpWire.Exchange(Server(), McpWire.Initialize(client: "cursor"), McpWire.Initialized,
        McpWire.Request(1, "tools/call", new JsonObject { ["name"] = ReviewChangesTool.Name, ["arguments"] = new JsonObject() }))[^1]["result"]!.AsObject();

    [Fact]
    public void A_ferramenta_reprova_a_credencial_e_grava_a_revisao_sem_o_valor()
    {
        _project.Git("init", "-b", "main");
        _project.Write("README.md", "oi\n");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _project.Write("src/segredo.ts", "export const token = \"" + Token + "\";\n");
        var before = _project.Fingerprint();

        var result = Call();
        var structured = result["structuredContent"]!;
        McpContracts.AssertValid(ReviewChangesTool.Name, structured);

        Assert.Equal("rejected", structured["verdict"]!.GetValue<string>());
        Assert.True(structured["blocking"]!.GetValue<int>() >= 1);
        Assert.Contains(structured["findings"]!.AsArray(), finding => finding!["ruleId"]!.GetValue<string>() == "QR-SEC-001");
        Assert.Contains("rejected", result["content"]![0]!["text"]!.GetValue<string>());
        Assert.DoesNotContain(Token, result.ToJsonString());
        // Esta revisão nunca usa modelo: a conformidade com o Harness é dita como não verificada, não omitida.
        Assert.Equal("not_checked", structured["conformance"]!["state"]!.GetValue<string>());
        Assert.Contains("Conformidade com o Harness: não verificada", result["content"]![0]!["text"]!.GetValue<string>());
        Assert.Contains("nunca bloqueia o veredito", structured["conformance"]!["notice"]!.GetValue<string>());
        Assert.Equal(before, _project.Fingerprint());
        Assert.NotEmpty(_store.List(_projectId));
    }

    [Fact]
    public void O_schema_de_saida_e_o_do_contrato() =>
        McpContracts.AssertSchemaIsContract(ReviewChangesTool.Name, ReviewChangesTool.Info.OutputSchema!, ReviewChangesTool.Info.ContractVersion);

    [Fact]
    public void Sem_git_o_veredito_e_nao_executada()
    {
        var structured = Call()["structuredContent"]!;
        McpContracts.AssertValid(ReviewChangesTool.Name, structured);

        Assert.Equal("not_run", structured["verdict"]!.GetValue<string>());
        Assert.Equal("REVIEW_NOT_A_REPOSITORY", structured["error"]!.GetValue<string>());
        Assert.Empty(structured["findings"]!.AsArray());
        Assert.Null(structured["conformance"]);
    }

    [Fact]
    public void Com_o_mapa_a_resposta_traz_o_impacto_com_o_teste_direto_os_pontos_cegos_e_o_veredito_e_o_de_sempre()
    {
        _project.Git("init", "-b", "main");
        _project.Write("src/frete.js", "export const calcular = (v) => v * 2;\n");
        _project.Write("src/pedido.js", "import { calcular } from './frete';\nexport const total = (v) => calcular(v) + 1;\n");
        _project.Write("src/taxa.js", "import { calcular } from './frete';\nexport const taxa = calcular(1);\n");
        _project.Write("src/pedido.test.js", "import { total } from './pedido';\ntotal(1);\n");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        _project.Write("src/frete.js", "export const calcular = (v) => v * 3;\n");
        var map = new FakeMap();
        map.Dependents["src/frete.js"] = ([("src/pedido.js", "imports"), ("src/taxa.js", "imports")], false);
        map.Dependents["src/pedido.js"] = ([("src/pedido.test.js", "tests")], false);

        var withMap = Call(map);
        var structured = withMap["structuredContent"]!;
        McpContracts.AssertValid(ReviewChangesTool.Name, structured);

        var impact = structured["impact"]!;
        Assert.Equal(ReviewImpactStates.Read, impact["state"]!.GetValue<string>());
        Assert.Equal(["src/taxa.js"], impact["withoutTestPaths"]!.AsArray().Select(path => path!.GetValue<string>()));
        var direct = impact["dependents"]!.AsArray().Single(item => item!["path"]!.GetValue<string>() == "src/pedido.js")!;
        Assert.Equal((1, "strong", DependentTestStates.Direct), (direct["distance"]!.GetValue<int>(), direct["strength"]!.GetValue<string>(), direct["test"]!.GetValue<string>()));
        Assert.Equal(["src/frete.js", "src/pedido.js"], direct["route"]!.AsArray().Select(path => path!.GetValue<string>()));
        Assert.NotEmpty(impact["blindSpots"]!.AsArray());
        Assert.Contains("Impacto: 2 dependente(s)", withMap["content"]![0]!["text"]!.GetValue<string>(), StringComparison.Ordinal);

        // Sem o mapa o veredito é o mesmo, e o contrato sem o campo opcional continua valendo.
        var withoutMap = Call();
        Assert.Equal(structured["verdict"]!.GetValue<string>(), withoutMap["structuredContent"]!["verdict"]!.GetValue<string>());
        var older = withoutMap["structuredContent"]!.DeepClone();
        older.AsObject().Remove("impact");
        McpContracts.AssertValid(ReviewChangesTool.Name, older);
    }
}
