using System.Text.Json.Nodes;
using Mariliz.Application.Cloud;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Cloud;
using Mariliz.Infrastructure.Cloud.Aws;
using Mariliz.Infrastructure.Cloud.Azure;
using Mariliz.Infrastructure.Cloud.Gcp;

namespace Mariliz.Application.Tests;

// O login da nuvem pelo CLI, a pedido da pessoa: o leitor da saída do CLI, o serviço que o roda e o plano de cada provedor. Nenhum
// teste roda um CLI de verdade nem fala com nuvem; o formato do aws é o que o AWS CLI 2.x escreve com --use-device-code --no-browser.
public sealed class CloudLoginTests : IDisposable
{
    private const string AwsPage = "https://us-east-1.signin.aws/platform/authorize?request_uri=urn%3Aietf%3Aparams%3Aoauth%3Arequest_uri%3Aexemplo&identitystore_id=d-0000000000";

    private readonly TempProject _project = TempProject.Dotnet();
    private readonly MemoryAudit _audit = new();
    private readonly FakeClock _clock = new();
    private readonly LoginProvider _provider = new();
    private readonly ScriptedCli _cli = new();
    private readonly List<(string Type, JsonObject Data)> _events = [];

    public void Dispose() => _project.Dispose();

    private CloudHub Hub(bool withRunner = true) => new(new FileCloudStore(_project.DataDir), new CloudProviderRegistry([_provider]),
        new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)), _clock, _audit,
        withRunner ? _cli : null, (_, _, type, data, _) => { lock (_events) _events.Add((type, data)); });

    private async Task<(CloudHub Hub, CloudConnection Connection)> ExpiredConnectionAsync()
    {
        _provider.Identify = () => throw CloudErrors.Expired("Entre de novo.");
        var hub = Hub();
        var connection = await hub.Connections.CreateAsync("fake", "Conta de teste", "simple", new Dictionary<string, string> { ["region"] = "lab-1" }, CancellationToken.None);
        Assert.Equal(CloudConnectionStatus.Expired, connection.Status);
        return (hub, connection);
    }

    private async Task<JsonObject> CompletedAsync()
    {
        for (var i = 0; i < 200; i++)
        {
            lock (_events)
            {
                if (_events.FirstOrDefault(e => e.Type == CloudLoginService.CompletedEvent) is { Data: not null } done) return done.Data;
            }
            await Task.Delay(25);
        }
        throw new TimeoutException("O login não terminou no teste.");
    }

    // ---- o leitor da saída do CLI

    [Fact]
    public void Aws_a_pagina_e_o_codigo_saem_quando_os_dois_aparecem()
    {
        var scanner = new CloudLoginScanner();
        CloudLoginPrompt? prompt = null;
        foreach (var line in new[]
                 {
                     "Browser will not be automatically opened.", "Please visit the following URL:", "", AwsPage, "", "Then enter the code:", "",
                     "ABCD-EFGH", "", "Alternatively, you may visit the following URL which will autofill the code upon loading:", AwsPage
                 })
            prompt = scanner.Feed(line) ?? prompt;

        Assert.Equal(new CloudLoginPrompt(AwsPage, "ABCD-EFGH"), prompt);
    }

    [Fact]
    public void Aws_a_pagina_que_preenche_o_codigo_vale_mais_que_a_pagina_simples()
    {
        var scanner = new CloudLoginScanner();
        var prompts = new[]
            {
                "Please visit the following URL:", "https://device.sso.sa-east-1.amazonaws.com/", "Then enter the code:", "ABCD-EFGH",
                "Alternatively, you may visit the following URL which will autofill the code upon loading:",
                "https://device.sso.sa-east-1.amazonaws.com/?user_code=ABCD-EFGH"
            }
            .Select(scanner.Feed).Where(p => p is not null).ToList();

        Assert.Equal(2, prompts.Count);
        Assert.Equal("https://device.sso.sa-east-1.amazonaws.com/", prompts[0]!.Url);
        Assert.Equal("https://device.sso.sa-east-1.amazonaws.com/?user_code=ABCD-EFGH", prompts[1]!.Url);
        Assert.All(prompts, p => Assert.Equal("ABCD-EFGH", p!.Code));
    }

    [Fact]
    public void Azure_a_frase_unica_traz_a_pagina_e_o_codigo()
    {
        var prompt = new CloudLoginScanner().Feed(
            "To sign in, use a web browser to open the page https://microsoft.com/devicelogin and enter the code ABCD1234E to authenticate.");

        Assert.Equal(new CloudLoginPrompt("https://microsoft.com/devicelogin", "ABCD1234E"), prompt);
    }

    [Theory]
    [InlineData("http://exemplo.com/login")]
    [InlineData("https://usuario:senha@exemplo.com/login")]
    [InlineData("https://exemplo.com:8443/login")]
    [InlineData("javascript:alert(1)")]
    public void Pagina_que_nao_e_https_simples_nunca_vira_aviso(string url)
    {
        var scanner = new CloudLoginScanner();

        Assert.Null(scanner.Feed(url));
        Assert.Null(scanner.Feed("ABCD-EFGH"));
    }

    [Fact]
    public void Linha_comum_do_cli_nao_vira_aviso()
    {
        var scanner = new CloudLoginScanner();

        Assert.All(new[] { "Successfully logged into Start URL: https://corp.awsapps.com/start", "Waiting for authentication...", "Done" }, line => Assert.Null(scanner.Feed(line)));
    }

    // ---- o serviço

    [Fact]
    public async Task Login_que_da_certo_avisa_a_pagina_e_o_codigo_e_deixa_a_conexao_valida()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Lines = ["Please visit the following URL:", AwsPage, "Then enter the code:", "ABCD-EFGH"];
        _provider.Identify = () => new CloudIdentity("000000000000", null, "arn:teste", null);

        var start = hub.Login!.Begin(connection.Id);
        var done = await CompletedAsync();

        Assert.Equal("fake login --profile conta", start.Command);
        Assert.Equal(CloudLoginService.Connected, done["status"]!.GetValue<string>());
        Assert.Equal(start.LoginId, done["loginId"]!.GetValue<string>());
        Assert.Equal(CloudConnectionStatus.Connected, hub.Connections.Require(connection.Id).Status);
        var prompt = Assert.Single(_events, e => e.Type == CloudLoginService.PromptEvent).Data;
        Assert.Equal(AwsPage, prompt["url"]!.GetValue<string>());
        Assert.Equal("ABCD-EFGH", prompt["code"]!.GetValue<string>());
        Assert.Equal(["PYTHONUNBUFFERED"], _cli.Specs.Single().Environment!.Keys);
    }

    [Fact]
    public async Task A_trilha_registra_o_login_sem_a_pagina_nem_o_codigo()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Lines = [AwsPage, "ABCD-EFGH"];
        _provider.Identify = () => new CloudIdentity("000000000000", null, "arn:teste", null);

        hub.Login!.Begin(connection.Id);
        await CompletedAsync();

        var entry = Assert.Single(_audit.Entries, e => e.Action == "cloud.connection_login");
        Assert.Contains("connected", entry.Detail);
        Assert.DoesNotContain("ABCD-EFGH", entry.Detail);
        Assert.DoesNotContain("signin.aws", entry.Detail);
    }

    [Fact]
    public async Task Cli_que_sai_com_erro_vira_falha_com_texto_do_spock_e_nunca_o_do_cli()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Result = new ProcessResult(255, "", "Error loading SSO Token: C:\\Users\\alguem\\.aws\\sso\\cache\\x.json", false, false);

        hub.Login!.Begin(connection.Id);
        var done = await CompletedAsync();

        Assert.Equal(CloudLoginService.Failed, done["status"]!.GetValue<string>());
        Assert.Equal(CloudErrors.LoginUnavailableCode, done["error"]!.GetValue<string>());
        Assert.DoesNotContain("alguem", done["message"]!.GetValue<string>());
        Assert.Equal(CloudConnectionStatus.Expired, hub.Connections.Require(connection.Id).Status);
    }

    [Fact]
    public async Task Cli_que_nao_esta_instalado_diz_qual_instalar()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Result = new ProcessResult(-1, "", "", false, true);

        hub.Login!.Begin(connection.Id);
        var done = await CompletedAsync();

        Assert.Equal(CloudLoginService.Failed, done["status"]!.GetValue<string>());
        Assert.Contains("Fake CLI não está instalado", done["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task Login_que_estoura_o_prazo_vira_falha()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Result = new ProcessResult(-1, "", "", true, false);

        hub.Login!.Begin(connection.Id);
        var done = await CompletedAsync();

        Assert.Equal(CloudLoginService.Failed, done["status"]!.GetValue<string>());
        Assert.Contains("a tempo", done["message"]!.GetValue<string>());
    }

    [Fact]
    public async Task Login_que_o_cli_conclui_mas_a_conexao_ainda_nao_valida_e_falha()
    {
        var (hub, connection) = await ExpiredConnectionAsync();

        hub.Login!.Begin(connection.Id);
        var done = await CompletedAsync();

        Assert.Equal(CloudLoginService.Failed, done["status"]!.GetValue<string>());
        Assert.Equal(CloudErrors.ExpiredCode, done["error"]!.GetValue<string>());
    }

    [Fact]
    public async Task Cancelar_encerra_o_cli_e_avisa_cancelado()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Hold = true;

        var start = hub.Login!.Begin(connection.Id);
        await _cli.Started.Task;
        var found = hub.Login.Cancel(start.LoginId);
        var done = await CompletedAsync();

        Assert.True(found);
        Assert.Equal(CloudLoginService.Cancelled, done["status"]!.GetValue<string>());
        Assert.False(hub.Login.Cancel(start.LoginId));
    }

    [Fact]
    public async Task Comecar_outro_login_da_mesma_conexao_cancela_o_anterior()
    {
        var (hub, connection) = await ExpiredConnectionAsync();
        _cli.Hold = true;

        var first = hub.Login!.Begin(connection.Id);
        await _cli.Started.Task;
        hub.Login.Begin(connection.Id);
        var done = await CompletedAsync();

        Assert.Equal(first.LoginId, done["loginId"]!.GetValue<string>());
        Assert.Equal(CloudLoginService.Cancelled, done["status"]!.GetValue<string>());
        hub.Login.Cancel(first.LoginId);
    }

    [Fact]
    public async Task Sem_o_executor_de_processos_nao_ha_login_e_o_mcp_nunca_o_recebe()
    {
        var (_, connection) = await ExpiredConnectionAsync();

        Assert.Null(Hub(withRunner: false).Login);
        Assert.Null(LocalCloudHub.Create(_project.DataDir, new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir)), _clock, _audit).Login);
        Assert.NotNull(connection);
    }

    [Fact]
    public async Task Provedor_sem_login_recusa_com_o_que_fazer_no_terminal()
    {
        _provider.Identify = () => throw CloudErrors.Expired("Entre de novo.");
        _provider.Plan = _ => throw CloudErrors.LoginUnavailable("O perfil 'x' não existe.");
        var hub = Hub();
        var connection = await hub.Connections.CreateAsync("fake", "Conta", "simple", new Dictionary<string, string> { ["region"] = "lab-1" }, CancellationToken.None);

        var refused = Assert.Throws<EngineException>(() => hub.Login!.Begin(connection.Id));

        Assert.Equal(CloudErrors.LoginUnavailableCode, refused.Code);
        Assert.Empty(_cli.Specs);
    }

    [Fact]
    public void O_protocolo_deixa_o_login_so_para_a_pessoa()
    {
        Assert.Contains(ProtocolMethods.CloudLoginBegin, ProtocolMethods.Cloud);
        Assert.Contains(ProtocolMethods.CloudLoginCancel, ProtocolMethods.Cloud);
        Assert.True(MethodRoles.IsDeclared(ProtocolMethods.CloudLoginBegin));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.CloudLoginBegin));
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.CloudLoginCancel));
    }

    // ---- o plano de cada provedor

    [Fact]
    public void Azure_entra_pelo_codigo_de_dispositivo_e_leva_o_tenant_quando_ha()
    {
        var provider = new AzureCloudProvider();

        var simple = provider.PlanLogin(new CloudSettings(AzureCloudProvider.CliMechanism, new Dictionary<string, string>()));
        var tenant = provider.PlanLogin(new CloudSettings(AzureCloudProvider.CliMechanism, new Dictionary<string, string> { ["tenantId"] = "contoso.onmicrosoft.com" }));

        Assert.Equal("az login --use-device-code", simple.Command);
        Assert.Equal("az login --use-device-code --tenant contoso.onmicrosoft.com", tenant.Command);
    }

    [Fact]
    public void Google_entra_pelo_adc_e_a_chave_de_arquivo_nao_tem_login()
    {
        var provider = new GcpCloudProvider();

        Assert.Equal("gcloud auth application-default login", provider.PlanLogin(new CloudSettings(GcpCloudProvider.AdcMechanism, new Dictionary<string, string>())).Command);
        Assert.Equal(CloudErrors.LoginUnavailableCode,
            Assert.Throws<EngineException>(() => provider.PlanLogin(new CloudSettings(GcpCloudProvider.KeyFileMechanism, new Dictionary<string, string>()))).Code);
    }

    private sealed class LoginProvider : ICloudProvider, ICloudLoginProvider
    {
        public Func<CloudIdentity> Identify { get; set; } = () => new CloudIdentity("000000000000", null, "arn:teste", null);
        public Func<CloudSettings, CloudLoginPlan> Plan { get; set; } = _ => new CloudLoginPlan("fake", ["login", "--profile", "conta"], "Fake CLI");

        public CloudProviderDescriptor Descriptor { get; } = new("fake", "Fake", "1.0.0",
            [new CloudMechanism("simple", "Simples", "Teste.", [new CloudField("region", "Região", "", Required: true)])], [], "Teste.");

        public CloudSettings Normalize(CloudSettings settings) => settings;
        public string NormalizeRegion(string region) => region;
        public Task<CloudIdentity> IdentifyAsync(CloudSettings settings, CancellationToken ct) => Task.FromResult(Identify());
        public Task<CloudTable> ReadAsync(CloudSettings settings, CloudQuery query, CancellationToken ct) => Task.FromResult(new CloudTable([], false));
        public CloudLoginPlan PlanLogin(CloudSettings settings) => Plan(settings);
    }

    private sealed class ScriptedCli : IProcessRunner
    {
        public IReadOnlyList<string> Lines { get; set; } = [];
        public ProcessResult Result { get; set; } = new(0, "", "", false, false);
        public bool Hold { get; set; }
        public List<ProcessSpec> Specs { get; } = [];
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
        {
            Specs.Add(spec);
            foreach (var line in Lines) spec.OnOutputLine?.Invoke(line);
            Started.TrySetResult();
            if (Hold) await Task.Delay(Timeout.Infinite, ct);
            return Result;
        }
    }
}
