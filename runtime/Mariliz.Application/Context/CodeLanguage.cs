using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Context;

/// <summary>
/// O idioma em que o código do projeto está escrito (identificadores, nomes de arquivo e títulos de documento), como o índice o estimou:
/// <c>en</c> ou <c>pt</c>. Nulo é "não sei": poucas palavras para dizer, ou os dois idiomas sem um dominante.
/// </summary>
public static class CodeLanguages
{
    public const string English = "en";
    public const string Portuguese = "pt";

    public static string? Parse(string? value) => value is English or Portuguese ? value : null;

    private static string Name(string code) => code == English ? "inglês" : "português";

    /// <summary>
    /// A linha que o resumo do projeto traz. Só o inglês: o português é o idioma de quem pergunta no Spock, e dizê-lo em todo projeto seria ruído.
    /// </summary>
    public static string? BriefingLine(string? code) =>
        code == English ? "O código deste projeto está em inglês (identificadores e nomes de arquivo): pergunte em inglês, com os termos dos arquivos." : null;

    /// <summary>O aviso de uma busca cuja pergunta está no outro idioma. A busca roda do mesmo jeito: o aviso só diz como perguntar melhor.</summary>
    public static string? MismatchNote(SearchLanguage? language) =>
        language is { Mismatch: true, Code: { } code } ? Mismatch(code) : null;

    private static string Mismatch(string code) =>
        $"A pergunta parece estar em {Name(code == English ? Portuguese : English)}, e o código deste projeto está em {Name(code)}: " +
        $"pergunte em {Name(code)}, com os termos dos arquivos, que a busca casa palavras e não traduz.";
}

/// <summary>O que a busca diz do idioma: o do código, o da pergunta (quando ficou claro) e se eles diferem.</summary>
public sealed record SearchLanguage(string? Code, string? Query, bool Mismatch)
{
    public static SearchLanguage? From(JsonNode? node) =>
        node is JsonObject item
            ? new SearchLanguage(CodeLanguages.Parse(item.Text("code")), CodeLanguages.Parse(item.Text("query")),
                item["mismatch"] is JsonValue flag && flag.TryGetValue<bool>(out var mismatch) && mismatch)
            : null;
}

/// <summary>
/// A estimativa do idioma do código que o índice guarda, para quem não faz uma busca (o resumo do projeto). Só lê o índice, não liga modelo
/// nem rede, e sem índice, sem runtime ou com ele fora do ar a resposta é nula: quem pergunta segue sem ela.
/// </summary>
public sealed class ProjectCodeLanguage(IKnowledgeSearchRuntime runtime, string indexRoot)
{
    private const string SearchSchema = "ai.knowledge.search.v1";
    private const string SearchAck = "ai.knowledge.search.ack.v1";

    public async Task<string?> ReadAsync(string projectId, CancellationToken ct)
    {
        try
        {
            var reply = await runtime.SearchKnowledgeAsync(new JsonObject
            {
                ["schema"] = SearchSchema, ["projectId"] = projectId, ["query"] = "idioma", ["knowledgeRoot"] = indexRoot, ["limit"] = 1,
                ["graph"] = new JsonObject { ["op"] = "language" }
            }, ct);
            return reply.Text("schema") == SearchAck && reply["indexed"]?.GetValue<bool>() is true && reply["graph"] is JsonObject answer
                ? CodeLanguages.Parse(answer.Text("language"))
                : null;
        }
        catch (Exception ex) when (ex is EngineException or HttpRequestException or IOException or InvalidOperationException)
        {
            return null;
        }
    }
}
