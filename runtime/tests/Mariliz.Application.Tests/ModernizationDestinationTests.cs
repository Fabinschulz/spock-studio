using System.Text.Json.Nodes;
using Mariliz.Application.Analysis;
using Mariliz.Application.Compatibility;
using Mariliz.Application.Management;
using Mariliz.Application.Management.Assistant;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Application.Tests;

// Entrega 5.10 do Brain 2.0: a decisão do destino da modernização. A versão candidata é escolha da pessoa, com justificativa
// obrigatória; o suporte vem do catálogo, nunca do pedido; uma decisão nova substitui a anterior sem tocar nela.
public sealed class ModernizationDestinationTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Checked = new(2026, 11, 19, 16, 11, 0, TimeSpan.Zero);

    private static readonly ReleaseCatalog Catalog = new(1, Checked,
    [
        new("dotnet", ".NET", "lifecycle", "major.minor", "https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json", Checked, false, null, null,
        [
            new("11.0", "sts", "active", null, "2028-11-14", "11.0.0", null, "C# 15"),
            new("10.0", "lts", "active", null, "2028-11-14", "10.0.15", null, "C# 14"),
            new("8.0", "lts", "eol", null, "2026-11-10", "8.0.22", null, "C# 12")
        ]),
        new("node", "Node.js", "lifecycle", "major", "https://github.com/nodejs/Release/blob/main/schedule.json", Checked, false, null, null,
        [
            new("27", "preview", "preview", null, "2030-04-30", null, null, null),
            new("26", "lts", "active", null, "2029-04-30", "26.13.1", null, null),
            new("24", "lts", "maintenance", null, "2028-04-30", "24.20.0", null, null)
        ]),
        new("nextjs", "Next.js", "latest-major", "major", "https://registry.npmjs.org/next", Checked, false, null, null,
        [
            new("16", "stable", "active", null, null, "16.2.0", null, null),
            new("15", "stable", "unknown", null, null, "15.9.1", null, null)
        ])
    ]);

    private readonly IntegrationHarness _harness = new();
    private readonly FileDecisionStore _store;
    private readonly DecisionService _decisions;
    private readonly EngineSession _session;

    public ModernizationDestinationTests()
    {
        _harness.Clock.UtcNow = Now;
        _store = new FileDecisionStore(_harness.DataDir);
        _decisions = new DecisionService(_harness.Workspace, _store, new FileRunStore(_harness.DataDir),
            projectId => new EvidencePack(projectId, "Loja", Now, [new("flow.issues.items", "indicadores", "Issues: 18 itens sincronizados.")], []), _harness.Audit, _harness.Clock);
        _session = new EngineSession("test", workspace: _harness.Workspace, integrations: _harness.Hub, decisions: _decisions,
            modernization: new ModernizationService(_harness.Workspace, new TestFilesFactory(), _harness.Clock, _decisions,
                new FileModernizationApprovalStore(_harness.DataDir), Catalog));
    }

    public void Dispose() => _harness.Dispose();

    private string ProjectId => _harness.ProjectId;

    private JsonObject Call(string method, JsonObject parameters) =>
        _session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private static JsonObject Version(string technology, string version) => new() { ["technology"] = technology, ["version"] = version };

    private JsonObject Request(JsonArray? versions = null, string? rationale = "O backend já roda em Node 24 e a equipe conhece o Next.js.") => new()
    {
        ["projectId"] = ProjectId,
        ["versions"] = versions ?? new JsonArray(Version("nextjs", "16"), Version("node", "24")),
        ["rationale"] = rationale
    };

    private JsonObject Record(JsonObject? request = null) => Call("modernization.destination.record", request ?? Request());

    private JsonObject Read(string? projectId = null) => Call("modernization.destination.get", new JsonObject { ["projectId"] = projectId ?? ProjectId });

    private static string Code(JsonObject response) => response["error"]!["code"]!.GetValue<string>();

    private static JsonNode Current(JsonObject response) => response["result"]!["destination"]!["current"]!;

    private int Stored() => _store.List(ProjectId).Count;

    [Fact]
    public void O_suporte_e_o_fim_de_suporte_de_cada_linha_vem_do_catalogo_no_dia_do_registro()
    {
        var response = Record(Request(new JsonArray(Version("node", "24"), Version(".NET", "10.0.3"), Version("Next.js", "16"))));

        var versions = Current(response)["destination"]!["versions"]!.AsArray();
        Assert.Equal(
            [
                ("node", "Node.js", "24", "listed", "lts", "maintenance", "2028-04-30", "24.20.0", "26"),
                ("dotnet", ".NET", "10.0", "listed", "lts", "active", "2028-11-14", "10.0.15", "10.0"),
                ("nextjs", "Next.js", "16", "listed", "stable", "active", null, "16.2.0", "16")
            ],
            versions.Select(item => (item!["technologyId"]?.GetValue<string>(), item["name"]!.GetValue<string>(), item["cycle"]!.GetValue<string>(),
                item["catalog"]!.GetValue<string>(), item["channel"]?.GetValue<string>(), item["status"]?.GetValue<string>(), item["eol"]?.GetValue<string>(),
                item["latest"]?.GetValue<string>(), item["recommended"]?.GetValue<string>())).ToArray());
        Assert.Equal(Checked, Current(response)["destination"]!["catalogGeneratedAt"]!.GetValue<DateTimeOffset>());

        var record = Assert.Single(_store.List(ProjectId));
        Assert.Equal(DecisionOrigins.Destination, record.Origin);
        Assert.Null(record.Supersedes);
        Assert.Equal("Destino da modernização: Node.js 24, .NET 10.0, Next.js 16", record.Title);
        Assert.Contains("Node.js 24 (LTS, em manutenção, fim de suporte: 2028-04-30; a política recomendava a linha 26 na data)", record.Decision);
        Assert.Contains("Next.js 16 (linha estável, suporte ativo, fim de suporte: Sem dado; é a linha que a política recomendava na data)", record.Decision);
        Assert.Equal("O backend já roda em Node 24 e a equipe conhece o Next.js.", record.Rationale);
        Assert.Equal("Issues: 18 itens sincronizados.", Assert.Single(record.Facts).Text);
    }

    [Fact]
    public void O_que_o_pedido_disser_sobre_suporte_origem_ou_substituicao_e_ignorado()
    {
        var forgedVersion = Version("node", "24");
        forgedVersion["status"] = "active";
        forgedVersion["eol"] = "2099-12-31";
        forgedVersion["channel"] = "eterno";
        forgedVersion["recommended"] = "24";
        var request = Request(new JsonArray(forgedVersion));
        request["origin"] = "manual";
        request["supersedes"] = "dec-000000000000";
        request["catalogGeneratedAt"] = "2099-01-01T00:00:00Z";

        var response = Record(request);

        var version = Current(response)["destination"]!["versions"]![0]!;
        Assert.Equal(("maintenance", "2028-04-30", "lts", "26"), (version["status"]!.GetValue<string>(), version["eol"]!.GetValue<string>(),
            version["channel"]!.GetValue<string>(), version["recommended"]!.GetValue<string>()));
        var record = Assert.Single(_store.List(ProjectId));
        Assert.Equal((DecisionOrigins.Destination, null), (record.Origin, record.Supersedes));
        Assert.Equal(Checked, record.Destination!.CatalogGeneratedAt);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sem_justificativa_nada_e_gravado_porque_a_versao_mais_recente_nao_e_presumida(string? rationale)
    {
        var response = Record(Request(new JsonArray(Version("node", "26")), rationale));

        Assert.Equal("INVALID_PARAMS", Code(response));
        Assert.Equal(0, Stored());
    }

    [Fact]
    public void Tecnologia_ou_linha_fora_do_catalogo_fica_sem_dado_de_suporte_em_vez_de_inventado()
    {
        var response = Record(Request(new JsonArray(Version("Flutter", "3.35"), Version("node", "30"))));

        var versions = Current(response)["destination"]!["versions"]!.AsArray();
        Assert.Equal((null, "Flutter", "3.35", "technology-unknown"), (versions[0]!["technologyId"]?.GetValue<string>(), versions[0]!["name"]!.GetValue<string>(),
            versions[0]!["cycle"]!.GetValue<string>(), versions[0]!["catalog"]!.GetValue<string>()));
        Assert.Equal(("node", "30", "line-unknown", "26"), (versions[1]!["technologyId"]!.GetValue<string>(), versions[1]!["cycle"]!.GetValue<string>(),
            versions[1]!["catalog"]!.GetValue<string>(), versions[1]!["recommended"]!.GetValue<string>()));
        foreach (var version in versions)
            Assert.All(new[] { "channel", "status", "eol", "latest" }, field => Assert.Null(version![field]));

        var text = Assert.Single(_store.List(ProjectId)).Decision;
        Assert.Contains("Flutter 3.35 (tecnologia fora do catálogo de versões: suporte e fim de suporte Sem dado)", text);
        Assert.Contains("Node.js 30 (linha fora do catálogo de versões: suporte e fim de suporte Sem dado; a política recomendava a linha 26 na data)", text);
    }

    [Fact]
    public void Guarda_as_restricoes_as_alternativas_descartadas_com_o_motivo_e_o_projeto_de_destino()
    {
        var request = Request();
        request["constraints"] = new JsonObject { ["database"] = "  PostgreSQL 16 gerenciado  ", ["pipeline"] = "GitHub Actions" };
        request["discarded"] = new JsonArray(
            new JsonObject { ["option"] = "Manter o Flutter e só atualizar", ["reason"] = "Não resolve a falta de pessoas na equipe." },
            new JsonObject { ["option"] = "Angular 22", ["reason"] = "Ninguém da equipe conhece." });
        request["destinationProjectId"] = _harness.OtherProjectId;

        var destination = Current(Record(request))["destination"]!;

        Assert.Equal(("PostgreSQL 16 gerenciado", null, "GitHub Actions"), (destination["constraints"]!["database"]!.GetValue<string>(),
            destination["constraints"]!["hosting"]?.GetValue<string>(), destination["constraints"]!["pipeline"]!.GetValue<string>()));
        Assert.Equal(["Manter o Flutter e só atualizar|Não resolve a falta de pessoas na equipe.", "Angular 22|Ninguém da equipe conhece."],
            destination["discarded"]!.AsArray().Select(item => $"{item!["option"]!.GetValue<string>()}|{item["reason"]!.GetValue<string>()}").ToArray());
        Assert.Equal((_harness.OtherProjectId, _harness.Workspace.DisplayNameOf(_harness.OtherProjectId)),
            (destination["project"]!["projectId"]!.GetValue<string>(), destination["project"]!["name"]!.GetValue<string>()));
    }

    [Fact]
    public void Sem_restricao_alternativa_ou_projeto_os_campos_ficam_vazios_e_o_texto_diz_sem_dado()
    {
        var destination = Current(Record())["destination"]!;

        Assert.All(new[] { "database", "hosting", "pipeline" }, field => Assert.Null(destination["constraints"]![field]));
        Assert.Empty(destination["discarded"]!.AsArray());
        Assert.Null(destination["project"]);

        var text = new DecisionMemory(_harness.Workspace, _store).Documents(ProjectId)[0].Text;
        Assert.Contains("Restrições operacionais: banco: Sem dado; hospedagem: Sem dado; pipeline: Sem dado.", text);
        Assert.Contains("Alternativas descartadas: Sem dado.", text);
        Assert.Contains("Projeto de destino: Sem dado.", text);
    }

    [Fact]
    public void Projeto_de_destino_precisa_ser_outro_projeto_autorizado()
    {
        var same = Request();
        same["destinationProjectId"] = ProjectId;
        var unknown = Request();
        unknown["destinationProjectId"] = "p-desconhecido01";

        Assert.Equal("INVALID_PARAMS", Code(Record(same)));
        Assert.Equal("DESTINATION_PROJECT_NOT_AUTHORIZED", Code(Record(unknown)));
        Assert.Equal(0, Stored());
    }

    [Fact]
    public void Uma_decisao_nova_substitui_a_anterior_apontando_para_ela_e_a_anterior_fica_como_estava()
    {
        var first = Current(Record())["id"]!.GetValue<string>();
        var path = Path.Combine(_harness.DataDir, "projects", ProjectId, "decisions", first + ".json");
        var before = File.ReadAllBytes(path);

        _harness.Clock.UtcNow = Now.AddDays(3);
        var response = Record(Request(new JsonArray(Version("nextjs", "16"), Version("node", "26")), "O Node 24 sai do suporte ativo antes do fim da migração."));

        var current = Current(response);
        var second = current["id"]!.GetValue<string>();
        Assert.NotEqual(first, second);
        Assert.Equal(second, response["result"]!["decisionId"]!.GetValue<string>());
        Assert.Equal(first, current["supersedes"]!.GetValue<string>());
        Assert.Null(current["supersededBy"]);
        var previous = Assert.Single(response["result"]!["destination"]!["previous"]!.AsArray())!;
        Assert.Equal((first, second), (previous["id"]!.GetValue<string>(), previous["supersededBy"]!.GetValue<string>()));
        Assert.Equal(1, response["result"]!["destination"]!["previousTotal"]!.GetValue<int>());
        Assert.Equal(before, File.ReadAllBytes(path));
        Assert.Equal(2, Stored());

        var list = Call("decision.list", new JsonObject { ["projectId"] = ProjectId })["result"]!["decisions"]!.AsArray();
        Assert.Equal([(second, first, null), (first, null, second)],
            list.Select(item => (item!["id"]!.GetValue<string>(), item["supersedes"]?.GetValue<string>(), item["supersededBy"]?.GetValue<string>())).ToArray());
        Assert.All(list, item => Assert.Equal("destination", item!["origin"]!.GetValue<string>()));
        Assert.Equal("node", list[0]!["destination"]!["versions"]![1]!["technologyId"]!.GetValue<string>());
    }

    [Fact]
    public void Quem_le_as_decisoes_em_texto_ve_os_campos_e_sabe_qual_destino_nao_vale_mais()
    {
        var first = Current(Record())["id"]!.GetValue<string>();
        _harness.Clock.UtcNow = Now.AddDays(3);
        var second = Current(Record(Request(new JsonArray(Version("node", "26")))))["id"]!.GetValue<string>();

        var documents = new DecisionMemory(_harness.Workspace, _store).Documents(ProjectId);

        Assert.Equal([$"@decision/{second}.md", $"@decision/{first}.md"], documents.Select(document => document.Path).ToArray());
        Assert.Contains("Destino: Node.js 26 (LTS, suporte ativo, fim de suporte: 2029-04-30; é a linha que a política recomendava na data).", documents[0].Text);
        Assert.Contains("Suporte lido do catálogo de versões de 2026-11-19, sem consulta à rede.", documents[0].Text);
        Assert.Contains($"Substitui a decisão {first}.", documents[0].Text);
        Assert.DoesNotContain("SUBSTITUÍDA", documents[0].Text);
        Assert.Contains($"SUBSTITUÍDA por {second}: não é mais o destino que vale.", documents[1].Text);
    }

    [Fact]
    public void Os_limites_recusam_o_pedido_inteiro_sem_gravar()
    {
        JsonArray Many(int count) => new(Enumerable.Range(0, count).Select(n => (JsonNode)Version("Tecnologia " + n, "1")).ToArray());
        var manyDiscarded = Request();
        manyDiscarded["discarded"] = new JsonArray(Enumerable.Range(0, ModernizationDestinationService.MaxDiscarded + 1)
            .Select(n => (JsonNode)new JsonObject { ["option"] = "Opção " + n, ["reason"] = "Motivo." }).ToArray());
        var noReason = Request();
        noReason["discarded"] = new JsonArray(new JsonObject { ["option"] = "Angular 22" });
        var longConstraint = Request();
        longConstraint["constraints"] = new JsonObject { ["hosting"] = new string('h', ModernizationDestinationService.MaxConstraint + 1) };
        var notAList = Request();
        notAList["versions"] = "node 24";

        Assert.Equal("INVALID_PARAMS", Code(Record(Request(new JsonArray()))));
        Assert.Equal("INVALID_PARAMS", Code(Record(Request(Many(ModernizationDestinationService.MaxVersions + 1)))));
        Assert.Equal("INVALID_PARAMS", Code(Record(Request(new JsonArray(Version("node", "24"), Version("Node.js", "26"))))));
        Assert.Equal("INVALID_PARAMS", Code(Record(Request(new JsonArray(Version("node", ""))))));
        Assert.Equal("INVALID_PARAMS", Code(Record(Request(rationale: new string('r', DecisionService.MaxRationale + 1)))));
        Assert.Equal("INVALID_PARAMS", Code(Record(manyDiscarded)));
        Assert.Equal("INVALID_PARAMS", Code(Record(noReason)));
        Assert.Equal("INVALID_PARAMS", Code(Record(longConstraint)));
        Assert.Equal("INVALID_PARAMS", Code(Record(notAList)));
        Assert.Equal(0, Stored());

        Assert.NotNull(Record(Request(Many(ModernizationDestinationService.MaxVersions)))["result"]);
    }

    [Fact]
    public void Um_segredo_colado_numa_restricao_ou_num_motivo_nao_fica_gravado_e_a_resposta_avisa()
    {
        var request = Request();
        request["constraints"] = new JsonObject { ["hosting"] = "Conta com a chave AKIAIOSFODNN7EXAMPLE." };
        request["discarded"] = new JsonArray(new JsonObject { ["option"] = "Angular 22", ["reason"] = "token ghp_abcdefghijklmnopqrstuvwxyz0123456789" });

        var response = Record(request);

        Assert.True(response["result"]!["redacted"]!.GetValue<bool>());
        var onDisk = File.ReadAllText(Directory.GetFiles(Path.Combine(_harness.DataDir, "projects", ProjectId, "decisions")).Single());
        Assert.DoesNotContain("AKIAIOSFODNN7EXAMPLE", onDisk);
        Assert.DoesNotContain("ghp_abcdefghijklmnopqrstuvwxyz0123456789", onDisk);
        Assert.False(Record()["result"]!["redacted"]!.GetValue<bool>());
    }

    [Fact]
    public void Gravar_e_so_da_pessoa_e_o_registro_generico_nao_cria_decisao_do_destino()
    {
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.ModernizationDestinationRecord));
        Assert.Equal(MethodRoles.Open, MethodRoles.Required(ProtocolMethods.ModernizationDestinationGet));

        var generic = Call("decision.record", new JsonObject
        {
            ["projectId"] = ProjectId, ["title"] = "Destino", ["decision"] = "Ir para o Node 26.", ["origin"] = "destination", ["supersedes"] = "dec-000000000000",
            ["destination"] = new JsonObject { ["versions"] = new JsonArray(Version("node", "26")) }
        })["result"]!["decision"]!;

        Assert.Equal("manual", generic["origin"]!.GetValue<string>());
        Assert.Null(generic["destination"]);
        Assert.Null(generic["supersedes"]);
        Assert.Null(Read()["result"]!["destination"]!["current"]);
    }

    [Fact]
    public void As_opcoes_sao_as_linhas_do_catalogo_com_a_recomendada_de_hoje_e_os_outros_projetos_autorizados()
    {
        var options = Read()["result"]!["destination"]!["options"]!;

        Assert.Equal(Checked, options["catalogGeneratedAt"]!.GetValue<DateTimeOffset>());
        Assert.Equal(["dotnet:10.0", "node:26", "nextjs:16"],
            options["technologies"]!.AsArray().Select(item => $"{item!["id"]!.GetValue<string>()}:{item["recommended"]!.GetValue<string>()}").ToArray());
        var node = options["technologies"]![1]!["lines"]!.AsArray();
        Assert.Equal(["27|preview|preview|2030-04-30", "26|lts|active|2029-04-30", "24|lts|maintenance|2028-04-30"],
            node.Select(line => $"{line!["cycle"]!.GetValue<string>()}|{line["channel"]!.GetValue<string>()}|{line["status"]!.GetValue<string>()}|{line["eol"]!.GetValue<string>()}").ToArray());
        Assert.Equal([_harness.OtherProjectId], options["projects"]!.AsArray().Select(item => item!["projectId"]!.GetValue<string>()).ToArray());
    }

    [Fact]
    public void Projeto_nao_autorizado_nao_le_nem_grava_e_um_projeto_nao_ve_o_destino_do_outro()
    {
        Record();
        var foreign = Request();
        foreign["projectId"] = "p-desconhecido01";

        Assert.Equal("PROJECT_NOT_AUTHORIZED", Code(Read("p-desconhecido01")));
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Code(Record(foreign)));
        Assert.Null(Read(_harness.OtherProjectId)["result"]!["destination"]!["current"]);
    }

    [Fact]
    public void A_trilha_de_auditoria_leva_a_origem_e_a_decisao_substituida_nunca_o_texto()
    {
        var first = Current(Record())["id"]!.GetValue<string>();
        var request = Request(rationale: "Motivo secreto da troca.");
        request["constraints"] = new JsonObject { ["database"] = "Banco secreto." };
        Record(request);

        var entries = _harness.Audit.Entries.Where(entry => entry.Action == "decision.recorded").ToList();

        Assert.Equal(2, entries.Count);
        Assert.Contains("\"origin\":\"destination\"", entries[1].Detail);
        Assert.Contains($"\"supersedes\":\"{first}\"", entries[1].Detail);
        Assert.DoesNotContain("secreto", entries[1].Detail);
    }

    [Fact]
    public void Fixtures_de_contrato_da_leitura_do_registro_e_da_lista_com_decisao_do_destino()
    {
        var first = Request();
        first["constraints"] = new JsonObject { ["database"] = "PostgreSQL 16 gerenciado", ["pipeline"] = "GitHub Actions" };
        first["discarded"] = new JsonArray(new JsonObject { ["option"] = "Angular 22", ["reason"] = "Ninguém da equipe conhece." });
        first["destinationProjectId"] = _harness.OtherProjectId;
        var firstId = Current(Record(first))["id"]!.GetValue<string>();
        _harness.Clock.UtcNow = Now.AddDays(3);
        var recorded = Record(Request(new JsonArray(Version("nextjs", "16"), Version("node", "26"), Version("Flutter", "3.35")),
            "O Node 24 sai do suporte ativo antes do fim da migração."));
        var secondId = Current(recorded)["id"]!.GetValue<string>();

        string Normalize(string text) => text
            .Replace(firstId, "dec-000000000001").Replace(secondId, "dec-000000000002")
            .Replace(_harness.Workspace.DisplayNameOf(_harness.OtherProjectId), "Loja Web")
            .Replace(ProjectId, "p-000000000001").Replace(_harness.OtherProjectId, "p-000000000002");

        Golden("modernization-destination-record.json", recorded["result"]!, Normalize);
        Golden("modernization-destination.json", Read()["result"]!, Normalize);
        Golden("modernization-destination-decisions.json", Call("decision.list", new JsonObject { ["projectId"] = ProjectId })["result"]!, Normalize);
    }

    internal static void Golden(string file, JsonNode result, Func<string, string> normalize)
    {
        var text = normalize(result.ToJsonString(new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        })).ReplaceLineEndings("\n");

        var path = ContractFiles.Path_("fixtures", "engineering", file);
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            $"{file}: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
