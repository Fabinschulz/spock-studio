using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Context;

public static class SearchEvalDatasetStates
{
    public const string Missing = "missing";
    public const string Invalid = "invalid";
    public const string Valid = "valid";
}

/// <summary>Uma pergunta do gabarito: o que se pergunta e os arquivos que precisam (e os que não podem) aparecer.</summary>
public sealed record SearchEvalCase(string Id, string Type, string Question, IReadOnlyList<string> Expect, IReadOnlyList<string> Reject);

/// <param name="Path">Onde o gabarito mora no projeto, exista ou não.</param>
/// <param name="State">Um dos <see cref="SearchEvalDatasetStates"/>.</param>
/// <param name="Hash">O SHA-256 dos bytes do arquivo: duas medições só se comparam com o mesmo. Nulo sem arquivo.</param>
/// <param name="Cases">As perguntas, só quando o arquivo passou em tudo.</param>
/// <param name="Problems">O que impede a medição, até <see cref="SearchEvalDatasetReader.MaxProblems"/> itens.</param>
/// <param name="ProblemsTotal">Quantos problemas há ao todo.</param>
public sealed record SearchEvalDataset(string Path, string State, string? Hash, string? ProjectName, IReadOnlyList<SearchEvalCase> Cases,
    IReadOnlyList<string> Problems, int ProblemsTotal);

/// <summary>
/// Lê e confere o gabarito da busca que o time mantém no repositório do projeto (formato <c>rag.ide-questions.external.v1</c>). As regras são as de
/// <c>intelligence/evaluations/ide_questions_external.py</c>, com uma diferença: lá o arquivo esperado precisa ser conhecido pelo git, aqui precisa
/// existir no disco, que é o que o índice do produto lê. O Spock só lê o gabarito: nada aqui grava no projeto.
/// </summary>
public static partial class SearchEvalDatasetReader
{
    public const string Schema = "rag.ide-questions.external.v1";
    public const int MaxBytes = 1024 * 1024;
    public const int MaxQuestions = 200;

    // O teto da consulta no índice: uma pergunta maior seria recusada pela busca.
    public const int MaxQuestion = SearchExecutionRecorder.MaxQuery;
    public const int MaxProblems = 50;

    public static readonly IReadOnlyList<string> Types = ["structure", "impact", "history", "decision", "convention"];

    // Versão e biblioteca são documentos que o motor monta: um gabarito de projeto só aponta arquivos.
    private static readonly string[] NotApplicable = ["release", "library"];
    private static readonly string[] TopLevel = ["schema", "description", "project", "cases"];
    private static readonly string[] CaseFields = ["expect", "focus", "id", "note", "question", "reject", "type"];

    public static string PathIn(IProjectFiles files) => HarnessNaming.Detect(files.FileExists, files.DirectoryExists).SearchEvals;

    public static SearchEvalDataset Read(IProjectFiles files)
    {
        var path = PathIn(files);
        if (files.ReadBytes(path) is not { } bytes) return new SearchEvalDataset(path, SearchEvalDatasetStates.Missing, null, null, [], [], 0);
        var hash = Hashing.Sha256(bytes);
        if (bytes.Length > MaxBytes) return Invalid(path, hash, null, [$"o arquivo passa de {MaxBytes / 1024} KiB"]);

        JsonNode? document;
        try
        {
            ReadOnlySpan<byte> content = bytes;
            if (content.StartsWith(Encoding.UTF8.Preamble)) content = content[Encoding.UTF8.Preamble.Length..];
            document = JsonNode.Parse(content);
        }
        catch (JsonException)
        {
            return Invalid(path, hash, null, ["o arquivo não é um JSON válido em UTF-8"]);
        }

        try
        {
            var cases = new List<SearchEvalCase>();
            var problems = Problems(document, files, cases);
            var name = (document as JsonObject)?["project"] is JsonObject project ? Text(project["name"])?.Trim() : null;
            return problems.Count > 0
                ? Invalid(path, hash, name, problems)
                : new SearchEvalDataset(path, SearchEvalDatasetStates.Valid, hash, name, cases, [], 0);
        }
        catch (ArgumentException)
        {
            // O JSON repete um campo no mesmo objeto: a leitura só descobre ao abrir o objeto.
            return Invalid(path, hash, null, ["o arquivo repete um campo no mesmo objeto"]);
        }
    }

    private static SearchEvalDataset Invalid(string path, string hash, string? name, IReadOnlyList<string> problems) =>
        new(path, SearchEvalDatasetStates.Invalid, hash, name, [], [.. problems.Take(MaxProblems)], problems.Count);

    private static List<string> Problems(JsonNode? document, IProjectFiles files, List<SearchEvalCase> valid)
    {
        if (document is not JsonObject root) return ["o arquivo precisa ser um objeto JSON com schema, project e cases"];
        var found = new List<string>();
        if (Text(root["schema"]) != Schema) found.Add($"schema deve ser '{Schema}'");
        found.AddRange(Unknown(root, TopLevel).Select(key => $"campo desconhecido no topo: {key}"));
        found.AddRange(ProjectProblems(root["project"]));
        if (root["cases"] is not JsonArray { Count: > 0 } cases)
        {
            found.Add("cases precisa ser uma lista com ao menos uma pergunta");
            return found;
        }
        if (cases.Count > MaxQuestions) found.Add($"o gabarito tem {cases.Count} perguntas; a medição aceita até {MaxQuestions}");

        var items = cases.Select(item => item as JsonObject).ToList();
        var ids = items.Select(item => Text(item?["id"])).OfType<string>().ToList();
        found.AddRange(ids.GroupBy(id => id, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).Order(StringComparer.Ordinal)
            .Select(id => $"id repetido: {id}"));
        var questions = items.Select(item => Normalized(Text(item?["question"]))).ToList();
        var known = Known(files, items);

        for (var at = 0; at < items.Count; at++)
        {
            var before = found.Count;
            var item = items[at];
            if (item is null)
            {
                found.Add($"pergunta #{at + 1}: precisa ser um objeto");
                continue;
            }
            var label = Label(item, at + 1);
            found.AddRange(CaseProblems(item, label, known, files));
            if (questions[at].Length > 0 && questions.Count(question => question == questions[at]) > 1) found.Add($"{label}: pergunta repetida");
            if (found.Count == before)
                valid.Add(new SearchEvalCase(Text(item["id"])!, Text(item["type"])!, Text(item["question"])!.Trim(), Refs(item["expect"]), Refs(item["reject"])));
        }
        return found;
    }

    private static IEnumerable<string> ProjectProblems(JsonNode? node)
    {
        if (node is not JsonObject project) return ["project precisa ser um objeto com name e, se quiser, stacks"];
        var found = Unknown(project, ["name", "stacks"]).Select(key => $"campo desconhecido em project: {key}").ToList();
        if (string.IsNullOrWhiteSpace(Text(project["name"]))) found.Add("project.name vazio");
        if (project["stacks"] is { } stacks && (stacks is not JsonArray list || list.Any(item => Text(item) is not { } id || !StackPattern().IsMatch(id))))
            found.Add("project.stacks precisa ser uma lista de ids em minúsculas (por exemplo dotnet, react), ou ficar de fora");
        return found;
    }

    private static List<string> CaseProblems(JsonObject item, string label, IReadOnlyDictionary<string, KnowledgeSources.Exclusion> known, IProjectFiles files)
    {
        var found = Unknown(item, CaseFields).Select(key => $"{label}: campo desconhecido '{key}' (campos: {string.Join(", ", CaseFields)})").ToList();
        if (Text(item["id"]) is not { } id || !IdPattern().IsMatch(id)) found.Add($"{label}: id precisa ter 2 a 64 caracteres entre letras minúsculas, dígitos e hífen");
        var kind = Text(item["type"]);
        if (kind is not null && NotApplicable.Contains(kind))
            found.Add($"{label}: o tipo '{kind}' depende de documentos que o motor monta; use um de {string.Join(", ", Types)}");
        else if (kind is null || !Types.Contains(kind))
            found.Add($"{label}: tipo desconhecido; use um de {string.Join(", ", Types)}");

        var question = Text(item["question"]);
        if (string.IsNullOrWhiteSpace(question)) found.Add($"{label}: pergunta vazia");
        else if (!question.Any(char.IsLetter)) found.Add($"{label}: a pergunta não tem texto");
        else if (question.Trim().Length > MaxQuestion) found.Add($"{label}: a pergunta passa de {MaxQuestion} caracteres, o teto da busca");

        var expect = item["expect"] as JsonArray;
        if (expect is not { Count: > 0 }) found.Add($"{label}: expect precisa ser uma lista com ao menos um arquivo");
        var reject = item["reject"] as JsonArray;
        if (item["reject"] is not null && reject is null) found.Add($"{label}: reject precisa ser uma lista (pode ficar de fora)");
        foreach (var (field, refs) in new[] { ("expect", expect), ("reject", reject) })
            foreach (var reference in refs ?? [])
                found.AddRange(RefProblems(label, field, reference, known, files));

        var expected = Refs(expect);
        if (expected.Intersect(Refs(reject), StringComparer.Ordinal).Any()) found.Add($"{label}: o mesmo arquivo é esperado e recusado");
        if (expected.Distinct(StringComparer.Ordinal).Count() != expected.Count) found.Add($"{label}: expect repete um arquivo");
        if (item["focus"] is { } focus) found.AddRange(RefProblems(label, "focus", focus, known, files));
        if (item["note"] is { } note && Text(note) is null) found.Add($"{label}: note precisa ser texto");
        return found;
    }

    private static IEnumerable<string> RefProblems(string label, string field, JsonNode? node, IReadOnlyDictionary<string, KnowledgeSources.Exclusion> known,
        IProjectFiles files)
    {
        if (Text(node) is not { } reference || string.IsNullOrWhiteSpace(reference)) return [$"{label}: {field} tem um item que não é texto"];
        if (reference.StartsWith('@')) return [$"{label}: {field} '{reference}' é um documento do motor; o gabarito só aponta arquivos do projeto"];
        if (!Relative(reference)) return [$"{label}: {field} '{reference}' precisa ser caminho relativo à raiz do projeto, com barra normal"];
        var reason = known.GetValueOrDefault(reference, KnowledgeSources.Exclusion.Empty);
        if (reason == KnowledgeSources.Exclusion.None) return [];
        return files.FileExists(reference)
            ? [$"{label}: {field} existe mas o índice não o lê ({Why(reason)}): {reference}"]
            : [$"{label}: {field} inexistente no projeto: {reference}"];
    }

    // Uma leitura das regras para todos os caminhos do gabarito, em vez de uma por arquivo.
    private static Dictionary<string, KnowledgeSources.Exclusion> Known(IProjectFiles files, IEnumerable<JsonObject?> items)
    {
        var paths = items.OfType<JsonObject>()
            .SelectMany(item => Refs(item["expect"]).Concat(Refs(item["reject"])).Concat(Text(item["focus"]) is { } focus ? [focus] : []))
            .Where(path => !path.StartsWith('@') && Relative(path));
        return KnowledgeSources.EvaluatePaths(files, paths).ToDictionary(item => item.Path, item => item.Reason, StringComparer.Ordinal);
    }

    private static string Why(KnowledgeSources.Exclusion reason) => reason switch
    {
        KnowledgeSources.Exclusion.Blocked => "extensão, nome ou pasta bloqueada",
        KnowledgeSources.Exclusion.Gitignored => "está no .gitignore",
        KnowledgeSources.Exclusion.Excluded => "excluído nas regras de conhecimento",
        KnowledgeSources.Exclusion.NotIncluded => "fora do que as regras de conhecimento incluem",
        KnowledgeSources.Exclusion.Secret => "tem algo com cara de segredo",
        _ => "vazio ou binário"
    };

    private static bool Relative(string path) => !path.Contains('\\') && !path.StartsWith('/') && !path.Split('/').Contains("..");

    private static List<string> Refs(JsonNode? node) => node is JsonArray list ? [.. list.Select(Text).OfType<string>()] : [];

    private static IEnumerable<string> Unknown(JsonObject node, string[] fields) =>
        node.Select(pair => pair.Key).Where(key => !fields.Contains(key, StringComparer.Ordinal)).Order(StringComparer.Ordinal);

    private static string Label(JsonObject item, int position) => Text(item["id"]) is { Length: > 0 } id ? id : $"pergunta #{position}";

    private static string Normalized(string? question) =>
        question is null ? "" : string.Join(' ', question.ToLowerInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,63}$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[a-z0-9-]{1,40}$")]
    private static partial Regex StackPattern();
}
