using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Mariliz.Application.Network;

namespace Mariliz.Application.Quality.Assessment;

public static class AssessmentContract
{
    // Muda só com incompatibilidade: quem lê um registro antigo confere esta versão antes de interpretá-lo.
    public const string Version = "quality.assessment.v1";
}

public static partial class AssessmentIds
{
    public const string Prefix = "asm-";

    public static string New() => Prefix + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    // O id vira nome de pasta: só o formato exato passa.
    public static bool IsValid(string? id) => id is not null && Shape().IsMatch(id);

    // \z, e não $: o $ aceitaria uma quebra de linha no fim.
    [GeneratedRegex(@"\Aasm-[0-9a-f]{12}\z")]
    private static partial Regex Shape();
}

// Produção não está na lista de propósito: não é um tipo de ambiente que se possa escolher.
public static class EnvironmentKinds
{
    public const string Local = "local";
    public const string Development = "development";
    public const string Staging = "staging";
    public const string Other = "other";

    public const string Production = "production";

    public static bool IsKnown(string? kind) => kind is Local or Development or Staging or Other;
}

public static class AssessmentStates
{
    public const string Open = "open";
    public const string Cancelled = "cancelled";
}

// As etapas de uma avaliação, na ordem. Cada fase da entrega passa a preencher as suas; as que ainda não existem ficam pendentes.
public static class StageNames
{
    public const string Environment = "environment";
    public const string Understanding = "understanding";
    public const string Planning = "planning";
    public const string Approval = "approval";
    public const string Data = "data";
    public const string Execution = "execution";
    public const string Judgment = "judgment";
    public const string Report = "report";

    public static readonly IReadOnlyList<string> All = [Environment, Understanding, Planning, Approval, Data, Execution, Judgment, Report];
}

public static class StageStates
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Done = "done";
    public const string Blocked = "blocked";
    public const string Failed = "failed";
    public const string Skipped = "skipped";
}

// O que a conferência viu sobre autenticação. É um sinal com critério, não uma certeza: uma aplicação pode exigir login sem
// nenhum dos dois.
public static class AuthenticationHints
{
    public const string None = "none";
    // A resposta final foi 401 ou 403, ou trouxe WWW-Authenticate.
    public const string Challenge = "challenge";
    // A aplicação redirecionou para um caminho com nome de tela de entrada.
    public const string LoginRedirect = "login_redirect";
}

public static class AssessmentErrors
{
    public const string NotFound = "ASSESSMENT_NOT_FOUND";
    public const string Closed = "ASSESSMENT_CLOSED";
    public const string ProductionNotSupported = "ASSESSMENT_PRODUCTION_NOT_SUPPORTED";
    public const string EnvironmentInvalid = "ASSESSMENT_ENVIRONMENT_INVALID";
    public const string UrlInvalid = "ASSESSMENT_URL_INVALID";
    public const string OriginInvalid = "ASSESSMENT_ORIGIN_INVALID";
    public const string TooManyOrigins = "ASSESSMENT_TOO_MANY_ORIGINS";
    public const string CredentialsInvalid = "ASSESSMENT_CREDENTIALS_INVALID";
    public const string SecretTooShort = "ASSESSMENT_SECRET_TOO_SHORT";
}

// Os códigos do que a conferência encontrou e que não são recusa de regra de rede (esses são os NETWORK_*).
public static class CheckProblems
{
    public const string Unreachable = "ENVIRONMENT_UNREACHABLE";
    public const string Timeout = "ENVIRONMENT_TIMEOUT";
    public const string Tls = "ENVIRONMENT_TLS";
    public const string ServerError = "ENVIRONMENT_SERVER_ERROR";
    public const string RedirectLoop = "ENVIRONMENT_REDIRECT_LIMIT";
    public const string RedirectInvalid = "ENVIRONMENT_REDIRECT_INVALID";
}

/// <param name="BaseUrl">Sem consulta nem fragmento.</param>
/// <param name="AllowedOrigins">Inclui a origem do endereço base.</param>
/// <param name="ReadOnlyOrigins">Origens que a aplicação consulta e onde nada pode ser escrito.</param>
/// <param name="Pinned">O que foi conferido na criação para cada nome; nenhuma conferência posterior aceita outra coisa.</param>
public sealed record AssessmentEnvironment(
    string Kind,
    string BaseUrl,
    IReadOnlyList<string> AllowedOrigins,
    IReadOnlyList<string> ReadOnlyOrigins,
    bool AllowPrivateNetwork,
    IReadOnlyList<PinnedHost> Pinned)
{
    public NetworkScope Scope() => new(Kind == EnvironmentKinds.Local, AllowPrivateNetwork, AllowedOrigins, ReadOnlyOrigins, Pinned);
}

/// <summary>A versão do código na pasta do projeto quando a avaliação foi criada. Não é prova do que está publicado no ambiente.</summary>
/// <param name="State">O estado do git (repository, not-repository ou git-unavailable).</param>
/// <param name="Dirty">Há alteração local sem commit; nulo quando o git não respondeu.</param>
public sealed record AssessmentSource(string State, string? Branch, string? Commit, bool? Dirty);

public sealed record RedirectHop(int Status, string From, string To);

/// <param name="Reachable">A aplicação respondeu a um pedido HTTP, com qualquer status.</param>
/// <param name="FinalUrl">O último endereço que respondeu, sem consulta nem fragmento.</param>
public sealed record EnvironmentCheck(
    DateTimeOffset At,
    bool Reachable,
    int? Status,
    string? FinalUrl,
    IReadOnlyList<RedirectHop> Redirects,
    string AuthenticationHint,
    string? ProblemCode,
    string? Problem);

public sealed record AssessmentStage(string Name, string State, string? Reason);

public sealed record AssessmentRecord(
    string Contract,
    string Id,
    string ProjectId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string State,
    AssessmentEnvironment Environment,
    AssessmentSource Source,
    EnvironmentCheck Check,
    IReadOnlyList<AssessmentStage> Stages,
    IReadOnlyList<string> Limitations);

public interface IAssessmentStore
{
    void Save(AssessmentRecord record);

    AssessmentRecord? Find(string projectId, string assessmentId);

    // Da mais recente para a mais antiga.
    IReadOnlyList<AssessmentRecord> List(string projectId);

    // Apaga a pasta inteira da avaliação: o registro e tudo o que as etapas guardaram nela.
    bool Delete(string projectId, string assessmentId);
}
