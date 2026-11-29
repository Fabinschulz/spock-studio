using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

public class DependencyChangesTests
{
    private static ChangeSet Changes(string patch) =>
        new(ReviewModes.WorkingTree, null, null, null, null, UnifiedDiffParser.Parse(patch.Replace("\r\n", "\n")), [], 0, false, [], "git");

    private static string Added(string file, params string[] lines) =>
        $"diff --git a/{file} b/{file}\n--- a/{file}\n+++ b/{file}\n@@ -1,1 +1,{lines.Length + 1} @@\n context\n{string.Concat(lines.Select(line => "+" + line + "\n"))}";

    private static IEnumerable<(string Ecosystem, string Name, string Version, bool Exact)> Found(string file, params string[] lines) =>
        DependencyChanges.Extract(Changes(Added(file, lines))).Select(item => (item.Package.Ecosystem, item.Package.Name, item.Package.Version, item.Exact));

    [Fact]
    public void Npm_le_dependencias_com_versao_e_marca_o_pin_exato_e_o_piso()
    {
        var found = Found("web/package.json",
            "  \"lodash\": \"4.17.15\",", "  \"@scope/pkg\": \"^2.1.0\",", "  \"left-pad\": \"~1.3\"");

        Assert.Equal([("npm", "lodash", "4.17.15", true), ("npm", "@scope/pkg", "2.1.0", false), ("npm", "left-pad", "1.3", false)], found);
    }

    [Fact]
    public void Npm_ignora_o_que_nao_e_dependencia_com_versao()
    {
        var found = Found("package.json",
            "  \"name\": \"app\",", "  \"version\": \"1.2.3\",", "  \"test\": \"vitest run\",", "  \"node\": \">=22.0.0\",",
            "  \"left\": \"latest\",", "  \"remote\": \"git+https://example.com/x.git\",", "  \"local\": \"workspace:*\",", "  \"range\": \">=1.0.0 <2.0.0\",", "  \"port\": \"8080\"");

        Assert.Empty(found);
    }

    [Fact]
    public void Linha_removida_ou_de_contexto_nao_conta_so_a_adicionada()
    {
        const string patch = "diff --git a/package.json b/package.json\n--- a/package.json\n+++ b/package.json\n@@ -1,3 +1,3 @@\n \"keep\": \"1.0.0\",\n-\"gone\": \"1.0.0\",\n+\"fresh\": \"2.0.0\",\n";

        var found = DependencyChanges.Extract(Changes(patch));

        Assert.Equal("fresh", Assert.Single(found).Package.Name);
        Assert.Equal(2, found[0].Line);
    }

    [Fact]
    public void NuGet_le_PackageReference_e_PackageVersion_e_ignora_versao_variavel_ou_flutuante()
    {
        var found = Found("src/App/App.csproj",
            "    <PackageReference Include=\"Newtonsoft.Json\" Version=\"12.0.1\" />",
            "    <PackageVersion Include=\"Serilog\" Version=\"3.1.1\" />",
            "    <PackageReference Version=\"4.0.0\" Include=\"Dapper\"/>",
            "    <PackageReference Include=\"X\" Version=\"$(XVersion)\" />",
            "    <PackageReference Include=\"Y\" Version=\"1.*\" />",
            "    <PackageReference Include=\"Z\" Version=\"[1.0,2.0)\" />");

        Assert.Equal([("NuGet", "Newtonsoft.Json", "12.0.1", true), ("NuGet", "Serilog", "3.1.1", true), ("NuGet", "Dapper", "4.0.0", true)], found);
    }

    [Fact]
    public void Python_so_le_pin_exato_em_requirements_e_pyproject()
    {
        var requirements = Found("requirements-dev.txt", "requests==2.19.0", "flask[async]==2.0.1", "numpy>=1.20", "# nada==1.0", "-r base.txt");
        var pyproject = Found("pyproject.toml", "  \"jinja2==2.4.1\",", "  \"pytest>=8\",");

        Assert.Equal([("PyPI", "requests", "2.19.0", true), ("PyPI", "flask", "2.0.1", true)], requirements);
        Assert.Equal([("PyPI", "jinja2", "2.4.1", true)], pyproject);
    }

    [Fact]
    public void Go_le_require_sem_o_v_e_ignora_replace_e_o_proprio_modulo()
    {
        var found = Found("go.mod", "module github.com/exemplo/app", "go 1.22", "require golang.org/x/text v0.3.5", "\tgithub.com/pkg/errors v0.9.1 // indirect", "replace golang.org/x/text v0.3.5 => ./local");

        Assert.Equal([("Go", "golang.org/x/text", "0.3.5", true), ("Go", "github.com/pkg/errors", "0.9.1", true)], found);
    }

    [Fact]
    public void Cargo_le_dependencias_simples_e_em_tabela_e_ignora_a_versao_do_proprio_pacote()
    {
        var found = Found("Cargo.toml", "name = \"app\"", "version = \"0.1.0\"", "edition = \"2021\"", "rust-version = \"1.75\"",
            "serde = \"1.0.150\"", "time = { version = \"=0.1.40\", features = [\"std\"] }", "regex = \"^1.5\"");

        Assert.Equal([("crates.io", "serde", "1.0.150", false), ("crates.io", "time", "0.1.40", true), ("crates.io", "regex", "1.5", false)], found);
    }

    [Fact]
    public void Arquivo_apagado_ou_de_outro_tipo_nao_gera_dependencia()
    {
        Assert.Empty(Found("README.md", "\"lodash\": \"4.17.15\""));
        Assert.Empty(DependencyChanges.Extract(Changes("diff --git a/package.json b/package.json\ndeleted file mode 100644\n--- a/package.json\n+++ /dev/null\n@@ -1 +0,0 @@\n-\"lodash\": \"4.17.15\"\n")));
    }
}

public sealed class DependencyScanTests : IDisposable
{
    private readonly TempProject _project = new();
    private readonly LocalEngine _engine;

    public DependencyScanTests()
    {
        _engine = LocalEngine.Create(_project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
    }

    public void Dispose() => _project.Dispose();

    private sealed class FakeSource : IVulnerabilitySource
    {
        public string Name => "osv.dev";
        public List<IReadOnlyList<PackageVersion>> Calls { get; } = [];
        public Func<PackageVersion, IReadOnlyList<Advisory>> Reply { get; set; } = _ => [];
        public Exception? Fail { get; set; }

        public Task<IReadOnlyDictionary<PackageVersion, IReadOnlyList<Advisory>>> LookupAsync(IReadOnlyList<PackageVersion> packages, CancellationToken ct)
        {
            Calls.Add(packages);
            if (Fail is not null) throw Fail;
            return Task.FromResult<IReadOnlyDictionary<PackageVersion, IReadOnlyList<Advisory>>>(packages.ToDictionary(package => package, Reply));
        }
    }

    private string Repo(string before, string after)
    {
        _project.Write("package.json", before);
        _project.Write("src/a.ts", "export const a = 1;\n");
        _project.Write("package-lock.json", "{}\n");
        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        var id = _engine.Workspace.Authorize(_project.Root).Project!.ProjectId;
        _project.Write("package.json", after);
        // O arquivo de bloqueio acompanha a alteração, para o aviso de "sem bloqueio" não entrar na conta.
        _project.Write("package-lock.json", "{ }\n");
        return id;
    }

    private CodeReviewService Service(IVulnerabilitySource? source)
    {
        var files = new TestFilesFactory();
        return new CodeReviewService(_engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(_project.DataDir), new FakeClock(), files, new MemoryAudit(),
            dependencyScanner: new DependencyScanner(source));
    }

    private const string Before = "{\n  \"dependencies\": {\n    \"a\": \"1.0.0\"\n  }\n}\n";
    private const string AfterPinned = "{\n  \"dependencies\": {\n    \"a\": \"1.0.0\",\n    \"lodash\": \"4.17.15\"\n  }\n}\n";
    private const string AfterRange = "{\n  \"dependencies\": {\n    \"a\": \"1.0.0\",\n    \"lodash\": \"^4.17.15\"\n  }\n}\n";

    private static Advisory High => new("GHSA-xxxx-yyyy-zzzz", "texto da base que nao pode entrar no achado", "HIGH", "4.17.21");

    [Fact]
    public async Task Sem_o_pedido_nada_e_consultado_e_o_relatorio_nao_menciona_a_consulta()
    {
        var projectId = Repo(Before, AfterPinned);
        var source = new FakeSource { Reply = _ => [High] };

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, CancellationToken.None);

        Assert.Empty(source.Calls);
        Assert.Null(review.DependencyScan);
        Assert.DoesNotContain(review.Judges, judge => judge.Id == JudgeIds.Supply);
        Assert.DoesNotContain(review.Findings, finding => finding.RuleId == ReviewRules.VulnerableDependency);
    }

    [Fact]
    public async Task Com_o_pedido_so_o_pacote_e_a_versao_saem_e_pin_exato_grave_vira_achado_confirmado_que_reprova()
    {
        var projectId = Repo(Before, AfterPinned);
        var source = new FakeSource { Reply = package => package.Name == "lodash" ? [High] : [] };

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        // SÃ³ o que a alteraÃ§Ã£o acrescentou, e sÃ³ ecossistema, nome e versÃ£o.
        var sent = Assert.Single(Assert.Single(source.Calls));
        Assert.Equal(new PackageVersion("npm", "lodash", "4.17.15"), sent);
        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.VulnerableDependency);
        Assert.Equal(("package.json", FindingCategories.Security, QualitySeverities.High, FindingConfidences.Confirmed), (finding.Path, finding.Category, finding.Severity, finding.Confidence));
        Assert.Contains("lodash@4.17.15", finding.Title, StringComparison.Ordinal);
        Assert.Contains("GHSA-xxxx-yyyy-zzzz", finding.ActualBehavior, StringComparison.Ordinal);
        Assert.Contains("4.17.21", finding.ActualBehavior, StringComparison.Ordinal);
        Assert.Contains("lodash", finding.Evidence.Excerpt, StringComparison.Ordinal);
        // O texto livre da base nÃ£o entra no achado: ele pode chegar a um agente no pedido de correÃ§Ã£o.
        Assert.DoesNotContain("texto da base", System.Text.Json.JsonSerializer.Serialize(review), StringComparison.Ordinal);
        Assert.Equal(ReviewVerdicts.Rejected, review.Verdict);
        Assert.Equal((DependencyScanStates.Used, 1, 1), (review.DependencyScan!.State, review.DependencyScan.Packages, review.DependencyScan.Affected));
        Assert.Contains(review.Limitations, text => text.Contains("enviada a osv.dev", StringComparison.Ordinal));
        Assert.Contains(review.RulesApplied, rule => rule == ReviewRules.VulnerableDependency);
    }

    [Fact]
    public async Task Versao_com_piso_ou_gravidade_media_e_so_para_conferir_e_nao_bloqueia()
    {
        var projectId = Repo(Before, AfterRange);
        var source = new FakeSource { Reply = package => package.Name == "lodash" ? [High] : [] };

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.VulnerableDependency);
        Assert.Equal((FindingConfidences.Heuristic, QualitySeverities.High), (finding.Confidence, finding.Severity));
        Assert.Contains("piso", finding.ActualBehavior, StringComparison.Ordinal);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Verdict);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Judges.Single(judge => judge.Id == JudgeIds.Supply).Verdict);
    }

    [Fact]
    public async Task Gravidade_critica_da_base_e_limitada_a_alta_e_sem_gravidade_vira_media()
    {
        var projectId = Repo(Before, AfterPinned);
        var source = new FakeSource { Reply = _ => [new Advisory("CVE-2021-0001", null, "CRITICAL", null), new Advisory("CVE-2021-0002", null, null, null)] };

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        Assert.Equal(QualitySeverities.High, Assert.Single(review.Findings, item => item.RuleId == ReviewRules.VulnerableDependency).Severity);
    }

    [Fact]
    public async Task Sem_vulnerabilidade_conhecida_o_juiz_aprova_e_diz_quantos_pacotes_foram_consultados()
    {
        var projectId = Repo(Before, AfterPinned);

        var review = await Service(new FakeSource()).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        Assert.Equal(ReviewVerdicts.Approved, review.Judges.Single(judge => judge.Id == JudgeIds.Supply).Verdict);
        Assert.Equal(ReviewVerdicts.Approved, review.Verdict);
        Assert.Empty(review.Findings.Where(item => item.RuleId == ReviewRules.VulnerableDependency));
    }

    [Theory]
    [InlineData("NETWORK")]
    [InlineData("HTTP_503")]
    public async Task Falha_da_consulta_e_nao_rodou_e_a_revisao_nunca_passa_limpa(string code)
    {
        var projectId = Repo(Before, AfterPinned);
        var source = new FakeSource { Fail = new VulnerabilitySourceException(code) };

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        var judge = review.Judges.Single(item => item.Id == JudgeIds.Supply);
        Assert.Equal(ReviewVerdicts.NotRun, judge.Verdict);
        Assert.Contains(code, judge.Reason, StringComparison.Ordinal);
        Assert.Equal((DependencyScanStates.Failed, code), (review.DependencyScan!.State, review.DependencyScan.FailureCode));
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Verdict);
        Assert.DoesNotContain(review.RulesApplied, rule => rule == ReviewRules.VulnerableDependency);
    }

    [Fact]
    public async Task Sem_fonte_configurada_a_consulta_pedida_nao_roda_e_diz_isso()
    {
        var projectId = Repo(Before, AfterPinned);

        var review = await Service(null).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        Assert.Equal(DependencyScanStates.Unavailable, review.DependencyScan!.State);
        Assert.Equal(ReviewVerdicts.NotRun, review.Judges.Single(judge => judge.Id == JudgeIds.Supply).Verdict);
        Assert.Equal(ReviewVerdicts.ApprovedWithWarnings, review.Verdict);
    }

    [Fact]
    public async Task Alteracao_sem_dependencia_nova_nao_chama_a_rede()
    {
        var projectId = Repo(Before, Before);
        _project.Write("src/a.ts", "export const a = 2;\n");
        var source = new FakeSource();

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        Assert.Empty(source.Calls);
        Assert.Equal(DependencyScanStates.Nothing, review.DependencyScan!.State);
        Assert.Equal(ReviewVerdicts.NotRun, review.Judges.Single(judge => judge.Id == JudgeIds.Supply).Verdict);
        Assert.Equal(ReviewVerdicts.Approved, review.Verdict);
    }

    [Fact]
    public async Task Passa_do_teto_de_pacotes_consulta_so_os_primeiros_e_avisa()
    {
        var many = string.Join(",\n", Enumerable.Range(0, DependencyScanner.MaxPackages + 5).Select(index => $"    \"pkg{index}\": \"1.0.{index}\""));
        var projectId = Repo(Before, $"{{\n  \"dependencies\": {{\n{many}\n  }}\n}}\n");
        var source = new FakeSource();

        var review = await Service(source).ReviewWorkingTreeAsync(projectId, new ReviewOptions(ScanDependencies: true), CancellationToken.None);

        Assert.Equal(DependencyScanner.MaxPackages, Assert.Single(source.Calls).Count);
        Assert.True(review.DependencyScan!.Truncated);
        Assert.Contains(review.Limitations, text => text.Contains("primeiros 100", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pelo_protocolo_a_consulta_so_acontece_com_o_parametro_e_a_trilha_conta_o_que_saiu()
    {
        var projectId = Repo(Before, AfterPinned);
        var source = new FakeSource { Reply = _ => [High] };
        var audit = new MemoryAudit();
        var files = new TestFilesFactory();
        var store = new FileReviewStore(_project.DataDir);
        var quality = new CodeReviewService(_engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), store, new FakeClock(), files, audit, dependencyScanner: new DependencyScanner(source));
        var session = new EngineSession("test", workspace: _engine.Workspace, quality: quality, qualityDecisions: new ReviewDecisionService(_engine.Workspace, store, new FakeClock(), audit));

        JsonObject Start(JsonObject parameters)
        {
            var response = session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.QualityReviewStart, ["params"] = parameters }.ToJsonString()).Response;
            return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
        }

        Start(new JsonObject { ["projectId"] = projectId });
        Assert.Empty(source.Calls);

        var scanned = Start(new JsonObject { ["projectId"] = projectId, ["scanDependencies"] = true });

        Assert.Single(source.Calls);
        Assert.Equal("used", scanned["review"]!["dependencyScan"]!["state"]!.GetValue<string>());
        Assert.Contains(audit.Entries, entry => entry.Action == "quality.reviewed" && entry.Detail.Contains("\"packagesSent\":1", StringComparison.Ordinal));
        Assert.Contains(audit.Entries, entry => entry.Action == "quality.reviewed" && entry.Detail.Contains("\"packagesSent\":0", StringComparison.Ordinal));
    }
}

public sealed class OsvVulnerabilitySourceTests
{
    private sealed class Handler(Func<HttpRequestMessage, string, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Url, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.ToString(), body));
            return reply(request, body);
        }
    }

    private static HttpResponseMessage Json(string text, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };

    private static readonly PackageVersion Lodash = new("npm", "lodash", "4.17.15");

    [Fact]
    public async Task Envia_so_ecossistema_nome_e_versao_ao_host_fixo_e_le_a_gravidade_e_a_correcao()
    {
        var handler = new Handler((request, _) => request.RequestUri!.AbsolutePath == "/v1/querybatch"
            ? Json("{\"results\":[{\"vulns\":[{\"id\":\"GHSA-p6mc-m468-83gw\",\"modified\":\"x\"},{\"id\":\"bad id/../x\"}]}]}")
            : Json("{\"id\":\"GHSA-p6mc-m468-83gw\",\"summary\":\"Prototype Pollution\",\"database_specific\":{\"severity\":\"high\"},\"affected\":[{\"package\":{\"name\":\"lodash\",\"ecosystem\":\"npm\"},\"ranges\":[{\"type\":\"SEMVER\",\"events\":[{\"introduced\":\"0\"},{\"fixed\":\"4.17.21\"}]}]}]}"));
        using var source = new OsvVulnerabilitySource(handler);

        var answers = await source.LookupAsync([Lodash], CancellationToken.None);

        var advisory = Assert.Single(answers[Lodash]);
        Assert.Equal(("GHSA-p6mc-m468-83gw", "HIGH", "4.17.21"), (advisory.Id, advisory.Severity, advisory.FixedIn));
        var query = handler.Requests[0];
        Assert.Equal((HttpMethod.Post, "https://api.osv.dev/v1/querybatch"), (query.Method, query.Url));
        var sent = JsonNode.Parse(query.Body)!["queries"]!.AsArray();
        Assert.Equal("{\"package\":{\"name\":\"lodash\",\"ecosystem\":\"npm\"},\"version\":\"4.17.15\"}", sent[0]!.ToJsonString());
        Assert.Single(sent);
        Assert.Equal("https://api.osv.dev/v1/vulns/GHSA-p6mc-m468-83gw", handler.Requests[1].Url);
        Assert.All(handler.Requests, request => Assert.StartsWith("https://api.osv.dev/", request.Url, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Pacote_sem_vulnerabilidade_volta_com_lista_vazia_e_sem_buscar_detalhe()
    {
        var handler = new Handler((_, _) => Json("{\"results\":[{}]}"));
        using var source = new OsvVulnerabilitySource(handler);

        var answers = await source.LookupAsync([Lodash], CancellationToken.None);

        Assert.Empty(answers[Lodash]);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Detalhe_que_falha_nao_derruba_a_consulta_e_o_aviso_fica_sem_gravidade()
    {
        var handler = new Handler((request, _) => request.RequestUri!.AbsolutePath == "/v1/querybatch"
            ? Json("{\"results\":[{\"vulns\":[{\"id\":\"CVE-2020-8203\"}]}]}")
            : Json("{}", HttpStatusCode.InternalServerError));
        using var source = new OsvVulnerabilitySource(handler);

        var advisory = Assert.Single((await source.LookupAsync([Lodash], CancellationToken.None))[Lodash]);

        Assert.Equal(("CVE-2020-8203", null, null), (advisory.Id, advisory.Severity, advisory.FixedIn));
    }

    [Theory]
    [InlineData(500, "{}", "HTTP_500")]
    [InlineData(200, "isto nÃ£o Ã© json", "INVALID_RESPONSE")]
    [InlineData(200, "{\"results\":[]}", "INVALID_RESPONSE")]
    [InlineData(200, "{\"results\":[{\"vulns\":[{\"id\":7}]}]}", "INVALID_RESPONSE")]
    public async Task Resposta_fora_do_contrato_ou_com_erro_vira_falha_com_codigo_sem_endereco(int status, string body, string code)
    {
        using var source = new OsvVulnerabilitySource(new Handler((_, _) => Json(body, (HttpStatusCode)status)));

        var error = await Assert.ThrowsAsync<VulnerabilitySourceException>(() => source.LookupAsync([Lodash], CancellationToken.None));

        Assert.Equal(code, error.Code);
        Assert.DoesNotContain("osv", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Falha_de_rede_vira_NETWORK()
    {
        using var source = new OsvVulnerabilitySource(new Handler((_, _) => throw new HttpRequestException("https://api.osv.dev/v1/querybatch deu ruim")));

        var error = await Assert.ThrowsAsync<VulnerabilitySourceException>(() => source.LookupAsync([Lodash], CancellationToken.None));

        Assert.Equal("NETWORK", error.Code);
    }

    [Fact]
    public async Task Consulta_grande_e_dividida_em_lotes()
    {
        var packages = Enumerable.Range(0, OsvVulnerabilitySource.BatchSize + 1).Select(index => new PackageVersion("npm", $"p{index}", "1.0.0")).ToList();
        var handler = new Handler((_, body) => Json($"{{\"results\":[{string.Join(",", Enumerable.Repeat("{}", JsonNode.Parse(body)!["queries"]!.AsArray().Count))}]}}"));
        using var source = new OsvVulnerabilitySource(handler);

        var answers = await source.LookupAsync(packages, CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(packages.Count, answers.Count);
    }
}

// SÃ³ roda com MARILIZ_LIVE_OSV=1: consulta pacotes pÃºblicos conhecidos (sem nada de projeto) ao serviÃ§o real.
public sealed class LiveOsvFactAttribute : FactAttribute
{
    public LiveOsvFactAttribute([System.Runtime.CompilerServices.CallerFilePath] string? sourceFilePath = null, [System.Runtime.CompilerServices.CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (Environment.GetEnvironmentVariable("MARILIZ_LIVE_OSV") != "1") Skip = "Consulta ao serviÃ§o real: defina MARILIZ_LIVE_OSV=1 para rodar (envia sÃ³ pacotes pÃºblicos de exemplo).";
    }
}

public sealed class OsvLiveTests
{
    [LiveOsvFact]
    public async Task Pacotes_publicos_conhecidos_voltam_com_vulnerabilidade_nos_cinco_ecossistemas()
    {
        using var source = new OsvVulnerabilitySource();
        PackageVersion[] known =
        [
            new("npm", "lodash", "4.17.15"), new("PyPI", "requests", "2.19.0"), new("Go", "golang.org/x/text", "0.3.5"),
            new("NuGet", "Newtonsoft.Json", "12.0.1"), new("crates.io", "time", "0.1.40")
        ];

        var answers = await source.LookupAsync(known, CancellationToken.None);

        Assert.All(known, package => Assert.NotEmpty(answers[package]));
        Assert.Contains(answers[known[0]], advisory => advisory.FixedIn is not null);
    }
}
