using System.Text.Json.Nodes;
using static Mariliz.Application.Boot.SummaryJson;

namespace Mariliz.Application.Boot;

/// <summary>
/// Os resumos do contexto do trabalho e dos bloqueantes. Seguem a regra dos outros: contagens, estados e nomes; o trecho de documento,
/// o título de tarefa e o comentário de revisão (texto de terceiros) ficam no resultado da tela, não no registro do Boot.
/// </summary>
internal static class WorkContextSummaries
{
    private static readonly Dictionary<string, string> Categories = new()
    {
        ["confirmed_block"] = "bloqueio confirmado",
        ["pending_dependency"] = "dependência pendente",
        ["risk"] = "risco",
        ["validation_not_run"] = "validação não executada",
        ["insufficient_info"] = "informação insuficiente"
    };

    public static CapabilitySummary Context(JsonObject result)
    {
        var git = Object(result, "git");
        if (git is null)
            return new CapabilitySummary("Não consegui ler o git deste projeto.", [Text(Array(result, "gaps").FirstOrDefault(), "message") ?? "A pasta não é um repositório git."]);

        var evidence = new List<string>();
        var branch = Text(git, "branch");
        var scope = ScopeOf(result);
        var headline = branch is null ? "O repositório está num commit solto, sem branch." : $"Branch {branch}: {scope}.";
        var tree = $"{Plural(Number(git, "staged") ?? 0, "arquivo staged", "arquivos staged")}, {Number(git, "modified") ?? 0} modificados, {Number(git, "untracked") ?? 0} novos, {Number(git, "conflicted") ?? 0} em conflito.";
        evidence.Add(tree);
        if (Object(result, "pullRequest") is { } pull)
            evidence.Add($"Pull request #{Text(pull, "number")} ({Text(pull, "state")}) de {Text(pull, "headBranch")} para {Text(pull, "baseBranch")}.");
        if (Object(result, "task") is { } task)
            evidence.Add($"Tarefa {Text(task, "key")} ({Text(task, "status")}), ligada pela {(Text(task, "matchedBy") == "branch" ? "branch" : "pull request")}.");
        foreach (var gap in Array(result, "gaps").Take(3)) evidence.Add($"Não determinado: {Text(gap, "message")}");
        return new CapabilitySummary(headline, evidence);
    }

    public static CapabilitySummary Blockers(JsonObject result)
    {
        if (!HasList(result, "items")) return NoData("dos bloqueantes");
        var items = Array(result, "items");
        var counts = Object(result, "counts");
        var scope = ScopeOf(result["context"] as JsonObject ?? new JsonObject { ["scope"] = Text(result, "scope") });

        var evidence = new List<string>();
        foreach (var source in Array(result, "sources"))
        {
            var state = Text(source, "state");
            var line = $"{Text(source, "label")}: {StateLabel(state)}" + (Number(source, "found") is > 0 and var found ? $", {Plural(found, "item", "itens")}" : "");
            // O detalhe de uma fonte que não foi lida é do motor (o que falta e como resolver); o das lidas fica na tela.
            evidence.Add(state is "consulted" ? line + "." : $"{line}: {Text(source, "detail")}");
        }
        foreach (var item in items.Take(5))
        {
            var proof = Object(item, "evidence");
            var where = Text(proof, "path") is { } path ? $"{path}:{Number(proof, "line")}" : Text(proof, "label");
            var label = Categories.GetValueOrDefault(Text(item, "category") ?? "", "item");
            evidence.Add(Text(proof, "source") == "document" ? $"{Capital(label)} em {where}." : $"{Capital(label)}: {Text(item, "title")}.");
        }

        if (items.Count == 0)
            return new CapabilitySummary($"Nenhum bloqueio nem pendência encontrado {scope}, nas fontes consultadas.", evidence);

        var parts = new List<string>();
        void Add(string key, string one, string many)
        {
            if (Number(counts, key) is > 0 and var n) parts.Add(Plural(n, one, many));
        }
        Add("confirmedBlocks", "bloqueio confirmado", "bloqueios confirmados");
        Add("pendingDependencies", "dependência pendente", "dependências pendentes");
        Add("validationsNotRun", "validação não executada", "validações não executadas");
        Add("risks", "risco", "riscos");
        Add("insufficientInfo", "lacuna de informação", "lacunas de informação");
        return new CapabilitySummary($"{string.Join(", ", parts)} {scope}.", evidence);
    }

    private static string ScopeOf(JsonObject context) => Text(context, "scope") switch
    {
        "pull_request" => $"na pull request #{Text(Object(context, "pullRequest"), "number")}",
        "branch" => $"na branch {Text(Object(context, "git"), "branch")}",
        "default_branch" => "no projeto (branch principal)",
        _ => "no projeto"
    };

    private static string StateLabel(string? state) => state switch
    {
        "consulted" => "consultada",
        "not_linked" => "não vinculada",
        "not_applicable" => "não se aplica",
        _ => "indisponível"
    };

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
}
