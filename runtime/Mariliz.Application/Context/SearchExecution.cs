using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Context;

/// <summary>Quem pediu a busca. Fica no registro para a contagem por origem.</summary>
public static class SearchOrigins
{
    /// <summary>A ferramenta search_project do servidor MCP.</summary>
    public const string IdeSearch = "ide.search";

    /// <summary>O resumo do pedido montado para a IDE (a ferramenta MCP ou o hook por prompt).</summary>
    public const string IdePromptBrief = "ide.promptBrief";

    /// <summary>O resumo do pedido montado para a pessoa, no aplicativo.</summary>
    public const string AppPromptBrief = "app.promptBrief";

    /// <summary>A busca por conteúdo da tela Conhecimento.</summary>
    public const string AppSearch = "app.search";

    /// <summary>A leitura de trechos que o modelo pede num turno de conversa da Home.</summary>
    public const string AppConversation = "app.conversation";

    /// <summary>A evidência por foco de um pacote do Context Engine.</summary>
    public const string ContextFocus = "context.focus";

    /// <summary>Quem chamou não disse. Fica no registro assim, para a falta aparecer.</summary>
    public const string Unspecified = "unspecified";
}

/// <param name="Source">Um dos <see cref="SearchOrigins"/>.</param>
/// <param name="Client">O nome que a IDE disse ter na conversa MCP (não conferido).</param>
public sealed record SearchOrigin(string Source, string? Client = null)
{
    public static readonly SearchOrigin Unspecified = new(SearchOrigins.Unspecified);
}

public static class SearchOutcomes
{
    public const string Delivered = "delivered";

    /// <summary>O índice existe e nada casou.</summary>
    public const string Empty = "empty";

    /// <summary>Casou, e nenhum trecho passou na conferência contra as regras de agora.</summary>
    public const string Withheld = "withheld";

    public const string NotIndexed = "notIndexed";

    public const string Failed = "failed";

    // Os desfechos em que houve busca num índice: é o denominador da fração sem resultado e a amostra dos tempos.
    public static bool Searched(string outcome) => outcome is Delivered or Empty or Withheld;
}

/// <summary>Um trecho que o índice devolveu, e o que a conferência fez dele.</summary>
/// <param name="Position">A posição no que o índice devolveu, a partir de 1: a mesma de <c>trace.results</c>.</param>
/// <param name="Path">Nulo quando o trecho foi retido: o registro não guarda de onde veio o que não foi entregue.</param>
/// <param name="Stale">O arquivo mudou depois da indexação.</param>
/// <param name="StaleVia">De quantos arquivos que mudaram este depende.</param>
public sealed record SearchExecutionResult(int Position, IndexedHitKind Kind, bool Delivered, string? Path, int? StartLine, string? Heading, bool Stale, int StaleVia);

/// <param name="RuntimeMs">A ida e a volta ao índice (o Python).</param>
/// <param name="VerificationMs">A conferência de cada trecho contra as regras de agora e contra o que mudou no disco.</param>
public sealed record SearchExecutionStages(double RuntimeMs, double VerificationMs);

/// <summary>
/// Uma busca por texto que passou pelo motor: o que foi pedido, como o índice a resolveu e o que chegou a quem pediu. Não guarda o corpo de nenhum
/// trecho. Fica na pasta de dados, nunca no repositório: a consulta e os caminhos são do projeto.
/// </summary>
/// <param name="Query">A consulta, cortada e já sem segredo. Nula quando o projeto desligou a guarda do texto.</param>
/// <param name="QueryRedacted">A consulta tinha algo com cara de segredo: o texto foi trocado e os termos não foram guardados.</param>
/// <param name="QueryHash">Os 16 primeiros hex do SHA-256 da consulta: reconhece a mesma consulta repetida, sem o texto.</param>
/// <param name="TermCount">Quantos termos sobraram da normalização; nulo sem rastro.</param>
/// <param name="IndexGeneration">A geração do índice na busca; nula sem índice.</param>
/// <param name="Outcome">Um dos <see cref="SearchOutcomes"/>.</param>
/// <param name="Error">O código do erro quando a busca falhou.</param>
/// <param name="Retrieved">Quantos trechos o índice devolveu, antes da conferência.</param>
/// <param name="Trace">O rastro que o índice devolveu, já sem o que não pode ser guardado. Nulo se não veio ou não tinha o formato esperado.</param>
public sealed record SearchExecutionRecord(
    string Id,
    DateTimeOffset ExecutedAt,
    string ProjectId,
    string Origin,
    string? Client,
    string? Query,
    bool QueryRedacted,
    string QueryHash,
    int QueryLength,
    int? TermCount,
    int Limit,
    IReadOnlyList<string> Stacks,
    string? IndexGeneration,
    string Outcome,
    string? Error,
    double DurationMs,
    SearchExecutionStages? Stages,
    int Retrieved,
    int Delivered,
    int Withheld,
    IReadOnlyList<SearchExecutionResult> Results,
    JsonObject? Trace);

/// <param name="KeepQueryText">Guardar o texto da consulta e os termos dela. Desligado, ficam só o hash, o tamanho e as contagens.</param>
public sealed record SearchExecutionPreferences(bool KeepQueryText = true);

public static partial class SearchExecutionIds
{
    public const string Prefix = "srch-";

    // O instante vem primeiro: a ordem dos nomes é a ordem das buscas, e a poda escolhe as mais antigas sem abrir arquivo.
    public static string New(DateTimeOffset at) =>
        $"{Prefix}{at.UtcDateTime.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..8]}";

    // O id vira nome de arquivo: só o formato exato passa.
    public static bool IsValid(string? value) => value is not null && IdPattern().IsMatch(value);

    [GeneratedRegex(@"^srch-\d{8}T\d{9}Z-[0-9a-f]{8}$")]
    private static partial Regex IdPattern();
}

public interface ISearchExecutionStore
{
    void Append(SearchExecutionRecord record);

    // Da mais nova para a mais antiga.
    IReadOnlyList<SearchExecutionRecord> List(string projectId, int? limit = null);

    SearchExecutionRecord? Find(string projectId, string executionId);

    // Da mais nova para a mais antiga, sem abrir arquivo: é o que decide se vale podar e o que sai.
    IReadOnlyList<string> ListIds(string projectId);

    IReadOnlyList<string> Projects();

    // Falso quando não havia o que apagar.
    bool Delete(string projectId, string executionId);

    SearchExecutionPreferences ReadPreferences(string projectId);

    void WritePreferences(string projectId, SearchExecutionPreferences preferences);
}

/// <summary>Quantas buscas ficam por projeto, no mesmo desenho da retenção das entregas de contexto.</summary>
public static class SearchExecutionRetention
{
    public const int Keep = 300;

    // Poda em lote: listar a pasta é barato, e apagar um arquivo a cada busca não é.
    public const int Slack = 30;

    public static void PruneIfNeeded(ISearchExecutionStore store, string projectId)
    {
        try
        {
            var ids = store.ListIds(projectId);
            if (ids.Count <= Keep + Slack) return;
            foreach (var id in ids.Skip(Keep)) store.Delete(projectId, id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Arquivo travado agora: a poda é um favor e a busca já respondeu. A próxima tentativa recolhe o que sobrou.
        }
    }

    // Ao subir o motor: todos os projetos, até o limite exato. Devolve quantos registros saíram.
    public static int Apply(ISearchExecutionStore store)
    {
        var removed = 0;
        try
        {
            foreach (var projectId in store.Projects())
                foreach (var id in store.ListIds(projectId).Skip(Keep))
                    if (store.Delete(projectId, id)) removed++;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Idem: fica para a próxima subida.
        }
        return removed;
    }
}
