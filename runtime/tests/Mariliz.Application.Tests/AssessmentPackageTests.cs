using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Package;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// O pacote da avaliação (zip em Downloads) e o comentário da pessoa sobre uma evidência. O pacote leva só o que o resultado registrou e ainda
// confere com o hash, nunca a senha da credencial de teste, e avisa quando o ambiente não é local.
public sealed class AssessmentPackageTests : IDisposable
{
    private const string Password = "Zx9-senha/secreta&de teste";

    private const string Home = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "home", "title": "Abrir o painel", "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } },
            { "kind": "console_clean" } ] } ] }
        """;

    private const string Login = """
        { "contract": "quality.plan.v1", "scenarios": [ { "id": "login", "title": "Entrar", "writes": [ { "method": "POST", "path": "/login" } ], "steps": [
            { "kind": "open", "path": "/" },
            { "kind": "fill", "target": { "by": "label", "value": "E-mail" }, "secret": "username" },
            { "kind": "fill", "target": { "by": "label", "value": "Senha" }, "secret": "password" },
            { "kind": "click", "target": { "by": "role", "role": "button", "value": "Entrar" } },
            { "kind": "wait_text", "text": "Bem-vinda" } ] } ] }
        """;

    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly string _downloadsDir = Path.Combine(Path.GetTempPath(), "spock-downloads-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeBrowserDriver _driver = new();
    private readonly MemoryAudit _audit = new();
    private readonly AssessmentSecrets _secrets;
    private readonly FileAssessmentStore _store;
    private readonly QualityAssessmentService _service;
    private readonly AssessmentExecutionService _execution;
    private readonly EvidenceCommentService _comments;
    private readonly AssessmentPackageService _package;
    private readonly string _projectId;
    private int _shots;

    public AssessmentPackageTests()
    {
        Directory.CreateDirectory(_downloadsDir);
        _secrets = new AssessmentSecrets(_clock);
        _store = new FileAssessmentStore(_project.DataDir);
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.Loopback];
        _resolver.Hosts["homologacao.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];
        _service = new QualityAssessmentService(Workspace(), new GitRepositoryReader(new InterceptingRunner()), _store, new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), new FakeProbe(), _clock), _secrets, _clock, _audit);
        _execution = new AssessmentExecutionService(_service, _store, new ScenarioExecutor(_driver, new NetworkScopeGuard(_resolver), _store, _secrets, _clock, null),
            new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
        _comments = new EvidenceCommentService(_service, _store, new FileEvidenceCommentStore(_project.DataDir), _secrets, _clock, _audit);
        _package = new AssessmentPackageService(_service, _store, _comments, new FixedDownloads(_downloadsDir), _secrets, _clock, _audit);
        _driver.PageFactory = page => page.Shot = NextImage;
    }

    public void Dispose()
    {
        _project.Dispose();
        if (Directory.Exists(_downloadsDir)) Directory.Delete(_downloadsDir, recursive: true);
    }

    private sealed class FixedDownloads(string folder) : IDownloadsFolder
    {
        public string Resolve() => folder;
    }

    private EvidenceShot NextImage() => new([.. PngHeader, .. BitConverter.GetBytes(++_shots)], null);

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private async Task<(string Id, ExecutionRecord Execution)> Finished(string plan = Home, string kind = EnvironmentKinds.Local, string url = "http://localhost:3000",
        Action<string>? beforeRun = null)
    {
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(kind, url, [], [], false), CancellationToken.None)).Assessment.Id;
        var submission = _execution.SetPlan(_projectId, id, JsonNode.Parse(plan));
        Assert.True(submission.Accepted);
        beforeRun?.Invoke(id);
        var run = _execution.Start(_projectId, id, submission.Stored!.Hash, ["login"]);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        return (id, _execution.GetExecution(_projectId, id)!);
    }

    // A execução descarta a credencial ao terminar; quem exporta ou comenta depois a tem de volta na memória, que é o caso em que a redação vale.
    private async Task<(string Id, ExecutionRecord Execution)> FinishedWithCredentials()
    {
        var finished = await Finished(Login);
        _service.SetCredentials(_projectId, finished.Id, "ana.teste@exemplo.test", Password);
        return finished;
    }

    private static Dictionary<string, byte[]> Unzip(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return zip.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var stream = entry.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return memory.ToArray();
        });
    }

    private static string Text(byte[] data) => Encoding.UTF8.GetString(data);

    private string EvidenceFolder(string id, string scenario) => Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id, "evidence", scenario);

    [Fact]
    public async Task O_pacote_leva_o_relatorio_as_evidencias_o_manifesto_e_o_leiame_na_pasta_Downloads()
    {
        var (id, execution) = await Finished();

        var result = _package.Export(_projectId, id, acknowledgeNonLocal: false);

        Assert.Equal(_downloadsDir, Path.GetDirectoryName(result.Path));
        Assert.StartsWith("spock-avaliacao-" + id, result.FileName, StringComparison.Ordinal);
        Assert.EndsWith(".zip", result.FileName, StringComparison.Ordinal);
        var files = Unzip(result.Path);
        Assert.Contains("relatorio.md", files.Keys);
        Assert.Contains("manifest.json", files.Keys);
        Assert.Contains("LEIAME.txt", files.Keys);
        var registered = execution.Scenarios.SelectMany(scenario => scenario.Evidence).ToList();
        Assert.All(registered, item => Assert.Contains("evidencias/" + item.File["evidence/".Length..], files.Keys));
        Assert.Equal(registered.Count + 3, files.Count);
        Assert.Equal(files.Count, result.Files);
        Assert.False(result.NonLocal);
        Assert.Empty(Directory.EnumerateFiles(_downloadsDir, "*.tmp"));
    }

    [Fact]
    public async Task O_manifesto_amarra_cada_arquivo_ao_cenario_ao_passo_e_ao_hash_do_resultado()
    {
        var (id, execution) = await Finished();

        var files = Unzip(_package.Export(_projectId, id, false).Path);

        var manifest = JsonNode.Parse(Text(files["manifest.json"]))!;
        Assert.Equal(AssessmentPackageService.Contract, manifest["contract"]!.GetValue<string>());
        Assert.Equal(execution.RunId, manifest["runId"]!.GetValue<string>());
        Assert.Equal(execution.PlanHash, manifest["planHash"]!.GetValue<string>());
        var listed = manifest["files"]!.AsArray().Select(node => node!.AsObject()).ToList();
        foreach (var evidence in execution.Scenarios.SelectMany(scenario => scenario.Evidence))
        {
            var entry = listed.Single(item => item["path"]!.GetValue<string>() == "evidencias/" + evidence.File["evidence/".Length..]);
            Assert.Equal(evidence.Sha256, entry["sha256"]!.GetValue<string>());
            Assert.Equal(evidence.StepIndex, entry["stepIndex"]!.GetValue<int>());
            Assert.Equal("home", entry["scenarioId"]!.GetValue<string>());
        }
        foreach (var item in listed)
            Assert.Equal(item["sha256"]!.GetValue<string>(), Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(files[item["path"]!.GetValue<string>()])).ToLowerInvariant());
    }

    [Fact]
    public async Task Um_arquivo_largado_na_pasta_das_evidencias_nao_entra_no_pacote()
    {
        var (id, _) = await Finished();
        File.WriteAllBytes(Path.Combine(EvidenceFolder(id, "home"), "77-solto.png"), [.. PngHeader, 9, 9]);

        var files = Unzip(_package.Export(_projectId, id, false).Path);

        Assert.DoesNotContain(files.Keys, name => name.Contains("77-solto", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Uma_imagem_alterada_depois_de_gravada_fica_de_fora_e_o_manifesto_diz_por_que()
    {
        var (id, execution) = await Finished();
        var shot = execution.Scenarios.SelectMany(scenario => scenario.Evidence).First(item => item.Kind == "screenshot");
        File.WriteAllBytes(Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id, shot.File.Replace('/', Path.DirectorySeparatorChar)), [1, 2, 3]);

        var result = _package.Export(_projectId, id, false);

        var files = Unzip(result.Path);
        Assert.DoesNotContain("evidencias/" + shot.File["evidence/".Length..], files.Keys);
        var omission = Assert.Single(result.Omitted);
        Assert.Equal(shot.File, omission.File);
        Assert.Equal(PackageReasons.HashMismatch, omission.Reason);
        var manifest = JsonNode.Parse(Text(files["manifest.json"]))!;
        Assert.Equal(PackageReasons.HashMismatch, manifest["omitted"]![0]!["reason"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_senha_da_credencial_de_teste_nao_aparece_em_nenhum_arquivo_do_pacote()
    {
        var (id, _) = await FinishedWithCredentials();

        var files = Unzip(_package.Export(_projectId, id, false).Path);

        Assert.NotEmpty(files);
        Assert.All(files, file => Assert.DoesNotContain(Password, Encoding.UTF8.GetString(file.Value), StringComparison.Ordinal));
    }

    [Fact]
    public async Task Um_texto_de_evidencia_que_ainda_tem_a_senha_fica_de_fora_inteiro()
    {
        var (id, execution) = await FinishedWithCredentials();
        var stored = _store.WriteEvidence(_projectId, id, "login", "09-extra.txt", "a página mostrou " + Password);
        var extra = new EvidenceRef("login-09-extra", "snapshot", stored.File, stored.Sha256, stored.Bytes, 0, _clock.UtcNow);
        _store.SaveExecution(_projectId, id, execution with { Scenarios = [execution.Scenarios[0] with { Evidence = [.. execution.Scenarios[0].Evidence, extra] }] });

        var result = _package.Export(_projectId, id, false);

        Assert.DoesNotContain(Unzip(result.Path).Keys, name => name.EndsWith("09-extra.txt", StringComparison.Ordinal));
        var omission = Assert.Single(result.Omitted);
        Assert.Equal(PackageReasons.SecretFound, omission.Reason);
    }

    [Fact]
    public async Task Ambiente_que_nao_e_local_exige_o_aviso_confirmado_e_o_pacote_diz_isso()
    {
        var (id, _) = await Finished(kind: EnvironmentKinds.Staging, url: "https://homologacao.exemplo.test");

        var preview = _package.Preview(_projectId, id);
        var refused = Assert.Throws<EngineException>(() => _package.Export(_projectId, id, acknowledgeNonLocal: false));
        var result = _package.Export(_projectId, id, acknowledgeNonLocal: true);

        Assert.True(preview.NonLocal);
        Assert.Equal(PackageErrors.NeedsAcknowledgement, refused.Code);
        Assert.True(result.NonLocal);
        Assert.Equal([result.Path], Directory.EnumerateFiles(_downloadsDir, "*.zip"));
        var files = Unzip(result.Path);
        Assert.Contains("dados pessoais", Text(files["LEIAME.txt"]), StringComparison.Ordinal);
        Assert.False(JsonNode.Parse(Text(files["manifest.json"]))!["environment"]!["local"]!.GetValue<bool>());
    }

    [Fact]
    public async Task A_previa_conta_o_que_vai_no_pacote_sem_gravar_nada()
    {
        var (id, execution) = await Finished();

        var preview = _package.Preview(_projectId, id);

        Assert.Equal(_downloadsDir, preview.Folder);
        Assert.Equal(execution.Scenarios.SelectMany(scenario => scenario.Evidence).Count() + 3, preview.Files);
        Assert.Equal(3, preview.Images);
        Assert.False(preview.NonLocal);
        Assert.Empty(Directory.EnumerateFiles(_downloadsDir));
    }

    [Fact]
    public async Task Gerar_de_novo_nunca_sobrescreve_o_pacote_anterior()
    {
        var (id, _) = await Finished();

        var first = _package.Export(_projectId, id, false);
        var second = _package.Export(_projectId, id, false);

        Assert.NotEqual(first.Path, second.Path);
        Assert.True(File.Exists(first.Path));
        Assert.True(File.Exists(second.Path));
    }

    [Fact]
    public async Task Sem_resultado_ou_com_a_execucao_em_andamento_nao_ha_pacote()
    {
        var id = (await _service.CreateAsync(_projectId, new EnvironmentInput(EnvironmentKinds.Local, "http://localhost:3000", [], [], false), CancellationToken.None)).Assessment.Id;
        Assert.Equal(PackageErrors.NoResult, Assert.Throws<EngineException>(() => _package.Export(_projectId, id, false)).Code);

        var (finished, execution) = await Finished();
        _store.SaveExecution(_projectId, finished, execution with { State = ExecutionStates.Running });

        Assert.Equal(PackageErrors.Running, Assert.Throws<EngineException>(() => _package.Export(_projectId, finished, false)).Code);
        Assert.Empty(Directory.EnumerateFiles(_downloadsDir));
    }

    [Fact]
    public async Task O_comentario_de_um_passo_grava_troca_e_sai_com_texto_vazio()
    {
        var (id, _) = await Finished();

        var first = _comments.Set(_projectId, id, "home", 1, "  O título veio certo.  ");
        _comments.Set(_projectId, id, "home", 2, "Console sem erros.");
        var replaced = _comments.Set(_projectId, id, "home", 1, "O título veio certo, mas o ícone não carregou.");
        var cleared = _comments.Set(_projectId, id, "home", 2, "");

        Assert.Equal("O título veio certo.", first.Comments.Single().Text);
        Assert.Equal(2, replaced.Comments.Count);
        Assert.Equal("O título veio certo, mas o ícone não carregou.", Assert.Single(replaced.Comments, comment => comment.StepIndex == 1).Text);
        Assert.Single(cleared.Comments);
        Assert.Equal([1], _comments.List(_projectId, id).Select(comment => comment.StepIndex));
    }

    [Fact]
    public async Task O_comentario_passa_pela_redacao_e_a_auditoria_nao_guarda_o_texto()
    {
        var (id, _) = await FinishedWithCredentials();

        var set = _comments.Set(_projectId, id, "login", 4, "Entrei com a senha " + Password + " e deu certo.");

        Assert.True(set.Redacted);
        var text = Assert.Single(set.Comments).Text;
        Assert.DoesNotContain(Password, text, StringComparison.Ordinal);
        Assert.Contains(Mariliz.Core.Policy.ValueRedactor.Marker, text, StringComparison.Ordinal);
        Assert.DoesNotContain(_audit.Entries, entry => entry.Detail.Contains("Entrei com", StringComparison.Ordinal) || entry.Detail.Contains(Password, StringComparison.Ordinal));
        Assert.Contains(_audit.Entries, entry => entry.Action == "quality.evidence_commented");
    }

    [Fact]
    public async Task Comentario_de_passo_que_nao_existe_ou_grande_demais_e_recusado()
    {
        var (id, _) = await Finished();

        Assert.Equal(PackageErrors.CommentTarget, Assert.Throws<EngineException>(() => _comments.Set(_projectId, id, "home", 9, "x")).Code);
        Assert.Equal(PackageErrors.CommentTarget, Assert.Throws<EngineException>(() => _comments.Set(_projectId, id, "outro", 0, "x")).Code);
        Assert.Equal(PackageErrors.CommentTooLong, Assert.Throws<EngineException>(() => _comments.Set(_projectId, id, "home", 0, new string('a', EvidenceCommentService.MaxLength + 1))).Code);
        Assert.Empty(_comments.List(_projectId, id));
    }

    [Fact]
    public async Task Os_comentarios_vao_no_pacote_e_uma_nova_execucao_os_deixa_para_tras()
    {
        var (id, _) = await Finished();
        _comments.Set(_projectId, id, "home", 0, "A página abriu rápido.");

        var files = Unzip(_package.Export(_projectId, id, false).Path);

        Assert.Contains("A página abriu rápido.", Text(files["comentarios.md"]), StringComparison.Ordinal);
        var withComment = JsonNode.Parse(Text(files["manifest.json"]))!["files"]!.AsArray().Select(node => node!.AsObject())
            .Where(item => item["comment"] is not null).ToList();
        Assert.NotEmpty(withComment);
        Assert.All(withComment, item => Assert.Equal(0, item["stepIndex"]!.GetValue<int>()));

        var stored = _store.FindPlan(_projectId, id)!;
        var run = _execution.Start(_projectId, id, stored.Hash, ["login"]);
        await run.Completion!.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Empty(_comments.List(_projectId, id));
        Assert.DoesNotContain("comentarios.md", Unzip(_package.Export(_projectId, id, false).Path).Keys);
    }

    [Fact]
    public async Task Apagar_a_avaliacao_apaga_os_comentarios()
    {
        var (id, _) = await Finished();
        _comments.Set(_projectId, id, "home", 0, "Guardar isto.");
        var file = Path.Combine(_project.DataDir, "projects", _projectId, "assessments", id, "comments.json");
        Assert.True(File.Exists(file));

        _service.Remove(_projectId, id);

        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task O_protocolo_gera_o_pacote_e_comenta_e_confere_o_formato_das_respostas()
    {
        var (id, _) = await Finished();
        var session = new EngineSession("test", workspace: Workspace(), qualityAssessment: _service, qualityExecution: _execution, qualityPackage: _package, qualityComments: _comments);
        JsonObject Ask(string method, JsonObject args) => session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = args
        }.ToJsonString()).Response;
        JsonObject Args(Action<JsonObject>? more = null)
        {
            var args = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };
            more?.Invoke(args);
            return args;
        }

        var comment = Ask(ProtocolMethods.QualityEvidenceCommentSet, Args(a => { a["scenarioId"] = "home"; a["stepIndex"] = 1; a["text"] = "Título certo."; }));
        var comments = Ask(ProtocolMethods.QualityEvidenceComments, Args());
        var preview = Ask(ProtocolMethods.QualityPackagePreview, Args());
        var export = Ask(ProtocolMethods.QualityPackageExport, Args());
        var cleared = Ask(ProtocolMethods.QualityEvidenceCommentSet, Args(a => { a["scenarioId"] = "home"; a["stepIndex"] = 1; }));

        Assert.Equal("Título certo.", comment["result"]!["comments"]![0]!["text"]!.GetValue<string>());
        Assert.False(comment["result"]!["redacted"]!.GetValue<bool>());
        Assert.Single(comments["result"]!["comments"]!.AsArray());
        Assert.True(File.Exists(export["result"]!["package"]!["path"]!.GetValue<string>()));
        Assert.Empty(cleared["result"]!["comments"]!.AsArray());
        GoldenFixtures.Check("quality-evidence-comment-set", comment["result"]!.AsObject());
        GoldenFixtures.Check("quality-package-preview", preview["result"]!.AsObject());
        GoldenFixtures.Check("quality-package-export", export["result"]!.AsObject());
    }

    [Fact]
    public async Task O_protocolo_recusa_o_pacote_de_ambiente_remoto_sem_o_aviso_confirmado()
    {
        var (id, _) = await Finished(kind: EnvironmentKinds.Staging, url: "https://homologacao.exemplo.test");
        var session = new EngineSession("test", workspace: Workspace(), qualityAssessment: _service, qualityExecution: _execution, qualityPackage: _package, qualityComments: _comments);

        var answer = session.Handle(new JsonObject
        {
            ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = ProtocolMethods.QualityPackageExport,
            ["params"] = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id }
        }.ToJsonString()).Response;

        Assert.Equal(PackageErrors.NeedsAcknowledgement, answer["error"]!["code"]!.GetValue<string>());
        Assert.Empty(Directory.EnumerateFiles(_downloadsDir));
    }

    [Fact]
    public void A_pasta_Downloads_deste_computador_existe_e_e_um_caminho_absoluto()
    {
        var folder = new DownloadsFolder().Resolve();

        Assert.True(Path.IsPathRooted(folder));
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public void Os_metodos_do_pacote_so_a_interface_chama_e_so_os_de_arquivo_sao_lentos()
    {
        Assert.Equal(4, ProtocolMethods.QualityPackage.Count);
        Assert.All(ProtocolMethods.QualityPackage, method => Assert.StartsWith("quality.assessment.", method, StringComparison.Ordinal));
        Assert.Contains(ProtocolMethods.QualityPackageExport, ProtocolMethods.Slow);
        Assert.Contains(ProtocolMethods.QualityPackagePreview, ProtocolMethods.Slow);
        Assert.DoesNotContain(ProtocolMethods.QualityEvidenceCommentSet, ProtocolMethods.Slow);
        Assert.DoesNotContain(ProtocolMethods.QualityEvidenceComments, ProtocolMethods.Slow);
    }
}
