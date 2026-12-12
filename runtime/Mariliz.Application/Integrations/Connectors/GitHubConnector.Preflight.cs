using System.Text.Json.Nodes;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Integrations;

// A pré-checagem do GitHub: duas leituras (`/user` e o próprio repositório) e nenhuma escrita. Criar branch e abrir PR só se provam
// escrevendo, então a resposta sai do que o GitHub diz da credencial: a permissão da conta no repositório (`permissions`) e, no token
// clássico, os escopos do cabeçalho. O token de acesso refinado não informa o que ele próprio pode, e aí o achado é `not_verified`.
public sealed partial class GitHubConnector : IPreflightConnector
{
    public async Task ProbeCapabilitiesAsync(
        ConnectorAccess access, DataScope scope, PreflightRequest request, Action<ProbeFinding> report, CancellationToken ct)
    {
        var wanted = request.Capabilities;
        var repositoryCapabilities = wanted.Where(capability => capability != PreflightCapabilities.GitConnected).ToList();

        string[]? scopes = null;
        var connected = ProbeFinding.Ok(PreflightCapabilities.GitConnected);
        try
        {
            var response = await PreflightProbes.BoundedAsync(request.PerCall, ct, token => client.GetAsync(Request($"{Api}/user", access), token));
            _ = ConnectorJson.RequiredText(ConnectorJson.Parse(response)["login"]);
            scopes = ScopesOf(response);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && PreflightProbes.FindingOf(PreflightCapabilities.GitConnected, ex) is { } failed)
        {
            connected = failed;
        }

        if (wanted.Contains(PreflightCapabilities.GitConnected)) report(connected);
        if (connected.Status != PreflightStatus.Ok)
        {
            foreach (var capability in repositoryCapabilities) report(connected with { Capability = capability });
            return;
        }
        if (repositoryCapabilities.Count == 0) return;

        ConnectorResponse repository;
        try
        {
            repository = await PreflightProbes.BoundedAsync(request.PerCall, ct,
                token => client.GetAsync(Request($"{Api}/repos/{NormalizeResource(scope.Resource)}", access), token));
        }
        catch (Exception ex) when (ex is not OperationCanceledException && PreflightProbes.FindingOf(PreflightCapabilities.GitRepositoryAccess, ex) is { } failed)
        {
            foreach (var capability in repositoryCapabilities) report(failed with { Capability = capability });
            return;
        }

        var repositoryAccess = RepositoryAccess(repository);
        if (wanted.Contains(PreflightCapabilities.GitRepositoryAccess)) report(repositoryAccess.Finding);
        if (repositoryAccess.Body is null)
        {
            foreach (var capability in repositoryCapabilities.Where(capability => capability != PreflightCapabilities.GitRepositoryAccess))
                report(repositoryAccess.Finding with { Capability = capability });
            return;
        }

        var writing = WriteAccess(repositoryAccess.Body, scopes);
        if (wanted.Contains(PreflightCapabilities.GitPush)) report(writing with { Capability = PreflightCapabilities.GitPush });
        if (wanted.Contains(PreflightCapabilities.GitOpenPullRequest)) report(writing with { Capability = PreflightCapabilities.GitOpenPullRequest });
    }

    // O cabeçalho só existe no token clássico (inclusive o do gh): sem ele não há como saber o que o token permite.
    private static string[]? ScopesOf(ConnectorResponse response) =>
        response.Headers.TryGetValue("x-oauth-scopes", out var header)
            ? header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : null;

    private static (ProbeFinding Finding, JsonObject? Body) RepositoryAccess(ConnectorResponse response)
    {
        var capability = PreflightCapabilities.GitRepositoryAccess;
        switch (response.Status)
        {
            case 200:
                try
                {
                    return ConnectorJson.Parse(response) is JsonObject body
                        ? (ProbeFinding.Ok(capability), body)
                        : (ProbeFinding.NotVerified(capability, PreflightReasons.InvalidResponse), null);
                }
                catch (EngineException)
                {
                    return (ProbeFinding.NotVerified(capability, PreflightReasons.InvalidResponse), null);
                }
            case 401:
                return (ProbeFinding.Missing(capability, PreflightReasons.CredentialRejected), null);
            // O GitHub responde 404 a quem não tem acesso a um repositório privado.
            case 404 or 410:
                return (ProbeFinding.Missing(capability, PreflightReasons.NotFound), null);
            case 403:
                return (ProbeFinding.Missing(capability,
                    response.Headers.ContainsKey("x-github-sso") ? PreflightReasons.SsoRequired : PreflightReasons.PermissionDenied), null);
            case 429:
                return (ProbeFinding.NotVerified(capability, PreflightReasons.RateLimited), null);
            case >= 500:
                return (ProbeFinding.NotVerified(capability, PreflightReasons.ProviderUnavailable), null);
            default:
                return (ProbeFinding.NotVerified(capability, PreflightReasons.InvalidResponse), null);
        }
    }

    // Empurrar e abrir PR pedem a mesma coisa da conta e do token. O que se sabe: a conta pode escrever? o token clássico tem `repo`
    // (ou `public_repo`, num repositório público)? O que não se sabe fica como não verificado.
    private static ProbeFinding WriteAccess(JsonObject repository, string[]? scopes)
    {
        const string capability = PreflightCapabilities.GitPush;
        if (ConnectorJson.Flag(repository["archived"])) return ProbeFinding.Missing(capability, PreflightReasons.Archived);
        if (repository["permissions"] is not JsonObject permissions) return ProbeFinding.NotVerified(capability, PreflightReasons.PermissionsNotReported);
        if (!ConnectorJson.Flag(permissions["push"])) return ProbeFinding.Missing(capability, PreflightReasons.PermissionDenied);

        if (scopes is null) return ProbeFinding.NotVerified(capability, PreflightReasons.TokenUnscoped);
        var isPublic = repository["private"] is JsonValue { } value && value.TryGetValue<bool>(out var isPrivate) && !isPrivate;
        var allowed = scopes.Contains("repo", StringComparer.Ordinal) || (isPublic && scopes.Contains("public_repo", StringComparer.Ordinal));
        return allowed ? ProbeFinding.Ok(capability) : ProbeFinding.Missing(capability, PreflightReasons.ScopeMissing);
    }
}
