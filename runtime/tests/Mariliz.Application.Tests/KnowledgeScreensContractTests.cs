using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Engineering;
using Mariliz.Application.Protocol;
using Mariliz.Application.Registry;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Discovery;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// As telas de revisão do registro e da biblioteca leem estas respostas no Zod. Os identificadores, o nome e o projeto mudam a cada
// execução; a fixture os troca por valores estáveis, e o resto (campos, estados, atualidade, achados) é o que o motor devolve de fato.
public class KnowledgeScreensContractTests : IDisposable
{
    private readonly IntegrationHarness _harness = new();
    private readonly Dictionary<string, string> _stable = [];
    private readonly EngineSession _session;
    private readonly string _frete;

    public KnowledgeScreensContractTests()
    {
        var files = new LocalProjectFilesFactory();
        var registry = new FileKnowledgeStore(_harness.DataDir);
        var shared = new FileSharedKnowledgeStore(_harness.DataDir);
        var profiles = new Profiles();
        profiles.Set(_harness.ProjectId, "dotnet", "react");
        profiles.Set(_harness.OtherProjectId, "dotnet");
        var knowledge = new KnowledgeRegistryService(_harness.Workspace, registry, files, _harness.Audit, _harness.Clock);
        var library = new SharedKnowledgeService(_harness.Workspace, shared, registry, profiles, new ProjectIdentityReader(_harness.Workspace, files), _harness.Audit, _harness.Clock);
        var repository = new KnowledgeRepositoryService(_harness.Workspace, registry, files, _ => new ProjectIdentity([], []), knowledge, _harness.Audit);
        _session = new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub, knowledgeRegistry: knowledge, knowledgeRepository: repository, sharedKnowledge: library);
        _frete = Path.Combine(_harness.Project.Root, "src", "Frete.cs");
        _harness.Project.Write("src/Frete.cs", "public class Frete { }");
        _harness.Project.Write("src/Pedido.cs", "public class Pedido { }");
        _harness.Project.Write("src/Fila.cs", "public class Fila { }");
        _harness.Project.Write("src/Gone.cs", "public class Gone { }");
        _harness.Project.Write("package.json", "{\"name\":\"acme-orders\"}");
    }

    public void Dispose() => _harness.Dispose();

    private JsonObject Call(string method, JsonObject parameters)
    {
        var response = _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;
        return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
    }

    private string Propose(string kind, string title, string text, string anchor)
    {
        _harness.Clock.UtcNow = _harness.Clock.UtcNow.AddMinutes(5);
        return Call("knowledge.registry.propose", new JsonObject
        {
            ["projectId"] = _harness.ProjectId, ["kind"] = kind, ["title"] = title, ["text"] = text, ["anchors"] = new JsonArray(anchor)
        })["entry"]!["id"]!.GetValue<string>();
    }

    private void Approve(string id, string? supersedes = null, string? note = null)
    {
        _harness.Clock.UtcNow = _harness.Clock.UtcNow.AddMinutes(5);
        var parameters = new JsonObject { ["projectId"] = _harness.ProjectId, ["entryId"] = id };
        if (supersedes is not null) parameters["supersedes"] = supersedes;
        if (note is not null) parameters["note"] = note;
        Call("knowledge.registry.approve", parameters);
    }

    [Fact]
    public void Fixtures_do_registro_de_conhecimento_aprovado_geradas_pelo_motor()
    {
        var fila = Propose("pattern", "Fila de pedidos", "Pedidos entram numa fila antes de calcular o frete.", "src/Fila.cs");
        Approve(fila, note: "Visto na revisão do módulo de pedidos.");
        var nomes = Propose("convention", "Nomes dos serviços", "Serviços terminam em Service.", "src/Pedido.cs");
        Approve(nomes);
        Call("knowledge.registry.invalidate", new JsonObject { ["projectId"] = _harness.ProjectId, ["entryId"] = nomes, ["note"] = "O módulo foi reescrito." });
        var sufixo = Propose("convention", "Sufixos", "Handlers terminam em Handler.", "src/Pedido.cs");
        Approve(sufixo);
        var sufixoNovo = Propose("convention", "Sufixos", "Handlers terminam em Handler ou Consumer.", "src/Pedido.cs");
        Approve(sufixoNovo, supersedes: sufixo);
        var cache = Propose("known-problem", "Cache do frete", "O cache do frete expira junto com a tabela.", "src/Frete.cs");
        Approve(cache);
        var cacheNovo = Propose("known-problem", "Cache do frete", "O cache do frete expira à meia-noite, não com a tabela.", "src/Frete.cs");
        var gone = Propose("convention", "Arquivo de apoio", "Os apoios ficam num arquivo só.", "src/Gone.cs");
        Approve(gone);
        // Um candidato em conflito com o válido da mesma âncora, e dois estados de atualidade que a tela precisa distinguir.
        File.WriteAllText(_frete, "public class Frete { int Mudou; }");
        File.Delete(Path.Combine(_harness.Project.Root, "src", "Gone.cs"));

        var list = Call("knowledge.registry.list", new JsonObject { ["projectId"] = _harness.ProjectId });
        Assert.Equal(
            ["anchor_missing", "fresh", "fresh", "fresh", "fresh", "stale", "stale"],
            list["entries"]!.AsArray().Select(item => item!["freshness"]!.GetValue<string>()).Order().ToArray());
        var approved = Call("knowledge.registry.get", new JsonObject { ["projectId"] = _harness.ProjectId, ["entryId"] = cache });
        var candidate = Call("knowledge.registry.get", new JsonObject { ["projectId"] = _harness.ProjectId, ["entryId"] = cacheNovo });
        Assert.Single(candidate["entry"]!["conflictsWith"]!.AsArray());

        Golden("knowledge-registry-list.json", list);
        Golden("knowledge-registry-entry.json", new JsonObject { ["entry"] = candidate["entry"]!.DeepClone() });
        Assert.Equal("valid", approved["entry"]!["state"]!.GetValue<string>());
        Assert.Contains(list["entries"]!.AsArray(), item => item!["state"]!.GetValue<string>() == "superseded" && item["supersededBy"] is not null);
    }

    [Fact]
    public void Fixtures_do_conhecimento_no_repositorio_geradas_pelo_motor()
    {
        var gravado = Propose("pattern", "Fila de pedidos", "Pedidos entram numa fila antes de calcular o frete.", "src/Fila.cs");
        Approve(gravado);
        var plan = Call("knowledge.registry.publish.plan", new JsonObject { ["projectId"] = _harness.ProjectId, ["entryId"] = gravado });
        Golden("knowledge-registry-publish-plan.json", plan);
        Call("knowledge.registry.publish", new JsonObject
        {
            ["projectId"] = _harness.ProjectId, ["entryId"] = gravado, ["sha256"] = plan["plan"]!["sha256"]!.GetValue<string>()
        });
        _harness.Project.Write(".spock/knowledge/kn-bbbbbbbbbbbb.md",
            "---\nspock-knowledge: 1\nid: kn-bbbbbbbbbbbb\nkind: convention\ntitle: Nomes dos serviços\nanchors:\n  - src/Pedido.cs\n---\n\nServiços terminam em Service.\n");
        _harness.Project.Write(".spock/knowledge/solto.md", "sem cabeçalho");

        Golden("knowledge-registry-repository.json", Call("knowledge.registry.repository", new JsonObject { ["projectId"] = _harness.ProjectId }));
        Golden("knowledge-registry-import.json", Call("knowledge.registry.import", new JsonObject { ["projectId"] = _harness.ProjectId }));
        Assert.Equal(".spock/knowledge", Call("knowledge.registry.repository", new JsonObject { ["projectId"] = _harness.ProjectId })["repository"]!["folder"]!.GetValue<string>());
    }

    [Fact]
    public void Fixtures_da_biblioteca_compartilhada_geradas_pelo_motor()
    {
        var source = Propose("pattern", "Fila de pedidos", "Pedidos entram numa fila antes de calcular o frete.", "src/Fila.cs");
        Approve(source);
        var draft = new JsonObject
        {
            ["projectId"] = _harness.ProjectId,
            ["entryId"] = source,
            ["title"] = "Fila para absorver picos",
            ["whatIs"] = "Uma fila que absorve picos antes do processamento.",
            ["problem"] = "O processamento sofre quando a chegada é irregular.",
            ["whenToUse"] = "Quando a chegada de trabalho é irregular.",
            ["whenToAvoid"] = "Quando cada pedido precisa de resposta imediata.",
            ["technologies"] = new JsonArray("dotnet")
        };

        // Um rascunho que cita o projeto de origem, o arquivo e uma chave de item: um achado de cada tipo que a tela destaca.
        var blocked = (JsonObject)draft.DeepClone();
        blocked["whatIs"] = "Usa a Fila.cs do acme-orders e o item ACME-12.";
        blocked["technologies"] = new JsonArray("dotnet", "python");
        var findings = Call("knowledge.shared.check", blocked);
        Assert.Contains(findings["findings"]!.AsArray(), item => item!["code"]!.GetValue<string>() == "project-name");
        Assert.Contains(findings["findings"]!.AsArray(), item => item!["code"]!.GetValue<string>() == "anchor");
        Assert.Contains(findings["findings"]!.AsArray(), item => item!["code"]!.GetValue<string>() == "stack");

        _harness.Clock.UtcNow = _harness.Clock.UtcNow.AddMinutes(5);
        var promoted = Call("knowledge.shared.promote", draft);
        var list = Call("knowledge.shared.list", new JsonObject());
        var consumption = Call("knowledge.shared.consume", new JsonObject { ["projectId"] = _harness.OtherProjectId, ["enabled"] = true });
        var closed = Call("knowledge.shared.consumption", new JsonObject { ["projectId"] = _harness.ProjectId });

        Golden("knowledge-shared-check.json", findings);
        Golden("knowledge-shared-entry.json", promoted);
        Golden("knowledge-shared-list.json", list);
        Golden("knowledge-shared-consumption.json", consumption);
        Golden("knowledge-shared-consumption-closed.json", closed);
        Assert.False(closed["consumption"]!["enabled"]!.GetValue<bool>());
    }

    private void Golden(string name, JsonObject result)
    {
        var text = Stabilize(result.ToJsonString());
        var pretty = JsonNode.Parse(text)!.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "engineering", name);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, pretty + "\n");
            return;
        }

        Assert.True(pretty == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{name}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }

    // Os identificadores seguem a ordem em que aparecem, então a fixture não muda de uma execução para outra.
    private string Stabilize(string text)
    {
        text = text.Replace(_harness.ProjectId, "p-000000000001").Replace(_harness.OtherProjectId, "p-000000000002")
            .Replace(_harness.Workspace.DisplayNameOf(_harness.ProjectId), "Projeto de exemplo");
        // O hash do arquivo de repositório leva o id no conteúdo: muda a cada execução.
        text = Regex.Replace(text, "\"sha256\":\"[0-9a-f]{64}\"", "\"sha256\":\"" + new string('a', 64) + "\"");
        return Regex.Replace(text, "(kn|sk)-[0-9a-f]{12}", match =>
        {
            if (!_stable.TryGetValue(match.Value, out var id))
                _stable[match.Value] = id = $"{match.Groups[1].Value}-{_stable.Count + 1:x12}";
            return id;
        });
    }

    private sealed class Profiles : ITechnologyProfileStore
    {
        private readonly Dictionary<string, TechnologyProfile> _items = [];

        public void Set(string projectId, params string[] ids) =>
            _items[projectId] = new TechnologyProfile(projectId, DateTimeOffset.UtcNow,
                [.. ids.Select(id => new ProfileTechnology(id, id, "x", [], [], Confidence.High, []))], [], [], [], [], []);

        public TechnologyProfile? Read(string projectId) => _items.GetValueOrDefault(projectId);

        public void Write(TechnologyProfile profile) => _items[profile.ProjectId] = profile;
    }
}
