using System.Text.Json.Nodes;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;

namespace Mariliz.Application.Workflows;

// Os quatro estados dizem só a relação entre o que o índice leu e o arquivo de agora. Não é o ContextFreshness do contexto.
internal static class EvidenceFreshnessStates
{
    public const string Current = "current";
    public const string Changed = "changed";
    public const string Missing = "missing";
    public const string Unknown = "unknown";
}

/// <summary>
/// Confere, na hora de ler o retrato, cada evidência de uma execução contra o arquivo do projeto como ele está agora. O hash da evidência é o
/// do conteúdo na indexação (o mesmo de <see cref="KnowledgeSources"/>), então "mudou" quer dizer "mudou depois de indexado", que pode ser
/// antes da execução. Na dúvida o estado é <c>unknown</c>: nunca <c>current</c>.
/// </summary>
internal static class EvidenceFreshness
{
    /// <summary>Anota <c>freshness</c> em cada evidência do resultado, que o chamador já copiou. Sem arquivos do projeto, tudo sai <c>unknown</c>.</summary>
    public static void Apply(JsonObject result, IProjectFiles? files)
    {
        if (result["evidence"] is not JsonArray evidence || evidence.Count == 0) return;
        var items = evidence.OfType<JsonObject>().ToList();
        var states = Evaluate(files, items);
        foreach (var item in items)
            item["freshness"] = HasHash(item) ? states.GetValueOrDefault(item.Text("filePath"), EvidenceFreshnessStates.Unknown) : EvidenceFreshnessStates.Unknown;
    }

    // Todos os trechos de um arquivo têm o mesmo hash: confere-se uma vez por caminho.
    private static Dictionary<string, string> Evaluate(IProjectFiles? files, List<JsonObject> items)
    {
        var states = new Dictionary<string, string>(StringComparer.Ordinal);
        var hashes = items.Where(HasHash).GroupBy(item => item.Text("filePath"), StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Text("hash")).Distinct(StringComparer.OrdinalIgnoreCase).ToList(), StringComparer.Ordinal);
        if (files is null) return states;

        var toRead = new List<string>();
        foreach (var path in hashes.Keys)
        {
            // Referência, decisão, commit e fonte externa valem pelo documento que o motor monta; a v1 não os confere.
            if (path.StartsWith('@') || KnowledgeSources.EngineDocument(path)) continue;
            try
            {
                if (!files.FileExists(path)) states[path] = EvidenceFreshnessStates.Missing;
                else toRead.Add(path);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Falhar ao olhar um arquivo nunca derruba o retrato: o estado fica desconhecido.
            }
        }
        if (toRead.Count == 0) return states;
        try
        {
            foreach (var current in KnowledgeSources.EvaluatePaths(files, toRead))
            {
                if (current.Reason != KnowledgeSources.Exclusion.None || current.Hash is null) continue;
                // Mais de um hash para o mesmo arquivo (índice trocado no meio da execução) não prova nada: fica desconhecido.
                if (hashes[current.Path] is [var only]) states[current.Path] = string.Equals(only, current.Hash, StringComparison.OrdinalIgnoreCase)
                    ? EvidenceFreshnessStates.Current : EvidenceFreshnessStates.Changed;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            foreach (var path in toRead) states.Remove(path);
        }
        return states;
    }

    private static bool HasHash(JsonObject item) => item.Text("filePath").Length > 0 && item.Text("hash").Length == 64;
}
