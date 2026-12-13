using System.Text.Json.Nodes;
using System.Web;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Tests.Support;

/// <summary>
/// Um GitHub falso, local e com estado, para as operações de pull request: o mesmo objeto atende as leituras (<see cref="IConnectorTransport"/>) e as escritas
/// (<see cref="IProviderWriteTransport"/>) e imita as respostas e os erros que a API devolve. Nenhuma chamada sai da máquina: nada aqui foi provado contra o GitHub real.
/// </summary>
internal sealed class FakeProviderRepo : IConnectorTransport, IProviderWriteTransport
{
    public const string Repository = FakeGitHub.Repository;

    public sealed class Pull(int number)
    {
        public int Number { get; } = number;
        public string Title { get; set; } = "Frete com desconto";
        public string Body { get; set; } = "Corpo original";
        public string Head { get; set; } = "feat/frete";
        public string Base { get; set; } = "main";
        public string Author { get; set; } = "dev-ana";
        public string State { get; set; } = "open";
        public bool Merged { get; set; }
        public bool Draft { get; set; }
        public string MergeableState { get; set; } = "clean";
        public string Sha { get; set; } = ("beef" + number.ToString("x4", System.Globalization.CultureInfo.InvariantCulture)).PadRight(40, '0');
        public List<(string Name, string Status, string? Conclusion)> CheckRuns { get; } = [("ci", "completed", "success")];
        public List<(string Context, string State)> Statuses { get; } = [];
        public List<(string Login, string State)> Reviews { get; } = [];
        public List<string> Comments { get; } = [];
    }

    public string Viewer { get; set; } = "octo";
    public string? Scopes { get; set; } = "repo, read:org";
    public bool? Push { get; set; } = true;
    public bool Archived { get; set; }
    public string DefaultBranch { get; set; } = "main";
    public bool AllowSquash { get; set; } = true;
    public bool AllowMerge { get; set; } = true;
    public bool AllowRebase { get; set; } = true;
    public HashSet<string> Branches { get; } = ["main", "feat/frete"];
    public Dictionary<int, Pull> Pulls { get; } = [];

    /// <summary>Os pedidos como o provedor os recebeu, com o cabeçalho de credencial já tirado: o teste confere o que ele viu.</summary>
    public List<ConnectorRequest> Reads { get; } = [];
    public List<ProviderWriteRequest> Writes { get; } = [];

    /// <summary>Recebe o método e o caminho; devolver uma resposta substitui o comportamento normal (403, 404, 409, 422, 429...).</summary>
    public Func<string, string, ConnectorResponse?>? Intercept { get; set; }

    /// <summary>Como uma rede que caiu no meio da escrita.</summary>
    public Exception? WriteFailure { get; set; }

    public bool BranchProtectionRequiresApproval { get; set; }
    public bool NoCommitsBetween { get; set; }

    public Pull Add(int number = 7, Action<Pull>? configure = null)
    {
        var pull = new Pull(number);
        configure?.Invoke(pull);
        Pulls[number] = pull;
        return pull;
    }

    public Task<ConnectorResponse> GetAsync(ConnectorRequest request, CancellationToken ct)
    {
        Reads.Add(request);
        return Task.FromResult(Respond("GET", request.Url, request.Headers, ""));
    }

    public Task<ConnectorResponse> SendAsync(ProviderWriteRequest request, CancellationToken ct)
    {
        Writes.Add(request);
        if (WriteFailure is not null) return Task.FromException<ConnectorResponse>(WriteFailure);
        return Task.FromResult(Respond(request.Method, request.Url, request.Headers, request.Body));
    }

    private ConnectorResponse Respond(string method, Uri url, IReadOnlyDictionary<string, string> headers, string body)
    {
        Assert.Equal("api.github.com", url.Host);
        if (headers.GetValueOrDefault("Authorization") != "Bearer " + FakeGitHub.Token) return Fail(401, "Bad credentials");
        var path = url.AbsolutePath;
        if (Intercept?.Invoke(method, path) is { } forced) return forced;

        var query = HttpUtility.ParseQueryString(url.Query);
        if (method == "GET")
        {
            if (path == "/user") return Ok(new JsonObject { ["login"] = Viewer }, Scopes is null ? [] : [("x-oauth-scopes", Scopes)]);
            if (path == $"/repos/{Repository}") return Ok(RepositoryBody());
            if (path.StartsWith($"/repos/{Repository}/branches/", StringComparison.Ordinal))
                return Branches.Contains(Uri.UnescapeDataString(path[$"/repos/{Repository}/branches/".Length..])) ? Ok(new JsonObject { ["name"] = "x" }) : Fail(404, "Branch not found");
            if (path == $"/repos/{Repository}/pulls")
            {
                var head = (query["head"] ?? "").Split(':').Last();
                return Ok(new JsonArray(Pulls.Values.Where(p => p.State == "open" && p.Head == head).Select(p => (JsonNode)PullBody(p)).ToArray()));
            }
            var parts = path[$"/repos/{Repository}/".Length..].Split('/');
            if (parts[0] == "pulls" && parts.Length == 2 && int.TryParse(parts[1], out var number))
                return Pulls.TryGetValue(number, out var one) ? Ok(PullBody(one)) : Fail(404, "Not Found");
            if (parts[0] == "pulls" && parts.Length == 3 && parts[2] == "reviews" && int.TryParse(parts[1], out var reviewed))
                return Pulls.TryGetValue(reviewed, out var withReviews)
                    ? Ok(new JsonArray(withReviews.Reviews.Select(r => (JsonNode)new JsonObject { ["user"] = new JsonObject { ["login"] = r.Login }, ["state"] = r.State }).ToArray()))
                    : Fail(404, "Not Found");
            if (parts[0] == "commits" && parts.Length == 3 && Pulls.Values.FirstOrDefault(p => p.Sha == parts[1]) is { } byCommit)
            {
                return parts[2] == "check-runs"
                    ? Ok(new JsonObject
                    {
                        ["total_count"] = byCommit.CheckRuns.Count,
                        ["check_runs"] = new JsonArray(byCommit.CheckRuns.Select(run => (JsonNode)new JsonObject { ["name"] = run.Name, ["status"] = run.Status, ["conclusion"] = run.Conclusion }).ToArray())
                    })
                    : Ok(new JsonObject
                    {
                        ["state"] = "success", ["total_count"] = byCommit.Statuses.Count,
                        ["statuses"] = new JsonArray(byCommit.Statuses.Select(s => (JsonNode)new JsonObject { ["context"] = s.Context, ["state"] = s.State }).ToArray())
                    });
            }
            return Fail(404, "Not Found");
        }

        var input = string.IsNullOrEmpty(body) ? new JsonObject() : JsonNode.Parse(body)!.AsObject();
        if (method == "POST" && path == $"/repos/{Repository}/pulls") return CreatePull(input);

        var segments = path[$"/repos/{Repository}/".Length..].Split('/');
        if (segments.Length < 2 || !int.TryParse(segments[1], out var target) || !Pulls.TryGetValue(target, out var pull)) return Fail(404, "Not Found");
        return (method, segments[0], segments.Length > 2 ? segments[2] : "") switch
        {
            ("PATCH", "pulls", "") => Update(pull, input),
            ("POST", "issues", "comments") => Comment(pull, input),
            ("POST", "pulls", "reviews") => Review(pull, input),
            ("PUT", "pulls", "merge") => Merge(pull, input),
            _ => Fail(404, "Not Found")
        };
    }

    private ConnectorResponse CreatePull(JsonObject input)
    {
        var head = input["head"]!.GetValue<string>();
        if (!Branches.Contains(head)) return Fail(422, "Validation Failed", "head invalid");
        if (Pulls.Values.Any(p => p.State == "open" && p.Head == head)) return Fail(422, "Validation Failed", $"A pull request already exists for acme:{head}.");
        if (NoCommitsBetween) return Fail(422, "Validation Failed", $"No commits between main and {head}");
        var pull = new Pull(Pulls.Count == 0 ? 1 : Pulls.Keys.Max() + 1)
        {
            Title = input["title"]!.GetValue<string>(), Body = input["body"]!.GetValue<string>(), Head = head, Base = input["base"]!.GetValue<string>(),
            Draft = input["draft"]!.GetValue<bool>(), Author = Viewer
        };
        Pulls[pull.Number] = pull;
        return new ConnectorResponse(201, Headers(), PullBody(pull).ToJsonString());
    }

    private ConnectorResponse Update(Pull pull, JsonObject input)
    {
        pull.Title = input["title"]!.GetValue<string>();
        pull.Body = input["body"]!.GetValue<string>();
        return Ok(PullBody(pull));
    }

    private ConnectorResponse Comment(Pull pull, JsonObject input)
    {
        pull.Comments.Add(input["body"]!.GetValue<string>());
        return new ConnectorResponse(201, Headers(), "{\"id\":1}");
    }

    private ConnectorResponse Review(Pull pull, JsonObject input)
    {
        if (pull.Author == Viewer) return Fail(422, "Unprocessable Entity", "Can not approve your own pull request");
        if (input["commit_id"]!.GetValue<string>() != pull.Sha) return Fail(422, "Unprocessable Entity", "commit_id is not part of the pull request");
        pull.Reviews.Add((Viewer, input["event"]!.GetValue<string>() == "APPROVE" ? "APPROVED" : "CHANGES_REQUESTED"));
        return Ok(new JsonObject { ["id"] = 1 });
    }

    private ConnectorResponse Merge(Pull pull, JsonObject input)
    {
        if (pull.State != "open") return Fail(405, "Pull Request is not mergeable");
        if (input["sha"]!.GetValue<string>() != pull.Sha) return Fail(409, "Head branch was modified. Review and try the merge again.");
        if (BranchProtectionRequiresApproval && !pull.Reviews.Any(r => r.State == "APPROVED"))
            return Fail(405, "At least 1 approving review is required by reviewers with write access.");
        if (pull.MergeableState == "dirty") return Fail(405, "Pull Request is not mergeable");
        pull.State = "closed";
        pull.Merged = true;
        return Ok(new JsonObject { ["merged"] = true, ["sha"] = "abc123abc123abc123abc123abc123abc123abc1", ["message"] = "Pull Request successfully merged" });
    }

    private JsonObject RepositoryBody()
    {
        var body = new JsonObject
        {
            ["full_name"] = Repository, ["archived"] = Archived, ["default_branch"] = DefaultBranch, ["private"] = true,
            ["allow_squash_merge"] = AllowSquash, ["allow_merge_commit"] = AllowMerge, ["allow_rebase_merge"] = AllowRebase
        };
        if (Push is { } push) body["permissions"] = new JsonObject { ["push"] = push };
        return body;
    }

    private static JsonObject PullBody(Pull pull) => new()
    {
        ["number"] = pull.Number, ["title"] = pull.Title, ["body"] = pull.Body, ["state"] = pull.State, ["merged"] = pull.Merged, ["draft"] = pull.Draft,
        ["html_url"] = $"https://github.com/{Repository}/pull/{pull.Number}", ["mergeable_state"] = pull.MergeableState,
        ["user"] = new JsonObject { ["login"] = pull.Author },
        ["head"] = new JsonObject { ["ref"] = pull.Head, ["sha"] = pull.Sha }, ["base"] = new JsonObject { ["ref"] = pull.Base }
    };

    public static Dictionary<string, string> Headers(params (string Name, string Value)[] headers) => FakeConnectorTransport.Headers(headers);

    public static ConnectorResponse Ok(JsonNode body, params (string Name, string Value)[] headers) => new(200, Headers(headers), body.ToJsonString());

    public static ConnectorResponse Fail(int status, string message, string? detail = null, params (string Name, string Value)[] headers)
    {
        var body = new JsonObject { ["message"] = message };
        if (detail is not null) body["errors"] = new JsonArray(new JsonObject { ["message"] = detail });
        return new ConnectorResponse(status, Headers(headers), body.ToJsonString());
    }
}
