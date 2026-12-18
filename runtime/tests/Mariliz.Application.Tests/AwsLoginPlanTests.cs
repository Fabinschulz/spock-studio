using Mariliz.Application.Cloud;
using Mariliz.Application.Execution;
using Mariliz.Infrastructure.Cloud.Aws;

namespace Mariliz.Application.Tests;

// O comando de login que o Spock escolhe para cada tipo de perfil do AWS CLI, lido de um arquivo de perfis de mentira. O arquivo
// entra pela fábrica de perfis do AwsCredentials, então o ~/.aws da pessoa que roda o teste nunca é lido.
[Collection("AwsProfileFiles")]
public sealed class AwsLoginPlanTests : IDisposable
{
    private const string Config = """
        [sso-sessao]
        sso_session = empresa
        sso_account_id = 111111111111
        sso_role_name = Leitura
        region = sa-east-1

        [sso-session empresa]
        sso_start_url = https://empresa.awsapps.com/start
        sso_region = us-east-1
        sso_registration_scopes = sso:account:access

        [sso-legado]
        sso_start_url = https://velha.awsapps.com/start
        sso_region = us-east-1
        sso_account_id = 222222222222
        sso_role_name = Leitura

        [pelo-console]
        login_session = arn:aws:iam::333333333333:user/teste
        region = sa-east-1

        [com-chaves]
        aws_access_key_id = chave-de-teste
        aws_secret_access_key = segredo-de-teste

        [papel]
        role_arn = arn:aws:iam::444444444444:role/leitura
        source_profile = sso-sessao

        [papel-solto]
        role_arn = arn:aws:iam::444444444444:role/leitura
        credential_source = Ec2InstanceMetadata
        """;

    private readonly string _folder = Directory.CreateTempSubdirectory("spock-aws-").FullName;
    private readonly string? _oldProfile = Environment.GetEnvironmentVariable("AWS_PROFILE");
    private readonly Func<Amazon.Runtime.CredentialManagement.CredentialProfileStoreChain> _oldProfiles = AwsCredentials.Profiles;

    public AwsLoginPlanTests()
    {
        var file = Path.Combine(_folder, "credentials");
        File.WriteAllText(file, Config);
        AwsCredentials.Profiles = () => new Amazon.Runtime.CredentialManagement.CredentialProfileStoreChain(file);
        Environment.SetEnvironmentVariable("AWS_PROFILE", null);
    }

    public void Dispose()
    {
        AwsCredentials.Profiles = _oldProfiles;
        Environment.SetEnvironmentVariable("AWS_PROFILE", _oldProfile);
        Directory.Delete(_folder, recursive: true);
    }

    private static CloudSettings Profile(string name) => new(AwsCloudProvider.ProfileMechanism,
        new Dictionary<string, string> { ["profile"] = name, ["region"] = "sa-east-1" });

    [Theory]
    [InlineData("sso-sessao")]
    [InlineData("sso-legado")]
    public void Perfil_de_sso_entra_pelo_codigo_de_dispositivo_sem_abrir_janela_do_cli(string profile)
    {
        var plan = AwsCredentials.LoginPlan(Profile(profile));

        Assert.Equal("aws", plan.Executable);
        Assert.Equal($"aws sso login --profile {profile} --use-device-code --no-browser", plan.Command);
    }

    [Fact]
    public void Perfil_do_aws_login_entra_pelo_navegador_do_sistema()
    {
        Assert.Equal("aws login --profile pelo-console", AwsCredentials.LoginPlan(Profile("pelo-console")).Command);
    }

    [Fact]
    public void Perfil_de_papel_entra_pelo_login_do_perfil_de_origem()
    {
        var role = new CloudSettings(AwsCloudProvider.AssumeRoleMechanism, new Dictionary<string, string>
        {
            ["roleArn"] = "arn:aws:iam::444444444444:role/leitura", ["sourceProfile"] = "sso-sessao", ["region"] = "sa-east-1"
        });

        Assert.Equal("aws sso login --profile sso-sessao --use-device-code --no-browser", AwsCredentials.LoginPlan(role).Command);
        Assert.Equal("aws sso login --profile sso-sessao --use-device-code --no-browser", AwsCredentials.LoginPlan(Profile("papel")).Command);
    }

    [Fact]
    public void Cadeia_padrao_usa_o_perfil_do_ambiente_e_depois_o_default()
    {
        var chain = new CloudSettings(AwsCloudProvider.DefaultMechanism, new Dictionary<string, string> { ["region"] = "sa-east-1" });
        Environment.SetEnvironmentVariable("AWS_PROFILE", "pelo-console");

        Assert.Equal("aws login --profile pelo-console", AwsCredentials.LoginPlan(chain).Command);

        Environment.SetEnvironmentVariable("AWS_PROFILE", null);
        var noDefault = Assert.Throws<EngineException>(() => AwsCredentials.LoginPlan(chain));
        Assert.Contains("'default'", noDefault.Message);
    }

    [Theory]
    [InlineData("com-chaves")]
    [InlineData("papel-solto")]
    public void Perfil_de_chaves_ou_sem_origem_nao_tem_login_por_navegador(string profile)
    {
        var refused = Assert.Throws<EngineException>(() => AwsCredentials.LoginPlan(Profile(profile)));

        Assert.Equal(CloudErrors.LoginUnavailableCode, refused.Code);
        Assert.Contains($"aws configure --profile {profile}", refused.Message);
    }

    [Fact]
    public void Perfil_que_nao_existe_lista_os_que_existem_so_pelo_nome()
    {
        var refused = Assert.Throws<EngineException>(() => AwsCredentials.LoginPlan(Profile("dev")));

        Assert.Equal(CloudErrors.LoginUnavailableCode, refused.Code);
        Assert.Contains("O perfil 'dev' não existe", refused.Message);
        Assert.Contains("sso-sessao", refused.Message);
        Assert.Contains("pelo-console", refused.Message);
        Assert.DoesNotContain("111111111111", refused.Message);
        Assert.DoesNotContain("empresa.awsapps.com", refused.Message);
    }

    [Fact]
    public void A_validacao_com_perfil_inexistente_tambem_lista_os_que_existem()
    {
        var ex = Assert.Throws<EngineException>(() => AwsCredentials.Resolve(Profile("dev")));

        Assert.Equal(CloudErrors.NotAuthenticatedCode, ex.Code);
        Assert.Contains("sso-sessao", ex.Message);
    }

    [Fact]
    public void Nome_de_perfil_que_viraria_opcao_do_cli_e_recusado()
    {
        var refused = Assert.Throws<EngineException>(() => AwsCredentials.LoginPlan(Profile("--endpoint-url")));

        Assert.Equal(CloudErrors.LoginUnavailableCode, refused.Code);
    }
}
