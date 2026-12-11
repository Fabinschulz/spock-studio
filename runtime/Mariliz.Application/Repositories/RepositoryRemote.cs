using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Repositories;

public static class RepositoryProviders
{
    public const string GitHub = "github";
    public const string GitLab = "gitlab";
    public const string Bitbucket = "bitbucket";
    public const string Azure = "azure";
    public const string Other = "other";
}

/// <summary>
/// Um repositório remoto já validado. <see cref="CloneUrl"/> é sempre HTTPS, sem usuário, senha nem token: a credencial nunca
/// faz parte do endereço.
/// </summary>
public sealed record RepositoryRemote(string Provider, string Host, string Owner, string Name, string CloneUrl)
{
    public string FullName => $"{Owner}/{Name}";

    /// <summary>A mesma chave para as várias formas do mesmo endereço (https, scp, com ou sem ".git"), sem diferenciar maiúsculas.</summary>
    public string Key => $"{Host}/{Owner}/{Name}".ToLowerInvariant();
}

/// <summary>
/// Valida o endereço que a pessoa informou, antes de qualquer rede ou pasta. Só aceita o que dá para clonar sem risco: HTTPS (ou o
/// atalho <c>git@host:dono/repo</c> e <c>dono/repo</c>, que viram HTTPS), host com nome de domínio, sem credencial embutida, sem
/// porta, consulta ou fragmento. Recusa <c>file:</c>, <c>ext::</c>, <c>ssh:</c>, <c>git:</c>, <c>http:</c> e qualquer coisa que o git
/// leria como opção.
/// </summary>
public static partial class RepositoryRemoteParser
{
    public const string InvalidCode = "REPO_URL_INVALID";
    private const int MaxLength = 300;
    private const int MaxSegments = 10;

    [GeneratedRegex(@"^(?:[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\.)+[A-Za-z]{2,24}$")]
    private static partial Regex HostPattern();

    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex SegmentPattern();

    [GeneratedRegex(@"^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex ShorthandPattern();

    [GeneratedRegex(@"^git@(?<host>[^:/\s]+):(?<path>(?!//)\S+)$")]
    private static partial Regex ScpPattern();

    public static RepositoryRemote Parse(string? text) =>
        TryParse(text, out var remote, out var reason) ? remote! : throw new EngineException(InvalidCode, reason!);

    public static bool TryParse(string? text, out RepositoryRemote? remote, out string? reason)
    {
        remote = null;
        var raw = text?.Trim() ?? "";
        if (raw.Length == 0) return Fail("Informe o endereço do repositório.", out reason);
        if (raw.Length > MaxLength || raw.Any(c => char.IsWhiteSpace(c) || char.IsControl(c)))
            return Fail("O endereço do repositório não pode ter espaços nem caracteres de controle.", out reason);
        if (raw.StartsWith('-')) return Fail("O endereço do repositório não é válido.", out reason);

        string host, path;
        if (ShorthandPattern().IsMatch(raw))
        {
            host = "github.com";
            path = raw;
        }
        else if (ScpPattern().Match(raw) is { Success: true } scp)
        {
            host = scp.Groups["host"].Value;
            path = scp.Groups["path"].Value;
        }
        else if (Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            if (uri.Scheme != Uri.UriSchemeHttps)
                return Fail("Só endereços HTTPS são aceitos (por exemplo https://github.com/organizacao/projeto.git).", out reason);
            if (uri.UserInfo.Length > 0)
                return Fail("O endereço não pode trazer usuário, senha nem token. A autorização é feita pelo login do GitHub CLI, não pelo endereço.", out reason);
            if (!uri.IsDefaultPort) return Fail("O endereço não pode usar uma porta diferente da padrão.", out reason);
            if (uri.Query.Length > 0 || uri.Fragment.Length > 0) return Fail("O endereço não pode ter consulta nem fragmento.", out reason);
            host = uri.IdnHost;
            path = uri.AbsolutePath;
        }
        else
        {
            return Fail("Não reconheci o endereço. Use algo como https://github.com/organizacao/projeto.git ou organizacao/projeto.", out reason);
        }

        host = host.ToLowerInvariant();
        if (!HostPattern().IsMatch(host)) return Fail("O host do endereço precisa ser um nome de domínio (endereços IP e localhost não são aceitos).", out reason);

        var segments = path.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length is < 2 or > MaxSegments || segments.Any(segment => !SegmentPattern().IsMatch(segment) || segment is "." or ".."))
            return Fail("O endereço precisa ter o formato dono/repositório.", out reason);

        var name = segments[^1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? segments[^1][..^4] : segments[^1];
        if (name.Length == 0 || name is "." or "..") return Fail("O endereço precisa ter o formato dono/repositório.", out reason);

        var owner = string.Join('/', segments[..^1]);
        var provider = host switch
        {
            "github.com" => RepositoryProviders.GitHub,
            "gitlab.com" => RepositoryProviders.GitLab,
            "bitbucket.org" => RepositoryProviders.Bitbucket,
            "dev.azure.com" => RepositoryProviders.Azure,
            _ => RepositoryProviders.Other
        };
        remote = new RepositoryRemote(provider, host, owner, name, $"https://{host}/{owner}/{name}.git");
        reason = null;
        return true;
    }

    /// <summary>
    /// A chave de um endereço <b>que já está num repositório local</b> (o <c>origin</c>): aceita ssh, git e scp, ignora credencial e
    /// ".git". Nulo se não der para reconhecer. Só serve para comparar; nunca para clonar.
    /// </summary>
    public static string? KeyOf(string? remoteUrl) => Plain(remoteUrl)?.ToLowerInvariant();

    /// <summary>O endereço sem usuário nem senha, para mostrar e registrar. O que não for reconhecível não é mostrado.</summary>
    public static string? Redact(string? remoteUrl) => Plain(remoteUrl) is { } plain ? "https://" + plain : null;

    // "host/dono/repo" sem credencial, sem ".git" e sem mexer nas maiúsculas do caminho.
    private static string? Plain(string? remoteUrl)
    {
        var raw = remoteUrl?.Trim();
        if (string.IsNullOrEmpty(raw)) return null;
        string host, path;
        if (ScpPattern().Match(raw) is { Success: true } scp)
        {
            host = scp.Groups["host"].Value;
            path = scp.Groups["path"].Value;
        }
        else if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" or "ssh" or "git" && uri.Host.Length > 0)
        {
            host = uri.IdnHost;
            path = uri.AbsolutePath;
        }
        else return null;

        var trimmed = path.Trim('/');
        if (trimmed.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) trimmed = trimmed[..^4];
        return trimmed.Length == 0 ? null : $"{host.ToLowerInvariant()}/{trimmed}";
    }

    private static bool Fail(string message, out string? reason)
    {
        reason = message;
        return false;
    }
}
