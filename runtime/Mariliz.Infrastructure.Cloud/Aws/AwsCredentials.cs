using Amazon.Runtime;
using Amazon.Runtime.CredentialManagement;
using Amazon.Runtime.Credentials;
using Mariliz.Application.Cloud;

namespace Mariliz.Infrastructure.Cloud.Aws;

// Resolve pelo caminho oficial do SDK e nunca abre login: SSO vencido vira "credencial expirada" para a pessoa renovar
// no terminal, em vez de um navegador surgindo por conta de um agente.
internal static class AwsCredentials
{
    public const string SessionName = "spock-studio-read";

    /// <summary>Onde estão os perfis desta máquina. O SDK fixa o caminho dos arquivos na primeira leitura do processo; os testes trocam a fábrica.</summary>
    internal static Func<CredentialProfileStoreChain> Profiles { get; set; } = static () => new CredentialProfileStoreChain();

    public static AWSCredentials Resolve(CloudSettings settings) => settings.Mechanism switch
    {
        AwsCloudProvider.ProfileMechanism => FromProfile(settings.Value(AwsCloudProvider.ProfileField)!),
        AwsCloudProvider.DefaultMechanism => FromDefaultChain(),
        AwsCloudProvider.AssumeRoleMechanism => AssumeRole(settings, SessionName, 900),
        _ => throw CloudErrors.MechanismUnknown()
    };

    public static AssumeRoleAWSCredentials AssumeRole(CloudSettings settings, string sessionName, int seconds) => new(
        settings.Value(AwsCloudProvider.SourceProfileField) is { } source ? FromProfile(source) : FromDefaultChain(),
        settings.Value(AwsCloudProvider.RoleArnField)!,
        sessionName,
        new AssumeRoleAWSCredentialsOptions { DurationSeconds = seconds });

    private static AWSCredentials FromProfile(string profile)
    {
        var chain = Profiles();
        if (!chain.TryGetProfile(profile, out _))
            throw CloudErrors.NotAuthenticated($"O perfil '{profile}' não existe em ~/.aws/config nem em ~/.aws/credentials. {KnownProfiles(chain)}");
        try
        {
            if (!chain.TryGetAWSCredentials(profile, out var credentials)) throw Unsupported(profile);
            return NoInteractiveLogin(credentials);
        }
        // O SDK recusa assim os tipos de perfil que não conhece.
        catch (InvalidOperationException)
        {
            throw Unsupported(profile);
        }
    }

    private static Application.Execution.EngineException Unsupported(string profile) =>
        CloudErrors.NotAuthenticated($"O perfil '{profile}' usa um tipo de credencial que o AWS SDK desta versão não sabe usar. Use um perfil de SSO, de aws login ou de chaves, ou a cadeia padrão.");

    // O comando que renova a sessão do perfil: aws login para login_session, aws sso login para os demais com sessão.
    public static string LoginCommand(string profile) =>
        Profiles().TryGetProfile(profile, out var found) && !string.IsNullOrEmpty(found.Options.LoginSession)
            ? $"aws login --profile {profile}"
            : $"aws sso login --profile {profile}";

    // Os nomes dos perfis desta máquina, para quem digitou um que não existe ver o que existe. Só nomes: nada de dentro do perfil.
    public static string KnownProfiles(CredentialProfileStoreChain? chain = null)
    {
        const int Shown = 20;
        var names = (chain ?? Profiles()).ListProfiles().Select(p => p.Name).Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        return names.Count == 0
            ? "Não há nenhum perfil neste computador: crie um com aws configure sso."
            : $"Perfis neste computador: {string.Join(", ", names.Take(Shown))}{(names.Count > Shown ? " e outros" : "")}.";
    }

    /// <summary>
    /// O login que o Spock sabe fazer pelo CLI para o perfil da conexão: SSO pelo código de dispositivo (o CLI não abre janela, o
    /// código e a página aparecem na tela do Spock) e <c>aws login</c> pelo navegador. Um perfil de papel entra pelo perfil de origem.
    /// Chaves fixas e processo externo não têm login por navegador.
    /// </summary>
    public static CloudLoginPlan LoginPlan(CloudSettings settings)
    {
        var profile = settings.Mechanism switch
        {
            AwsCloudProvider.ProfileMechanism => settings.Value(AwsCloudProvider.ProfileField),
            AwsCloudProvider.AssumeRoleMechanism => settings.Value(AwsCloudProvider.SourceProfileField) ?? EnvironmentProfile(),
            AwsCloudProvider.DefaultMechanism => EnvironmentProfile(),
            _ => throw CloudErrors.MechanismUnknown()
        };
        return LoginPlanFor(profile ?? "default", 0);
    }

    private static string? EnvironmentProfile() => Environment.GetEnvironmentVariable("AWS_PROFILE") is { Length: > 0 } named ? named : null;

    private static CloudLoginPlan LoginPlanFor(string profile, int depth)
    {
        const string Tool = "AWS CLI";
        // Um nome que começa com hífen viraria opção do CLI.
        if (profile.StartsWith('-')) throw CloudErrors.LoginUnavailable($"'{profile}' não é um nome de perfil válido.");

        var chain = Profiles();
        if (!chain.TryGetProfile(profile, out var found))
            throw CloudErrors.LoginUnavailable($"O perfil '{profile}' não existe em ~/.aws/config nem em ~/.aws/credentials. {KnownProfiles(chain)}");

        var options = found.Options;
        if (!string.IsNullOrEmpty(options.LoginSession)) return new CloudLoginPlan("aws", ["login", "--profile", profile], Tool);
        if (!string.IsNullOrEmpty(options.SsoSession) || !string.IsNullOrEmpty(options.SsoStartUrl))
            return new CloudLoginPlan("aws", ["sso", "login", "--profile", profile, "--use-device-code", "--no-browser"], Tool);
        if (!string.IsNullOrEmpty(options.SourceProfile) && depth < 4) return LoginPlanFor(options.SourceProfile, depth + 1);
        throw CloudErrors.LoginUnavailable(
            $"O perfil '{profile}' não entra por navegador: ele usa chaves, processo externo ou um papel sem perfil de origem. Configure-o com aws configure --profile {profile}.");
    }

    private static AWSCredentials FromDefaultChain()
    {
        try
        {
            return NoInteractiveLogin(DefaultAWSCredentialsIdentityResolver.GetCredentials());
        }
        catch (AmazonClientException)
        {
            throw CloudErrors.NotAuthenticated("Configure credenciais com aws configure, aws sso login ou variáveis de ambiente, e valide de novo.");
        }
    }

    private static AWSCredentials NoInteractiveLogin(AWSCredentials credentials)
    {
        if (credentials is SSOAWSCredentials sso) sso.Options.SupportsGettingNewToken = false;
        return credentials;
    }
}
