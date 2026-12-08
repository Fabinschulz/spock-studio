using System.Net;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// A fundação da avaliação do sistema: o ambiente é negado por padrão, a conferência só conecta no que a regra aceitou, e a
// credencial de teste existe só na memória. Rede e DNS são dublês aqui; a sonda de verdade está em EnvironmentProbeTests.
public sealed class QualityAssessmentTests : IDisposable
{
    private const string Username = "ana.teste@exemplo.test";
    private const string Password = "Zx9-senha/secreta&de teste";
    private const string Local = "http://localhost:3000";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly FakeClock _clock = new();
    private readonly MemoryAudit _audit = new();
    private readonly FakeResolver _resolver = new();
    private readonly FakeProbe _probe = new();
    private readonly AssessmentSecrets _secrets;
    private readonly string _projectId;

    public QualityAssessmentTests()
    {
        _secrets = new AssessmentSecrets(_clock);
        _projectId = Workspace().Authorize(_project.Root).Project!.ProjectId;
        _resolver.Hosts["localhost"] = [IPAddress.IPv6Loopback, IPAddress.Loopback];
    }

    public void Dispose() => _project.Dispose();

    private WorkspaceAuthorizer Workspace() => new(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));

    private QualityAssessmentService Service(AssessmentSecrets? secrets = null) =>
        new(Workspace(), new GitRepositoryReader(new InterceptingRunner()), new FileAssessmentStore(_project.DataDir), new EnvironmentPolicy(_resolver),
            new EnvironmentChecker(new NetworkScopeGuard(_resolver), _probe, _clock), secrets ?? _secrets, _clock, _audit);

    private static EnvironmentInput Input(string kind = EnvironmentKinds.Local, string baseUrl = Local, string[]? allowed = null, string[]? readOnly = null, bool privateNetwork = false) =>
        new(kind, baseUrl, allowed ?? [], readOnly ?? [], privateNetwork);

    private Task<AssessmentView> Create(EnvironmentInput? input = null) => Service().CreateAsync(_projectId, input ?? Input(), CancellationToken.None);

    private async Task<string> Refused(EnvironmentInput input) =>
        (await Assert.ThrowsAsync<EngineException>(() => Create(input))).Code;

    private string AssessmentsFolder => Path.Combine(_project.DataDir, "projects", _projectId, "assessments");

    private static string EverythingUnder(string folder) => !Directory.Exists(folder)
        ? ""
        : string.Join("\n", Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Select(File.ReadAllText));

    [Fact]
    public async Task Ambiente_local_que_responde_cria_a_avaliacao_com_o_ambiente_conferido()
    {
        var view = await Create();

        var record = view.Assessment;
        Assert.Equal((AssessmentContract.Version, AssessmentStates.Open, EnvironmentKinds.Local), (record.Contract, record.State, record.Environment.Kind));
        Assert.True(AssessmentIds.IsValid(record.Id));
        Assert.Equal("http://localhost:3000/", record.Environment.BaseUrl);
        Assert.Equal(["http://localhost:3000"], record.Environment.AllowedOrigins);
        Assert.Equal(["127.0.0.1", "::1"], Assert.Single(record.Environment.Pinned).Addresses);
        Assert.Equal((true, 200, null), (record.Check.Reachable, record.Check.Status, record.Check.ProblemCode));
        Assert.Equal(StageNames.All, record.Stages.Select(stage => stage.Name));
        Assert.Equal(StageStates.Done, record.Stages[0].State);
        Assert.All(record.Stages.Skip(1), stage => Assert.Equal(StageStates.Pending, stage.State));
        Assert.Equal(new CredentialStatus(false, null), view.Credentials);
        Assert.True(File.Exists(Path.Combine(AssessmentsFolder, record.Id, "assessment.json")));
    }

    [Fact]
    public async Task Nada_e_escrito_no_projeto()
    {
        var before = _project.Fingerprint();

        var view = await Create();
        Service().SetCredentials(_projectId, view.Assessment.Id, Username, Password);
        await Service().RecheckAsync(_projectId, view.Assessment.Id, CancellationToken.None);

        Assert.Equal(before, _project.Fingerprint());
    }

    // O servidor de desenvolvimento costuma escutar só no IPv4, e "localhost" resolve primeiro para o IPv6.
    [Fact]
    public async Task A_conferencia_tenta_cada_endereco_conferido_ate_um_responder()
    {
        _probe.Reply = (_, address) => address.Equals(IPAddress.Loopback) ? new ProbeReply(200, null, false) : throw new EnvironmentProbeException(ProbeFailures.Refused);

        var view = await Create();

        Assert.True(view.Assessment.Check.Reachable);
        Assert.Equal([IPAddress.IPv6Loopback, IPAddress.Loopback], _probe.Calls.Select(call => call.Address));
    }

    [Fact]
    public async Task Producao_nao_e_um_tipo_de_ambiente()
    {
        Assert.Equal(AssessmentErrors.ProductionNotSupported, await Refused(Input(kind: "production", baseUrl: "https://app.exemplo.test")));
        Assert.Equal(AssessmentErrors.EnvironmentInvalid, await Refused(Input(kind: "prod")));
        Assert.Empty(_probe.Calls);
        Assert.Empty(_resolver.Calls);
        Assert.False(Directory.Exists(AssessmentsFolder));
    }

    [Theory]
    [InlineData("localhost:3000")]
    [InlineData("ftp://localhost/")]
    [InlineData("http://ana:segredo@localhost:3000/")]
    [InlineData("http://localhost:3000/?token=abc")]
    [InlineData("http://localhost:3000/#/inicio")]
    public async Task Endereco_base_invalido_e_recusado(string baseUrl) =>
        Assert.Equal(AssessmentErrors.UrlInvalid, await Refused(Input(baseUrl: baseUrl)));

    [Fact]
    public async Task Origem_extra_precisa_ser_so_esquema_nome_e_porta() =>
        Assert.Equal(AssessmentErrors.OriginInvalid, await Refused(Input(allowed: ["https://api.exemplo.test/v1"])));

    // Recusa de regra: nada é gravado e nenhuma conexão é aberta.
    [Fact]
    public async Task Ambiente_local_apontando_para_fora_do_computador_e_recusado()
    {
        _resolver.Hosts["app.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];

        Assert.Equal(NetworkDenials.NotLocal, await Refused(Input(baseUrl: "http://app.exemplo.test:3000")));
        Assert.Empty(_probe.Calls);
        Assert.False(Directory.Exists(AssessmentsFolder));
    }

    [Fact]
    public async Task Fora_do_ambiente_local_o_proprio_computador_e_recusado() =>
        Assert.Equal(NetworkDenials.Loopback, await Refused(Input(kind: EnvironmentKinds.Staging)));

    [Fact]
    public async Task Rede_interna_so_com_a_autorizacao_explicita()
    {
        _resolver.Hosts["hml.interno.test"] = [IPAddress.Parse("10.20.0.7")];
        var input = Input(kind: EnvironmentKinds.Staging, baseUrl: "https://hml.interno.test");

        Assert.Equal(NetworkDenials.Private, await Refused(input));

        var view = await Create(input with { AllowPrivateNetwork = true });
        Assert.Equal(["10.20.0.7"], Assert.Single(view.Assessment.Environment.Pinned).Addresses);
        Assert.Equal(IPAddress.Parse("10.20.0.7"), Assert.Single(_probe.Calls).Address);
    }

    [Theory]
    [InlineData("http://169.254.169.254")]
    [InlineData("http://[fd00:ec2::254]")]
    [InlineData("http://metadata.google.internal")]
    public async Task Servico_de_metadados_nunca_entra_num_ambiente_nem_como_origem_extra(string origin)
    {
        _resolver.Hosts["metadata.google.internal"] = [IPAddress.Parse("169.254.169.254")];

        Assert.Equal(NetworkDenials.Metadata, await Refused(Input(allowed: [origin], privateNetwork: true)));
        Assert.Equal(NetworkDenials.Metadata, await Refused(Input(kind: EnvironmentKinds.Other, baseUrl: origin, privateNetwork: true)));
        Assert.Empty(_probe.Calls);
    }

    [Fact]
    public async Task Nome_que_aponta_para_metadados_e_recusado_mesmo_com_nome_inocente()
    {
        _resolver.Hosts["cdn.exemplo.test"] = [IPAddress.Parse("169.254.169.254")];

        Assert.Equal(NetworkDenials.Metadata, await Refused(Input(readOnly: ["https://cdn.exemplo.test"], privateNetwork: true)));
    }

    [Fact]
    public async Task Origem_extra_que_nao_resolve_e_recusada() =>
        Assert.Equal(NetworkDenials.Unresolved, await Refused(Input(allowed: ["https://nao-existe.exemplo.test"])));

    [Fact]
    public async Task Mais_origens_que_o_limite_e_recusado() =>
        Assert.Equal(AssessmentErrors.TooManyOrigins,
            await Refused(Input(allowed: [.. Enumerable.Range(0, EnvironmentPolicy.MaxOrigins).Select(index => $"https://s{index}.exemplo.test")])));

    [Fact]
    public async Task Redirecionamento_dentro_do_ambiente_e_seguido_e_o_login_vira_sinal()
    {
        _probe.Reply = (url, _) => url.AbsolutePath == "/" ? new ProbeReply(302, "/entrar?voltar=%2F", false) : new ProbeReply(200, null, false);

        var check = (await Create()).Assessment.Check;

        Assert.Equal((true, 200, "http://localhost:3000/entrar", null), (check.Reachable, check.Status, check.FinalUrl, check.ProblemCode));
        Assert.Equal(new RedirectHop(302, "http://localhost:3000/", "http://localhost:3000/entrar"), Assert.Single(check.Redirects));
        Assert.Equal(AuthenticationHints.LoginRedirect, check.AuthenticationHint);
    }

    [Theory]
    [InlineData("https://login.terceiro.test/authorize?client=1", NetworkDenials.Origin)]
    [InlineData("http://169.254.169.254/latest/meta-data/", NetworkDenials.Origin)]
    [InlineData("file:///etc/passwd", NetworkDenials.Scheme)]
    public async Task Redirecionamento_para_fora_do_ambiente_e_relatado_e_nao_seguido(string location, string expected)
    {
        _probe.Reply = (_, _) => new ProbeReply(302, location, false);

        var record = (await Create()).Assessment;

        Assert.Equal((true, expected), (record.Check.Reachable, record.Check.ProblemCode));
        Assert.Equal(StageStates.Blocked, record.Stages[0].State);
        Assert.NotNull(record.Stages[0].Reason);
        // Só o endereço base foi consultado: o destino do redirecionamento nunca recebeu conexão nem consulta de DNS.
        Assert.All(_probe.Calls, call => Assert.Equal("localhost", call.Url.Host));
        Assert.Equal(["localhost"], _resolver.Calls.Distinct());
        // O que se guarda do destino não leva a consulta, que pode carregar um token.
        Assert.DoesNotContain("client=1", EverythingUnder(AssessmentsFolder), StringComparison.Ordinal);
    }

    // O destino do redirecionamento é gravado antes de a regra recusá-lo: o que se grava não pode levar o usuário e a senha dele.
    [Fact]
    public async Task Redirecionamento_com_usuario_e_senha_e_barrado_e_a_credencial_nao_e_gravada()
    {
        _probe.Reply = (_, _) => new ProbeReply(302, "http://svc:S3cr3t-do-servico@localhost:3000/painel", false);

        var view = await Create();

        Assert.Equal(NetworkDenials.UrlCredentials, view.Assessment.Check.ProblemCode);
        Assert.Equal("http://localhost:3000/painel", Assert.Single(view.Assessment.Check.Redirects).To);
        var written = EverythingUnder(AssessmentsFolder) + Mariliz.Application.Integrations.IntegrationJson.Node(view)!.ToJsonString();
        Assert.DoesNotContain("S3cr3t", written, StringComparison.Ordinal);
        Assert.DoesNotContain("svc", written, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Redirecionamento_que_nao_e_um_endereco_e_relatado_como_invalido()
    {
        _probe.Reply = (_, _) => new ProbeReply(302, "http://[", false);

        Assert.Equal(CheckProblems.RedirectInvalid, (await Create()).Assessment.Check.ProblemCode);
    }

    // Religação de DNS no ambiente local: o nome era deste computador na criação e depois aponta para um servidor de fora.
    [Fact]
    public async Task Nome_local_que_passa_a_apontar_para_fora_bloqueia_a_conferencia_sem_conexao()
    {
        _resolver.Hosts["app.dev.test"] = [IPAddress.Loopback];
        var created = await Create(Input(baseUrl: "http://app.dev.test:3000"));
        Assert.False(Assert.Single(created.Assessment.Environment.Pinned).PublicAllowed);
        _probe.Calls.Clear();

        _resolver.Hosts["app.dev.test"] = [IPAddress.Parse("93.184.216.34")];
        var rechecked = await Service().RecheckAsync(_projectId, created.Assessment.Id, CancellationToken.None);

        Assert.Equal(NetworkDenials.AddressChanged, rechecked.Assessment.Check.ProblemCode);
        Assert.Empty(_probe.Calls);
    }

    [Theory]
    [InlineData("http://[64:ff9b::7f00:1]:8080", NetworkDenials.Address)]
    [InlineData("http://[2002:7f00:1::1]:8080", NetworkDenials.Address)]
    [InlineData("http://[2002:a9fe:a9fe::1]", NetworkDenials.Metadata)]
    [InlineData("http://168.63.129.16", NetworkDenials.Metadata)]
    public async Task Endereco_embutido_ou_de_credenciais_de_nuvem_nao_passa_por_local_nem_por_publico(string baseUrl, string expected)
    {
        Assert.Equal(expected, await Refused(Input(baseUrl: baseUrl, privateNetwork: true)));
        Assert.Equal(expected, await Refused(Input(kind: EnvironmentKinds.Other, baseUrl: baseUrl, privateNetwork: true)));
        Assert.Empty(_probe.Calls);
    }

    // A conferência demora e roda fora do laço do protocolo; cancelar ou apagar no meio não pode ser desfeito por ela.
    [Fact]
    public async Task Conferencia_que_termina_depois_do_cancelamento_nao_reabre_a_avaliacao()
    {
        var id = (await Create()).Assessment.Id;
        _probe.Reply = (_, _) =>
        {
            Service().Cancel(_projectId, id);
            return new ProbeReply(200, null, false);
        };

        var refused = await Assert.ThrowsAsync<EngineException>(() => Service().RecheckAsync(_projectId, id, CancellationToken.None));

        Assert.Equal(AssessmentErrors.Closed, refused.Code);
        Assert.Equal(AssessmentStates.Cancelled, Service().Detail(_projectId, id).Assessment.State);
    }

    [Fact]
    public async Task Conferencia_que_termina_depois_de_apagada_nao_recria_a_avaliacao()
    {
        var id = (await Create()).Assessment.Id;
        _probe.Reply = (_, _) =>
        {
            Service().Remove(_projectId, id);
            return new ProbeReply(200, null, false);
        };

        var refused = await Assert.ThrowsAsync<EngineException>(() => Service().RecheckAsync(_projectId, id, CancellationToken.None));

        Assert.Equal(AssessmentErrors.NotFound, refused.Code);
        Assert.False(Directory.Exists(Path.Combine(AssessmentsFolder, id)));
    }

    [Fact]
    public async Task Redirecionamento_sem_fim_para_no_limite()
    {
        var hop = 0;
        _probe.Reply = (_, _) => new ProbeReply(302, $"/volta-{hop++}", false);

        var check = (await Create()).Assessment.Check;

        Assert.Equal(CheckProblems.RedirectLoop, check.ProblemCode);
        Assert.Equal(EnvironmentChecker.MaxRedirects + 1, _probe.Calls.Count(call => call.Address.Equals(IPAddress.IPv6Loopback)));
    }

    [Theory]
    [InlineData(ProbeFailures.Refused, CheckProblems.Unreachable)]
    [InlineData(ProbeFailures.Timeout, CheckProblems.Timeout)]
    [InlineData(ProbeFailures.Tls, CheckProblems.Tls)]
    public async Task Aplicacao_que_nao_responde_deixa_a_avaliacao_gravada_e_bloqueada(string failure, string expected)
    {
        _probe.Reply = (_, _) => throw new EnvironmentProbeException(failure);

        var record = (await Create()).Assessment;

        Assert.Equal((false, null, expected), (record.Check.Reachable, record.Check.Status, record.Check.ProblemCode));
        Assert.Equal(StageStates.Blocked, record.Stages[0].State);
        Assert.NotNull(Service().Detail(_projectId, record.Id));
    }

    [Fact]
    public async Task Erro_do_servidor_bloqueia_e_pedido_de_login_e_so_um_sinal()
    {
        _probe.Reply = (_, _) => new ProbeReply(503, null, false);
        Assert.Equal(CheckProblems.ServerError, (await Create()).Assessment.Check.ProblemCode);

        _probe.Reply = (_, _) => new ProbeReply(401, null, true);
        var check = (await Create()).Assessment.Check;
        Assert.Equal((null, AuthenticationHints.Challenge), (check.ProblemCode, check.AuthenticationHint));
    }

    // Religação de DNS entre a criação e uma conferência posterior: o nome passa a apontar para outro endereço interno.
    [Fact]
    public async Task Nome_que_muda_de_endereco_interno_depois_da_criacao_bloqueia_a_conferencia()
    {
        _resolver.Hosts["hml.interno.test"] = [IPAddress.Parse("10.20.0.7")];
        var created = await Create(Input(kind: EnvironmentKinds.Staging, baseUrl: "https://hml.interno.test", privateNetwork: true));
        _probe.Calls.Clear();

        _resolver.Hosts["hml.interno.test"] = [IPAddress.Parse("10.20.0.99")];
        var rechecked = await Service().RecheckAsync(_projectId, created.Assessment.Id, CancellationToken.None);

        Assert.Equal(NetworkDenials.AddressChanged, rechecked.Assessment.Check.ProblemCode);
        Assert.Equal(StageStates.Blocked, rechecked.Assessment.Stages[0].State);
        Assert.Empty(_probe.Calls);
        // O endereço conferido na criação continua sendo o único aceito.
        Assert.Equal(["10.20.0.7"], Assert.Single(rechecked.Assessment.Environment.Pinned).Addresses);
    }

    [Fact]
    public async Task A_conferencia_repetida_atualiza_a_etapa_do_ambiente()
    {
        _probe.Reply = (_, _) => throw new EnvironmentProbeException(ProbeFailures.Refused);
        var created = await Create();
        _clock.UtcNow += TimeSpan.FromMinutes(3);
        _probe.Reply = (_, _) => new ProbeReply(200, null, false);

        var rechecked = await Service().RecheckAsync(_projectId, created.Assessment.Id, CancellationToken.None);

        Assert.Equal(StageStates.Done, rechecked.Assessment.Stages[0].State);
        Assert.Equal(created.Assessment.CreatedAt, rechecked.Assessment.CreatedAt);
        Assert.Equal(_clock.UtcNow, rechecked.Assessment.UpdatedAt);
    }

    [Fact]
    public async Task A_versao_do_codigo_e_o_que_o_git_diz_e_o_que_nao_se_sabe_vira_limitacao()
    {
        var without = (await Create()).Assessment;
        Assert.Equal(GitStates.NotRepository, without.Source.State);
        Assert.Null(without.Source.Commit);
        Assert.Contains(without.Limitations, text => text.Contains("versão do código não foi identificada", StringComparison.Ordinal));

        _project.Git("init", "-b", "main");
        _project.Git("add", "-A");
        _project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        var clean = (await Create()).Assessment;
        Assert.Equal((GitStates.Repository, "main", _project.GitOutput("rev-parse", "HEAD"), false), (clean.Source.State, clean.Source.Branch, clean.Source.Commit, clean.Source.Dirty));
        Assert.DoesNotContain(clean.Limitations, text => text.Contains("sem commit", StringComparison.Ordinal));

        _project.Write("novo.txt", "x");
        var dirty = (await Create()).Assessment;
        Assert.True(dirty.Source.Dirty);
        Assert.Contains(dirty.Limitations, text => text.Contains("sem commit", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Fora_do_ambiente_local_o_registro_avisa_que_o_tipo_e_declarado_e_a_versao_publicada_nao_e_conferida()
    {
        _resolver.Hosts["hml.exemplo.test"] = [IPAddress.Parse("93.184.216.34")];

        var record = (await Create(Input(kind: EnvironmentKinds.Staging, baseUrl: "https://hml.exemplo.test"))).Assessment;

        Assert.Contains(record.Limitations, text => text.Contains("não é de produção", StringComparison.Ordinal));
        Assert.Contains(record.Limitations, text => text.Contains("versão está publicada", StringComparison.Ordinal));
    }

    // A senha existe só na memória: nenhum arquivo do projeto ou da pasta de dados a contém, e a auditoria e as respostas também não.
    [Fact]
    public async Task A_credencial_de_teste_nao_chega_a_nenhum_arquivo_resposta_ou_auditoria()
    {
        var created = await Create();

        var view = Service().SetCredentials(_projectId, created.Assessment.Id, Username, Password);
        await Service().RecheckAsync(_projectId, created.Assessment.Id, CancellationToken.None);

        Assert.Equal(new CredentialStatus(true, _clock.UtcNow + AssessmentSecrets.Lifetime), view.Credentials);
        Assert.Equal(Password, _secrets.Find(created.Assessment.Id)!.Password);
        var written = EverythingUnder(_project.DataDir) + EverythingUnder(_project.Root) + string.Join("\n", _audit.Entries.Select(entry => entry.Detail))
            + Mariliz.Application.Integrations.IntegrationJson.Node(view)!.ToJsonString();
        Assert.DoesNotContain(Password, written, StringComparison.Ordinal);
        Assert.DoesNotContain(Username, written, StringComparison.Ordinal);
        Assert.Contains(_audit.Entries, entry => entry.Action == AuditActions.QualityAssessmentCredentialsSet);
    }

    [Fact]
    public void O_objeto_de_credenciais_nao_se_imprime()
    {
        var credentials = new AssessmentCredentials(Username, Password);

        Assert.DoesNotContain(Password, credentials.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Username, $"{credentials}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", Password, AssessmentErrors.CredentialsInvalid)]
    [InlineData("ana\nteste", Password, AssessmentErrors.CredentialsInvalid)]
    [InlineData(Username, "abc", AssessmentErrors.SecretTooShort)]
    public async Task Credencial_que_nao_pode_ser_protegida_e_recusada_sem_ecoar_o_valor(string username, string password, string expected)
    {
        var created = await Create();

        var refused = Assert.Throws<EngineException>(() => Service().SetCredentials(_projectId, created.Assessment.Id, username, password));

        Assert.Equal(expected, refused.Code);
        Assert.DoesNotContain(password, refused.Message, StringComparison.Ordinal);
        Assert.False(_secrets.Status(created.Assessment.Id).Provided);
    }

    [Fact]
    public async Task A_credencial_vence_sozinha_e_some_ao_descartar_cancelar_ou_apagar()
    {
        var first = (await Create()).Assessment.Id;
        Service().SetCredentials(_projectId, first, Username, Password);
        _clock.UtcNow += AssessmentSecrets.Lifetime;
        Assert.Null(_secrets.Find(first));
        Assert.False(Service().Detail(_projectId, first).Credentials.Provided);

        Service().SetCredentials(_projectId, first, Username, Password);
        Assert.False(Service().DiscardCredentials(_projectId, first).Credentials.Provided);
        Assert.Null(_secrets.Find(first));

        Service().SetCredentials(_projectId, first, Username, Password);
        var cancelled = Service().Cancel(_projectId, first);
        Assert.Equal((AssessmentStates.Cancelled, false), (cancelled.Assessment.State, cancelled.Credentials.Provided));
        Assert.Null(_secrets.Find(first));

        var second = (await Create()).Assessment.Id;
        Service().SetCredentials(_projectId, second, Username, Password);
        Service().Remove(_projectId, second);
        Assert.Null(_secrets.Find(second));
        Assert.False(Directory.Exists(Path.Combine(AssessmentsFolder, second)));
    }

    [Fact]
    public async Task Avaliacao_cancelada_nao_recebe_credencial_nem_conferencia()
    {
        var id = (await Create()).Assessment.Id;
        Service().Cancel(_projectId, id);

        Assert.Equal(AssessmentErrors.Closed, Assert.Throws<EngineException>(() => Service().SetCredentials(_projectId, id, Username, Password)).Code);
        Assert.Equal(AssessmentErrors.Closed, (await Assert.ThrowsAsync<EngineException>(() => Service().RecheckAsync(_projectId, id, CancellationToken.None))).Code);
    }

    // Queda do motor: o registro continua no disco e a credencial, que só existia na memória do processo, não tem de onde voltar.
    [Fact]
    public async Task Depois_de_o_motor_reiniciar_a_avaliacao_continua_e_a_credencial_nao_existe_mais()
    {
        var id = (await Create()).Assessment.Id;
        Service().SetCredentials(_projectId, id, Username, Password);

        var restarted = Service(new AssessmentSecrets(_clock));
        var view = restarted.Detail(_projectId, id);

        Assert.Equal((id, AssessmentStates.Open, false), (view.Assessment.Id, view.Assessment.State, view.Credentials.Provided));
        Assert.Equal(StageStates.Done, (await restarted.RecheckAsync(_projectId, id, CancellationToken.None)).Assessment.Stages[0].State);
    }

    [Fact]
    public async Task So_as_avaliacoes_mais_recentes_ficam_guardadas()
    {
        var first = (await Create()).Assessment.Id;
        Service().SetCredentials(_projectId, first, Username, Password);
        for (var index = 0; index < QualityAssessmentService.MaxStored; index++)
        {
            _clock.UtcNow += TimeSpan.FromSeconds(1);
            await Create();
        }

        var kept = Service().List(_projectId, 100);

        Assert.Equal(QualityAssessmentService.MaxStored, kept.Count);
        Assert.DoesNotContain(kept, record => record.Id == first);
        Assert.False(Directory.Exists(Path.Combine(AssessmentsFolder, first)));
        Assert.Null(_secrets.Find(first));
        Assert.True(kept.Zip(kept.Skip(1)).All(pair => pair.First.CreatedAt >= pair.Second.CreatedAt));
    }

    [Fact]
    public async Task Avaliacao_de_outro_projeto_ou_com_id_estranho_nao_e_encontrada()
    {
        var id = (await Create()).Assessment.Id;
        using var other = TempProject.Dotnet();
        var otherId = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)).Authorize(other.Root).Project!.ProjectId;

        Assert.Equal(AssessmentErrors.NotFound, Assert.Throws<EngineException>(() => Service().Detail(otherId, id)).Code);
        Assert.Equal(AssessmentErrors.NotFound, Assert.Throws<EngineException>(() => Service().Detail(_projectId, "../" + id)).Code);
        Assert.Equal("PROJECT_NOT_AUTHORIZED", Assert.Throws<EngineException>(() => Service().Detail("p-000000000000", id)).Code);
    }

    [Fact]
    public async Task Registro_ilegivel_sai_da_lista_sem_derrubar_os_outros()
    {
        var good = (await Create()).Assessment.Id;
        _clock.UtcNow += TimeSpan.FromSeconds(1);
        var bad = (await Create()).Assessment.Id;
        File.WriteAllText(Path.Combine(AssessmentsFolder, bad, "assessment.json"), "{ quebrado");

        Assert.Equal([good], Service().List(_projectId, 100).Select(record => record.Id));
        // O que não se consegue ler ainda precisa poder ser apagado, com a credencial que estivesse na memória.
        _secrets.Set(bad, new AssessmentCredentials(Username, Password));
        Service().Remove(_projectId, bad);
        Assert.False(Directory.Exists(Path.Combine(AssessmentsFolder, bad)));
        Assert.Null(_secrets.Find(bad));
        Assert.Equal(AssessmentErrors.NotFound, Assert.Throws<EngineException>(() => Service().Remove(_projectId, bad)).Code);
    }

    // Um registro mexido à mão: sem a fixação, a conferência ficaria sem a proteção contra a troca de DNS.
    [Fact]
    public async Task Registro_sem_a_fixacao_ou_de_outro_projeto_nao_e_aceito()
    {
        var id = (await Create()).Assessment.Id;
        var path = Path.Combine(AssessmentsFolder, id, "assessment.json");
        var original = File.ReadAllText(path);

        var withoutPins = JsonNode.Parse(original)!;
        withoutPins["environment"]!["pinned"] = null;
        File.WriteAllText(path, withoutPins.ToJsonString());
        Assert.Equal(AssessmentErrors.NotFound, Assert.Throws<EngineException>(() => Service().Detail(_projectId, id)).Code);

        var otherProject = JsonNode.Parse(original)!;
        otherProject["projectId"] = "p-0123456789ab";
        File.WriteAllText(path, otherProject.ToJsonString());
        Assert.Equal(AssessmentErrors.NotFound, Assert.Throws<EngineException>(() => Service().Detail(_projectId, id)).Code);
    }

    [Theory]
    [InlineData("asm-0123456789ab\n")]
    [InlineData("asm-0123456789AB")]
    [InlineData("asm-0123456789abc")]
    [InlineData("../asm-0123456789ab")]
    public void O_id_da_avaliacao_so_vale_no_formato_exato(string id) => Assert.False(AssessmentIds.IsValid(id));

    [Fact]
    public async Task O_redator_da_avaliacao_cobre_a_senha_e_o_par_da_autenticacao_basica_e_esvazia_no_descarte()
    {
        var id = (await Create()).Assessment.Id;
        Service().SetCredentials(_projectId, id, Username, Password);
        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{Username}:{Password}"));

        var redactor = _secrets.RedactorFor(id);
        Assert.DoesNotContain(Password, redactor.Redact($"POST /login senha={Password}"), StringComparison.Ordinal);
        Assert.DoesNotContain(basic, redactor.Redact($"Authorization: Basic {basic}"), StringComparison.Ordinal);
        // O usuário sozinho não é trocado: fica legível na evidência.
        Assert.Equal($"usuario {Username}", redactor.Redact($"usuario {Username}"));

        Service().DiscardCredentials(_projectId, id);
        Assert.True(_secrets.RedactorFor(id).IsEmpty);
    }

    [Fact]
    public async Task A_auditoria_registra_o_ciclo_so_com_identificadores()
    {
        var id = (await Create()).Assessment.Id;
        Service().SetCredentials(_projectId, id, Username, Password);
        Service().Cancel(_projectId, id);
        Service().Remove(_projectId, id);

        Assert.Equal(
            [AuditActions.QualityAssessmentCreated, AuditActions.QualityAssessmentCredentialsSet, AuditActions.QualityAssessmentCancelled, AuditActions.QualityAssessmentRemoved],
            _audit.Entries.Select(entry => entry.Action));
        Assert.All(_audit.Entries, entry => Assert.DoesNotContain("localhost", entry.Detail, StringComparison.Ordinal));
    }

    private EngineSession Session()
    {
        var service = Service();
        var store = new FileAssessmentStore(_project.DataDir);
        var executor = new ScenarioExecutor(new FakeBrowserDriver(), new NetworkScopeGuard(_resolver), store, _secrets, _clock);
        var execution = new AssessmentExecutionService(service, store, executor, new RunTracker(), new FileRunStore(_project.DataDir), _secrets, _clock, _audit);
        return new("test", workspace: Workspace(), qualityAssessment: service, qualityExecution: execution);
    }

    private static JsonObject Call(EngineSession session, string method, JsonObject parameters) =>
        session.Handle(new JsonObject { ["v"] = 1, ["kind"] = "request", ["id"] = "t", ["method"] = method, ["params"] = parameters }.ToJsonString()).Response;

    private static JsonObject Result(EngineSession session, string method, JsonObject parameters)
    {
        var response = Call(session, method, parameters);
        return response["result"]?.AsObject() ?? throw new InvalidOperationException(response.ToJsonString());
    }

    private JsonObject CreateParams(string kind = "local", string baseUrl = Local) => new()
    {
        ["projectId"] = _projectId,
        ["environment"] = new JsonObject { ["kind"] = kind, ["baseUrl"] = baseUrl }
    };

    [Fact]
    public void O_protocolo_cria_lista_e_detalha_no_formato_do_contrato()
    {
        var session = Session();
        _probe.Reply = (url, _) => url.AbsolutePath == "/" ? new ProbeReply(302, "/login", false) : new ProbeReply(200, null, false);

        var created = Result(session, ProtocolMethods.QualityAssessmentCreate, CreateParams());
        var id = created["assessment"]!["id"]!.GetValue<string>();
        var withCredentials = Result(session, ProtocolMethods.QualityAssessmentCredentialsSet,
            new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["username"] = Username, ["password"] = Password });
        var list = Result(session, ProtocolMethods.QualityAssessmentList, new JsonObject { ["projectId"] = _projectId });
        var detail = Result(session, ProtocolMethods.QualityAssessmentDetail, new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id });

        Assert.Equal(AssessmentContract.Version, created["assessment"]!["contract"]!.GetValue<string>());
        Assert.False(created["credentials"]!["provided"]!.GetValue<bool>());
        Assert.True(withCredentials["credentials"]!["provided"]!.GetValue<bool>());
        Assert.Equal(id, Assert.Single(list["assessments"]!.AsArray())!["id"]!.GetValue<string>());
        Assert.Equal(detail["assessment"]!.ToJsonString(), created["assessment"]!.ToJsonString());
        var answered = withCredentials.ToJsonString() + list.ToJsonString() + detail.ToJsonString();
        Assert.DoesNotContain(Password, answered, StringComparison.Ordinal);
        Assert.DoesNotContain(Username, answered, StringComparison.Ordinal);
        GoldenFixtures.Check("quality-assessment", Scrub(withCredentials));
        GoldenFixtures.Check("quality-assessment-list", Scrub(list));
    }

    [Fact]
    public void O_protocolo_devolve_a_recusa_com_o_codigo_da_regra_e_nao_ecoa_a_senha()
    {
        var session = Session();

        var production = Call(session, ProtocolMethods.QualityAssessmentCreate, CreateParams(kind: "production", baseUrl: "https://app.exemplo.test"));
        var metadata = Call(session, ProtocolMethods.QualityAssessmentCreate, CreateParams(kind: "other", baseUrl: "http://169.254.169.254/latest"));
        var noEnvironment = Call(session, ProtocolMethods.QualityAssessmentCreate, new JsonObject { ["projectId"] = _projectId });
        var id = Result(session, ProtocolMethods.QualityAssessmentCreate, CreateParams())["assessment"]!["id"]!.GetValue<string>();
        var shortPassword = Call(session, ProtocolMethods.QualityAssessmentCredentialsSet,
            new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["username"] = Username, ["password"] = "q7!" });
        var noPassword = Call(session, ProtocolMethods.QualityAssessmentCredentialsSet,
            new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id, ["username"] = Username });

        Assert.Equal(AssessmentErrors.ProductionNotSupported, production["error"]!["code"]!.GetValue<string>());
        Assert.Equal(NetworkDenials.Metadata, metadata["error"]!["code"]!.GetValue<string>());
        Assert.NotNull(noEnvironment["error"]);
        Assert.Equal(AssessmentErrors.SecretTooShort, shortPassword["error"]!["code"]!.GetValue<string>());
        Assert.DoesNotContain("q7!", shortPassword.ToJsonString(), StringComparison.Ordinal);
        Assert.NotNull(noPassword["error"]);
    }

    [Fact]
    public void O_protocolo_cancela_e_apaga()
    {
        var session = Session();
        var id = Result(session, ProtocolMethods.QualityAssessmentCreate, CreateParams())["assessment"]!["id"]!.GetValue<string>();
        var target = new JsonObject { ["projectId"] = _projectId, ["assessmentId"] = id };

        var cancelled = Result(session, ProtocolMethods.QualityAssessmentCancel, target.DeepClone().AsObject());
        var removed = Result(session, ProtocolMethods.QualityAssessmentRemove, target.DeepClone().AsObject());
        var missing = Call(session, ProtocolMethods.QualityAssessmentDetail, target.DeepClone().AsObject());

        Assert.Equal(AssessmentStates.Cancelled, cancelled["assessment"]!["state"]!.GetValue<string>());
        Assert.True(removed["removed"]!.GetValue<bool>());
        Assert.Equal(AssessmentErrors.NotFound, missing["error"]!["code"]!.GetValue<string>());
    }

    // A avaliação recebe credencial e define para onde o Spock navega: nenhum agente a cria pelo Boot.
    [Fact]
    public void Os_metodos_da_avaliacao_sao_anunciados_e_nao_estao_no_catalogo_do_Boot()
    {
        var hello = Result(Session(), "engine.hello", new JsonObject { ["protocol"] = new JsonArray(1), ["hostVersion"] = "t" });
        var capabilities = hello["capabilities"]!.AsArray().Select(node => node!.GetValue<string>()).ToList();

        Assert.All(ProtocolMethods.QualityAssessment, method => Assert.Contains(method, capabilities));
        // As fichas do Boot (T4) só apontam para a tela e listam métodos de leitura: nenhum que cria, informa credencial ou executa.
        string[] readOnly = [ProtocolMethods.QualityAssessmentList, ProtocolMethods.QualityAssessmentDetail, ProtocolMethods.QualityAssessmentExecution,
            ProtocolMethods.QualityAssessmentReport, ProtocolMethods.QualityAssessmentHistory, ProtocolMethods.QualityAssessmentPlanGet, ProtocolMethods.QualityAssessmentPlanProposal, ProtocolMethods.QualityAssessmentMapGet];
        var assessmentCapabilities = Mariliz.Application.Boot.CapabilityCatalog.All
            .Where(capability => capability.Methods.Any(method => method.StartsWith("quality.assessment.", StringComparison.Ordinal))).ToList();
        Assert.NotEmpty(assessmentCapabilities);
        Assert.All(assessmentCapabilities, capability => Assert.Equal(Mariliz.Application.Boot.ExecutionMode.Handoff, capability.Mode));
        Assert.All(assessmentCapabilities.SelectMany(capability => capability.Methods).Where(method => method.StartsWith("quality.assessment.", StringComparison.Ordinal)),
            method => Assert.Contains(method, readOnly));
        Assert.Contains(ProtocolMethods.QualityAssessmentCreate, ProtocolMethods.Slow);
        Assert.Contains(ProtocolMethods.QualityAssessmentCheck, ProtocolMethods.Slow);
    }

    private JsonNode Scrub(JsonObject node)
    {
        var text = GoldenFixtures.Normalize(node, _projectId, Path.GetFileName(_project.Root)).ToJsonString();
        return JsonNode.Parse(System.Text.RegularExpressions.Regex.Replace(text, "asm-[0-9a-f]{12}", "asm-000000000000"))!;
    }
}
