using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.PullRequestOps;

/// <summary>
/// O GitHub como provedor das operações de pull request. As leituras usam o mesmo cliente dos conectores (só GET, com a repetição de sempre); as
/// escritas usam o transporte próprio (<see cref="IProviderWriteTransport"/>), uma tentativa só, sem repetir: uma escrita repetida às cegas pode
/// valer duas vezes. A credencial só existe no cabeçalho da chamada. O que o GitHub escreve na resposta de erro serve para classificar
/// (permissão, proteção de branch, conflito...) e nunca é repetido para a pessoa nem gravado.
/// </summary>
public sealed partial class GitHubPullRequestProvider(ConnectorClient reader, IProviderWriteTransport writer) : IPullRequestProvider
{
    private const string Api = "https://api.github.com";

    public string Provider => IntegrationProviders.GitHub;

    // ------------------------------------------------------------------------------------------------------------------------------
    // Leituras
    // ------------------------------------------------------------------------------------------------------------------------------

    public async Task<RepositoryFacts> ReadRepositoryAsync(ConnectorAccess access, string repository, CancellationToken ct)
    {
        var repo = Repo(repository);
        var userResponse = await GetAsync($"{Api}/user", access, ct);
        var user = Json(userResponse) as JsonObject ?? throw Invalid();
        var login = ConnectorJson.Text(user["login"]) ?? throw Invalid();
        var scopes = userResponse.Headers.TryGetValue("x-oauth-scopes", out var header)
            ? header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : null;

        var body = Json(await GetAsync($"{Api}/repos/{repo}", access, ct)) as JsonObject ?? throw Invalid();
        var methods = new List<string>();
        if (Allowed(body["allow_squash_merge"])) methods.Add(PrMergeMethods.Squash);
        if (Allowed(body["allow_merge_commit"])) methods.Add(PrMergeMethods.Merge);
        if (Allowed(body["allow_rebase_merge"])) methods.Add(PrMergeMethods.Rebase);

        return new RepositoryFacts(
            ConnectorJson.Text(body["full_name"]) ?? repo,
            login,
            ConnectorJson.Flag(body["archived"]),
            ConnectorJson.Text(body["default_branch"]) ?? "",
            methods,
            WriteAccessOf(body, scopes));
    }

    // O GitHub só informa os métodos de merge a quem pode escrever; quando o campo não vem, não se sabe, e o provedor recusa ao enviar.
    private static bool Allowed(JsonNode? node) => node is null || ConnectorJson.Flag(node);

    // Mesma leitura do preflight: a conta pode escrever (campo `permissions`)? o token clássico tem `repo` (ou `public_repo`, num repositório público)?
    private static string WriteAccessOf(JsonObject repository, string[]? scopes)
    {
        if (repository["permissions"] is not JsonObject permissions) return "unknown";
        if (!ConnectorJson.Flag(permissions["push"])) return "denied";
        if (scopes is null) return "granted";
        var isPublic = repository["private"] is JsonValue value && value.TryGetValue<bool>(out var isPrivate) && !isPrivate;
        return scopes.Contains("repo", StringComparer.Ordinal) || (isPublic && scopes.Contains("public_repo", StringComparer.Ordinal)) ? "granted" : "scope_missing";
    }

    public async Task<bool> BranchExistsAsync(ConnectorAccess access, string repository, string branch, CancellationToken ct)
    {
        var response = await GetAsync($"{Api}/repos/{Repo(repository)}/branches/{EscapeBranch(branch)}", access, ct);
        if (response.Status == 404) return false;
        _ = Json(response);
        return true;
    }

    public async Task<PullFacts?> FindOpenPullAsync(ConnectorAccess access, string repository, string head, CancellationToken ct)
    {
        var repo = Repo(repository);
        var owner = repo[..repo.IndexOf('/', StringComparison.Ordinal)];
        var page = Json(await GetAsync($"{Api}/repos/{repo}/pulls?state=open&head={Uri.EscapeDataString(owner + ":" + head)}&per_page=5", access, ct));
        return ConnectorJson.Objects(page).Select(ToPull).FirstOrDefault(pull => pull.Head == head);
    }

    public async Task<PullFacts> ReadPullAsync(ConnectorAccess access, string repository, int number, CancellationToken ct) =>
        ToPull(Json(await GetAsync($"{Api}/repos/{Repo(repository)}/pulls/{number}", access, ct)) as JsonObject ?? throw Invalid());

    public async Task<PullGate> ReadGateAsync(ConnectorAccess access, string repository, PullFacts pull, CancellationToken ct)
    {
        var repo = Repo(repository);
        var checks = new List<CheckFact>();
        var read = true;

        var runs = await GetAsync($"{Api}/repos/{repo}/commits/{pull.HeadSha}/check-runs?per_page=100", access, ct);
        if (runs.Status is 403 or 404 or 410)
        {
            read = false;
        }
        else if (Json(runs) is JsonObject runsBody)
        {
            checks.AddRange(ConnectorJson.Objects(runsBody["check_runs"])
                .Select(run => (Name: ConnectorJson.Text(run["name"]), Status: ConnectorJson.Text(run["status"]), Conclusion: ConnectorJson.Text(run["conclusion"])))
                .Where(run => run.Name is not null)
                .Select(run => new CheckFact(run.Name!, CheckState(run.Status, run.Conclusion))));
        }

        var statuses = await GetAsync($"{Api}/repos/{repo}/commits/{pull.HeadSha}/status?per_page=100", access, ct);
        if (statuses.Status is 403 or 404 or 410)
        {
            read = false;
        }
        else if (Json(statuses) is JsonObject statusBody)
        {
            checks.AddRange(ConnectorJson.Objects(statusBody["statuses"])
                .Select(item => (Name: ConnectorJson.Text(item["context"]), State: ConnectorJson.Text(item["state"])))
                .Where(item => item.Name is not null && item.State is not null)
                .Select(item => new CheckFact(item.Name!, item.State switch { "success" => "passed", "pending" => "pending", _ => "failed" })));
        }

        var reviews = Json(await GetAsync($"{Api}/repos/{repo}/pulls/{pull.Number}/reviews?per_page=100", access, ct));
        return new PullGate(read, checks.OrderBy(check => check.Name, StringComparer.Ordinal).ToList(), EffectiveReviews(reviews));
    }

    private static string CheckState(string? status, string? conclusion)
    {
        if (status != "completed") return "pending";
        return conclusion is "success" or "neutral" or "skipped" ? "passed" : "failed";
    }

    // Como o GitHub resume: um comentário depois da aprovação não desfaz a aprovação; só a última decisão de cada pessoa vale.
    private static List<ReviewFact> EffectiveReviews(JsonNode page) =>
        ConnectorJson.Objects(page)
            .Select(review => (Login: ConnectorJson.Text((review["user"] as JsonObject)?["login"]), State: ConnectorJson.Text(review["state"])?.ToUpperInvariant()))
            .Where(review => review.Login is not null && review.State is not null and not "PENDING")
            .GroupBy(review => review.Login!, StringComparer.OrdinalIgnoreCase)
            .Select(group =>
            {
                var decisive = group.LastOrDefault(review => review.State is "APPROVED" or "CHANGES_REQUESTED" or "DISMISSED");
                var chosen = decisive.Login is null ? group.Last() : decisive;
                return new ReviewFact(chosen.Login!, chosen.State!);
            })
            .OrderBy(review => review.Reviewer, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // ------------------------------------------------------------------------------------------------------------------------------
    // Escritas
    // ------------------------------------------------------------------------------------------------------------------------------

    public async Task<PullFacts> CreatePullAsync(ConnectorAccess access, string repository, CreatePullInput input, CancellationToken ct)
    {
        var body = new JsonObject { ["title"] = input.Title, ["head"] = input.Head, ["base"] = input.Base, ["body"] = input.Body, ["draft"] = input.Draft };
        var created = await WriteAsync("POST", $"{Api}/repos/{Repo(repository)}/pulls", body, access, ct);
        return ToPull(created as JsonObject ?? throw Invalid());
    }

    public Task UpdatePullAsync(ConnectorAccess access, string repository, int number, string title, string body, CancellationToken ct) =>
        WriteAsync("PATCH", $"{Api}/repos/{Repo(repository)}/pulls/{number}", new JsonObject { ["title"] = title, ["body"] = body }, access, ct);

    // Para o GitHub, a conversa do pull request é a da issue de mesmo número.
    public Task CommentAsync(ConnectorAccess access, string repository, int number, string body, CancellationToken ct) =>
        WriteAsync("POST", $"{Api}/repos/{Repo(repository)}/issues/{number}/comments", new JsonObject { ["body"] = body }, access, ct);

    public Task ReviewAsync(ConnectorAccess access, string repository, int number, bool approve, string body, string headSha, CancellationToken ct) =>
        WriteAsync("POST", $"{Api}/repos/{Repo(repository)}/pulls/{number}/reviews",
            new JsonObject { ["event"] = approve ? "APPROVE" : "REQUEST_CHANGES", ["body"] = body, ["commit_id"] = headSha }, access, ct);

    public async Task<MergeOutcome> MergeAsync(ConnectorAccess access, string repository, int number, string method, string headSha, CancellationToken ct)
    {
        var result = await WriteAsync("PUT", $"{Api}/repos/{Repo(repository)}/pulls/{number}/merge",
            new JsonObject { ["merge_method"] = method, ["sha"] = headSha }, access, ct, merge: true);
        if (result is not JsonObject { } body || !ConnectorJson.Flag(body["merged"]))
            throw new EngineException(PrErrors.NotMergeable, "O provedor não mesclou o pull request.");
        return new MergeOutcome(ConnectorJson.Text(body["sha"]));
    }

    private async Task<JsonNode?> WriteAsync(string method, string url, JsonObject body, ConnectorAccess access, CancellationToken ct, bool merge = false)
    {
        ConnectorResponse response;
        try
        {
            response = await Bounded(token => writer.SendAsync(new ProviderWriteRequest(method, new Uri(url), Headers(access), body.ToJsonString()), token), ct);
        }
        catch (ConnectorTransportException)
        {
            throw new EngineException(PrErrors.Network, "Não foi possível falar com o provedor. A ação pode não ter sido feita: confira o pull request antes de tentar de novo.");
        }

        if (response.Status is >= 200 and < 300)
        {
            try
            {
                return string.IsNullOrWhiteSpace(response.Body) ? null : JsonNode.Parse(response.Body);
            }
            catch (System.Text.Json.JsonException)
            {
                // O provedor aceitou; só o corpo veio fora do formato. Quem precisa do corpo (criar, mesclar) confere o que faltou.
                return null;
            }
        }
        throw Failure(response, merge);
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Erros: o texto do provedor só classifica
    // ------------------------------------------------------------------------------------------------------------------------------

    internal static EngineException Failure(ConnectorResponse response, bool merge = false)
    {
        var said = ProviderSaid(response.Body);
        var limited = response.Headers.ContainsKey("retry-after") || (response.Headers.TryGetValue("x-ratelimit-remaining", out var remaining) && remaining.Trim() == "0");

        switch (response.Status)
        {
            case 401:
                return new EngineException(PrErrors.CredentialRejected, "O provedor recusou a credencial. Entre de novo ou troque o token em Serviços.");
            case 429:
                return RateLimited();
            case 403 when limited:
                return RateLimited();
            case 403 when response.Headers.ContainsKey("x-github-sso"):
                return new EngineException(PrErrors.SsoRequired, "A organização exige autorizar o token com o login único (SSO). Autorize o token no GitHub e tente de novo.");
            case 403 or 405 when ProtectionHint(said):
                return new EngineException(PrErrors.BranchProtected, "A proteção do branch do repositório não deixa fazer isto agora (aprovações, checks ou regras exigidas). O Spock não contorna proteções.");
            case 403:
                return new EngineException(PrErrors.PermissionDenied, "A credencial não tem permissão para esta ação neste repositório.");
            case 404 or 410:
                return new EngineException(PrErrors.NotFound, "O pull request ou o repositório não existe, ou a credencial não o alcança.");
            case 405 when merge:
                return new EngineException(PrErrors.NotMergeable, "O provedor diz que o pull request não pode ser mesclado agora (conflito, método não permitido ou checks pendentes).");
            case 409:
                return new EngineException(PrErrors.Conflict, "O estado do pull request mudou depois da sua confirmação (novo commit ou conflito). Revise e confirme de novo.");
            case 422 when said.Contains("already exists", StringComparison.Ordinal):
                return new EngineException(PrErrors.AlreadyExists, "Já existe um pull request aberto para esta branch.");
            case 422 when said.Contains("no commits between", StringComparison.Ordinal):
                return new EngineException(PrErrors.NoChanges, "Não há commits novos entre a base e a branch: não há o que propor.");
            case 422:
                return new EngineException(PrErrors.ValidationFailed, "O provedor recusou os dados enviados (por exemplo, aprovar o próprio pull request ou uma branch inválida).");
            case >= 500:
                return new EngineException(PrErrors.ProviderUnavailable, "O provedor não respondeu. A ação pode não ter sido feita: confira o pull request antes de tentar de novo.");
            default:
                return new EngineException(PrErrors.ProviderRejected, "O provedor recusou a ação.");
        }
    }

    private static EngineException RateLimited() =>
        new(PrErrors.RateLimited, "O provedor limitou as chamadas desta credencial. Tente de novo mais tarde.");

    private static bool ProtectionHint(string said) =>
        said.Contains("protect", StringComparison.Ordinal) || said.Contains("approving review", StringComparison.Ordinal)
        || said.Contains("status check", StringComparison.Ordinal) || said.Contains("ruleset", StringComparison.Ordinal) || said.Contains("rule violations", StringComparison.Ordinal);

    // Só para classificar: minúsculas, mensagem e erros juntos, nunca devolvido nem gravado.
    private static string ProviderSaid(string body)
    {
        try
        {
            if (JsonNode.Parse(body) is not JsonObject root) return "";
            var parts = new List<string> { ConnectorJson.Text(root["message"]) ?? "" };
            parts.AddRange(ConnectorJson.Objects(root["errors"]).Select(error => ConnectorJson.Text(error["message"]) ?? ""));
            return string.Join(" | ", parts).ToLowerInvariant();
        }
        catch (System.Text.Json.JsonException)
        {
            return "";
        }
    }

    // ------------------------------------------------------------------------------------------------------------------------------
    // Apoio
    // ------------------------------------------------------------------------------------------------------------------------------

    private async Task<ConnectorResponse> GetAsync(string url, ConnectorAccess access, CancellationToken ct)
    {
        try
        {
            return await Bounded(token => reader.GetAsync(new ConnectorRequest(new Uri(url), Headers(access)), token), ct);
        }
        catch (EngineException ex) when (ex.Code == "INTEGRATION_RATE_LIMITED")
        {
            throw RateLimited();
        }
        catch (EngineException ex) when (ex.Code == "INTEGRATION_UNAVAILABLE")
        {
            throw new EngineException(PrErrors.ProviderUnavailable, "O provedor não respondeu. Tente de novo em alguns minutos.");
        }
    }

    private static async Task<T> Bounded<T>(Func<CancellationToken, Task<T>> call, CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linked.CancelAfter(PrLimits.CallTimeout);
        try
        {
            return await call(linked.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new EngineException(PrErrors.Timeout, "O provedor demorou mais que o tempo máximo desta chamada. A ação pode não ter sido feita: confira o pull request antes de tentar de novo.");
        }
    }

    private static JsonNode Json(ConnectorResponse response)
    {
        if (response.Status is < 200 or >= 300) throw Failure(response);
        try
        {
            return JsonNode.Parse(response.Body) ?? throw Invalid();
        }
        catch (System.Text.Json.JsonException)
        {
            throw Invalid();
        }
    }

    private static PullFacts ToPull(JsonObject entry)
    {
        var head = entry["head"] as JsonObject ?? throw Invalid();
        var merged = ConnectorJson.Flag(entry["merged"]) || ConnectorJson.Text(entry["merged_at"]) is not null;
        var state = merged ? "merged" : ConnectorJson.Text(entry["state"]) == "open" ? "open" : "closed";
        var url = ConnectorJson.Text(entry["html_url"]);
        var number = entry["number"] is JsonValue value && value.TryGetValue<int>(out var parsed) && parsed >= 1 ? parsed : throw Invalid();

        return new PullFacts(
            number,
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 ? uri.AbsoluteUri : "",
            state,
            ConnectorJson.Flag(entry["draft"]),
            ConnectorJson.Text(entry["title"]) ?? "",
            ConnectorJson.Text(entry["body"]) ?? "",
            ConnectorJson.Text(head["ref"]) ?? throw Invalid(),
            ConnectorJson.Text(head["sha"]) ?? throw Invalid(),
            ConnectorJson.Text((entry["base"] as JsonObject)?["ref"]) ?? "",
            ConnectorJson.Text((entry["user"] as JsonObject)?["login"]) ?? "",
            ConnectorJson.Text(entry["mergeable_state"]) ?? "unknown");
    }

    private static Dictionary<string, string> Headers(ConnectorAccess access) => new()
    {
        ["Authorization"] = "Bearer " + access.Secret,
        ["Accept"] = "application/vnd.github+json",
        ["X-GitHub-Api-Version"] = GitHubConnector.ApiVersion,
        ["User-Agent"] = "Mariliz-Studio"
    };

    private static string Repo(string repository) =>
        RepositoryPattern().IsMatch(repository) && !repository.EndsWith("/.", StringComparison.Ordinal) && !repository.EndsWith("/..", StringComparison.Ordinal)
            ? repository
            : throw new EngineException(PrErrors.InvalidInput, "O repositório da fonte não tem o formato dono/repositório.");

    private static string EscapeBranch(string branch) => string.Join('/', branch.Split('/').Select(Uri.EscapeDataString));

    private static EngineException Invalid() => new(PrErrors.InvalidResponse, "O provedor respondeu fora do formato esperado.");

    [GeneratedRegex("^[A-Za-z0-9](?:[A-Za-z0-9-]{0,38})/[A-Za-z0-9._-]{1,100}$")]
    private static partial Regex RepositoryPattern();
}
