using System.Collections.Specialized;
using System.Text.Json.Nodes;
using System.Web;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Tests.Support;

// A API do GitHub, só no que a leitura ao vivo de um pull request pede (pull, commits, files, check-runs, status, reviews, comments).
// Tem a forma da resposta real; nenhuma chamada sai para a rede. Qualquer rota que não seja dela cai no FakeGitHub.
internal sealed class FakePullRequestApi(FakeGitHub fallback)
{
    public const string Sha = "c0ffee0000000000000000000000000000000001";

    public int Number { get; set; } = 7;
    public string Title { get; set; } = "APP-123 Corrigir o cálculo do frete";
    public string? Body { get; set; } = "Corrige o frete.\n\nFecha APP-123.";
    public string Branch { get; set; } = "spock/app-123-frete";
    public string State { get; set; } = "open";
    public bool Draft { get; set; }
    public string HtmlUrl { get; set; } = "https://github.com/acme/app/pull/7";

    public List<JsonObject> Commits { get; } = [];
    public List<JsonObject> Files { get; } = [];
    public List<JsonObject> CheckRuns { get; } = [];
    public List<JsonObject> Statuses { get; } = [];
    public List<JsonObject> Reviews { get; } = [];
    public List<JsonObject> Inline { get; } = [];
    public List<JsonObject> Conversation { get; } = [];
    public int? CommitsCount { get; set; }
    public int? ChangedFiles { get; set; }

    /// <summary>Recebe o trecho (pull, commits, files, check-runs, status, reviews, comments, issue-comments) e pode trocar a resposta.</summary>
    public Func<string, ConnectorResponse?>? Fail { get; set; }

    public List<string> Hits { get; } = [];

    public ConnectorResponse Respond(ConnectorRequest request)
    {
        var path = request.Url.AbsolutePath.ToLowerInvariant();
        var prefix = $"/repos/{FakeGitHub.Repository}/";
        if (request.Url.Host != "api.github.com" || !path.StartsWith(prefix, StringComparison.Ordinal)) return fallback.Respond(request);

        var rest = path[prefix.Length..];
        var kind = rest switch
        {
            var r when r == $"pulls/{Number}" => "pull",
            var r when r == $"pulls/{Number}/commits" => "commits",
            var r when r == $"pulls/{Number}/files" => "files",
            var r when r == $"pulls/{Number}/reviews" => "reviews",
            var r when r == $"pulls/{Number}/comments" => "comments",
            var r when r == $"issues/{Number}/comments" => "issue-comments",
            var r when r == $"commits/{Sha}/check-runs" => "check-runs",
            var r when r == $"commits/{Sha}/status" => "status",
            _ => null
        };
        if (kind is null) return fallback.Respond(request);
        if (request.Headers.GetValueOrDefault("Authorization") != "Bearer " + FakeGitHub.Token)
            return new ConnectorResponse(401, FakeConnectorTransport.Headers(), "{\"message\":\"Bad credentials\"}");

        Hits.Add(kind + request.Url.Query);
        if (Fail?.Invoke(kind) is { } failure) return failure;
        var query = HttpUtility.ParseQueryString(request.Url.Query);
        return kind switch
        {
            "pull" => FakeConnectorTransport.Json(PullBody()),
            "commits" => Page(Commits, query, kind),
            "files" => Page(Files, query, kind),
            "reviews" => Page(Reviews, query, kind),
            "comments" => Page(Inline, query, kind),
            "issue-comments" => Page(Conversation, query, kind),
            "check-runs" => FakeConnectorTransport.Json(new JsonObject
            {
                ["total_count"] = CheckRuns.Count, ["check_runs"] = new JsonArray(CheckRuns.Select(run => (JsonNode)run.DeepClone()).ToArray())
            }),
            _ => FakeConnectorTransport.Json(new JsonObject
            {
                ["state"] = Statuses.Any(status => status["state"]!.GetValue<string>() == "failure") ? "failure" : "success",
                ["total_count"] = Statuses.Count, ["statuses"] = new JsonArray(Statuses.Select(status => (JsonNode)status.DeepClone()).ToArray())
            })
        };
    }

    private static ConnectorResponse Page(List<JsonObject> items, NameValueCollection query, string kind)
    {
        var size = int.Parse(query["per_page"] ?? "30");
        var page = int.Parse(query["page"] ?? "1");
        var slice = items.Skip((page - 1) * size).Take(size).Select(item => (JsonNode)item.DeepClone()).ToArray();
        return FakeConnectorTransport.Json(new JsonArray(slice),
            items.Count > page * size ? [("link", $"<https://api.github.com/repositories/1/{kind}?page={page + 1}>; rel=\"next\"")] : []);
    }

    private JsonObject PullBody() => new()
    {
        ["number"] = Number,
        ["title"] = Title,
        ["body"] = Body,
        ["state"] = State == "merged" ? "closed" : State,
        ["merged"] = State == "merged",
        ["merged_at"] = State == "merged" ? "2026-12-09T10:00:00Z" : null,
        ["draft"] = Draft,
        ["html_url"] = HtmlUrl,
        ["user"] = new JsonObject { ["login"] = "agente-spock" },
        ["head"] = new JsonObject { ["ref"] = Branch, ["sha"] = Sha },
        ["base"] = new JsonObject { ["ref"] = "main" },
        ["mergeable_state"] = "clean",
        ["created_at"] = "2026-12-08T09:00:00Z",
        ["updated_at"] = "2026-12-09T09:30:00Z",
        ["additions"] = 12,
        ["deletions"] = 3,
        ["commits"] = CommitsCount ?? Commits.Count,
        ["changed_files"] = ChangedFiles ?? Files.Count,
        ["requested_reviewers"] = new JsonArray(new JsonObject { ["login"] = "bruno" }),
        ["requested_teams"] = new JsonArray()
    };

    public static JsonObject Commit(string sha, string message, string author = "Ana Souza", string date = "2026-12-08T10:00:00Z") => new()
    {
        ["sha"] = sha,
        ["commit"] = new JsonObject { ["message"] = message, ["author"] = new JsonObject { ["name"] = author, ["date"] = date } },
        ["author"] = new JsonObject { ["login"] = "ana" }
    };

    public static JsonObject ChangedFile(string path, string status, int additions, int deletions, string? patch, string? previous = null) => new()
    {
        ["filename"] = path, ["status"] = status, ["additions"] = additions, ["deletions"] = deletions, ["changes"] = additions + deletions,
        ["patch"] = patch, ["previous_filename"] = previous
    };

    public static JsonObject Run(string name, string status, string? conclusion, string? url = "https://github.com/acme/app/actions/runs/1") => new()
    {
        ["name"] = name, ["status"] = status, ["conclusion"] = conclusion, ["html_url"] = url, ["completed_at"] = status == "completed" ? "2026-12-09T09:00:00Z" : null
    };

    public static JsonObject Review(long id, string login, string state, string? body, string at = "2026-12-09T08:00:00Z") => new()
    {
        ["id"] = id, ["user"] = new JsonObject { ["login"] = login }, ["state"] = state, ["body"] = body, ["submitted_at"] = at
    };

    public static JsonObject InlineComment(long id, string login, string body, string path, int? line, int? position, string at = "2026-12-09T08:30:00Z", long? replyTo = null) => new()
    {
        ["id"] = id, ["user"] = new JsonObject { ["login"] = login }, ["body"] = body, ["path"] = path, ["line"] = line, ["original_line"] = 4,
        ["position"] = position, ["side"] = "RIGHT", ["created_at"] = at, ["in_reply_to_id"] = replyTo
    };

    public static JsonObject General(long id, string login, string body, string at = "2026-12-09T08:45:00Z") => new()
    {
        ["id"] = id, ["user"] = new JsonObject { ["login"] = login }, ["body"] = body, ["created_at"] = at
    };

    /// <summary>Um pull request completo e simples: dois commits, dois arquivos com diff, checks, revisões e comentários.</summary>
    public FakePullRequestApi Populated()
    {
        Commits.Add(Commit("a1b2c3d4e5f60718293a4b5c6d7e8f9012345678", "Corrige o frete por região\n\nO cálculo ignorava o CEP de origem."));
        Commits.Add(Commit("b2c3d4e5f60718293a4b5c6d7e8f901234567890", "Testes do frete", date: "2026-12-08T11:00:00Z"));
        Files.Add(ChangedFile("src/Frete.cs", "modified", 10, 3, "@@ -1,3 +1,10 @@\n class Frete\n-    int Calcular() => 1;\n+    int Calcular() => 2;"));
        Files.Add(ChangedFile("docs/logo.png", "added", 0, 0, null));
        Files.Add(ChangedFile("src/Novo.cs", "renamed", 2, 0, "@@ -0,0 +1,2 @@\n+a\n+b", previous: "src/Antigo.cs"));
        CheckRuns.Add(Run("build", "completed", "success"));
        CheckRuns.Add(Run("testes", "completed", "failure"));
        CheckRuns.Add(Run("lint", "in_progress", null));
        Statuses.Add(new JsonObject { ["context"] = "ci/legado", ["state"] = "success", ["target_url"] = "https://ci.example.test/1" });
        Reviews.Add(Review(1, "bruno", "COMMENTED", "Olhei por cima, ajuste o teste."));
        Reviews.Add(Review(2, "carla", "APPROVED", null, "2026-12-09T09:10:00Z"));
        Reviews.Add(Review(3, "dani", "PENDING", "rascunho que ninguém vê"));
        Inline.Add(InlineComment(10, "bruno", "Esse retorno fixo parece suspeito.", "src/Frete.cs", 5, position: 6));
        Inline.Add(InlineComment(11, "ana", "Era só para o teste, troco.", "src/Frete.cs", 5, position: 6, "2026-12-09T08:40:00Z", replyTo: 10));
        Inline.Add(InlineComment(12, "bruno", "Este trecho saiu do diff.", "src/Antigo.cs", null, position: null, "2026-12-09T08:20:00Z"));
        Conversation.Add(General(20, "carla", "Pode seguir quando os checks passarem."));
        return this;
    }
}
