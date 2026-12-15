using System.Text.Json.Nodes;
using Mariliz.Application.Persistence;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

// Fora do repositório do projeto.
public sealed class FileEvalRecords(string dataRoot) : IEvalRecords
{
    public void Save(string projectId, string executionId, JsonObject record)
    {
        var dir = Path.Combine(dataRoot, "projects", Safe(projectId), "evals");
        var path = Path.Combine(dir, Safe(executionId) + ".json");
        AtomicFile.Write(path, record.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    private static string Safe(string id) =>
        id.Length > 0 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? id : throw new ArgumentException("Identificador inválido.");
}
