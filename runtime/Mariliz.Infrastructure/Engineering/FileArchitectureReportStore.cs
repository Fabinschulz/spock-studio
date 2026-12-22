using System.Globalization;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Analysis;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure.Engineering;

// Um arquivo por revisão do grafo em <raiz>/projects/<id>/architecture/report-<revisão>.json, fora do index.sqlite: o relatório é derivado e some sem prejuízo. A gravação é atômica,
// guarda só as últimas revisões (a antiga nunca é pedida de novo: o índice só avança) e recusa o relatório que passa do teto de bytes.
public sealed class FileArchitectureReportStore(string indexRoot) : IArchitectureReportStore
{
    /// <summary>Quantas revisões ficam no disco por projeto.</summary>
    public const int RetainedRevisions = 3;
    /// <summary>O teto de um arquivo: um relatório maior é um achado de que a análise está listando demais, não algo a guardar.</summary>
    public const int MaxReportBytes = 4 * 1024 * 1024;

    private const string Prefix = "report-";
    private const string Extension = ".json";
    private readonly object _gate = new();

    public StoredArchitectureReport? Read(string projectId, int graphRevision)
    {
        var path = PathOf(projectId, graphRevision);
        lock (_gate)
        {
            if (!File.Exists(path)) return null;
            try
            {
                var stored = JsonSerializer.Deserialize<StoredArchitectureReport>(File.ReadAllText(path), IntegrationJson.Options);
                // Outra versão do formato é ignorada sem mexer no arquivo: a próxima gravação da revisão o troca.
                return stored is { Report: not null, Fingerprint.Length: > 0 } && stored.Version == ArchitectureReportFormat.Version ? stored : null;
            }
            catch (JsonException)
            {
                AtomicFile.Quarantine(path);
                return null;
            }
        }
    }

    public void Write(string projectId, StoredArchitectureReport stored)
    {
        var path = PathOf(projectId, stored.GraphRevision);
        var bytes = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(stored, IntegrationJson.Options));
        if (bytes.Length > MaxReportBytes)
            throw new InvalidOperationException($"O relatório tem {bytes.Length} bytes e o teto é {MaxReportBytes}.");
        lock (_gate)
        {
            AtomicFile.Write(path, bytes);
            Prune(Path.GetDirectoryName(path)!, stored.GraphRevision);
        }
    }

    private static void Prune(string folder, int keep)
    {
        var revisions = Directory.EnumerateFiles(folder, $"{Prefix}*{Extension}")
            .Select(file => (File: file, Revision: RevisionOf(file)))
            .Where(item => item.Revision is not null)
            .OrderByDescending(item => item.Revision)
            .ToList();
        foreach (var old in revisions.Where(item => item.Revision != keep).Skip(RetainedRevisions - 1))
            File.Delete(old.File);
    }

    private static int? RevisionOf(string file) =>
        int.TryParse(Path.GetFileNameWithoutExtension(file)[Prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var revision) ? revision : null;

    private string PathOf(string projectId, int revision) =>
        Ids.IsProjectId(projectId) && revision >= 0
            ? Path.Combine(indexRoot, "projects", projectId, "architecture", $"{Prefix}{revision.ToString(CultureInfo.InvariantCulture)}{Extension}")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");
}
