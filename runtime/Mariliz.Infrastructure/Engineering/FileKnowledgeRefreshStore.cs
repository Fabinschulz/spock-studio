using System.Text.Json;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Engineering;

// O registro fica ao lado do índice (<raiz>/projects/<id>/knowledge/), que é onde o Python grava o index.sqlite. Sem o arquivo do
// índice o registro não vale: alguém apagou o índice, e dizer "nada mudou" deixaria o projeto sem busca.
public sealed class FileKnowledgeRefreshStore(string indexRoot) : IKnowledgeRefreshStore, IKnowledgeScanStore
{
    private readonly object _gate = new();

    public KnowledgeRefreshState? Read(string projectId)
    {
        var folder = FolderFor(projectId);
        lock (_gate)
        {
            if (!File.Exists(Path.Combine(folder, "index.sqlite"))) return null;
            try
            {
                return AtomicFile.ReadJson<KnowledgeRefreshState>(Path.Combine(folder, "refresh.json"), IntegrationJson.Options,
                    state => state.Digest is { Length: > 0 } && state.Last is not null);
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    public void Write(string projectId, KnowledgeRefreshState state)
    {
        var folder = FolderFor(projectId);
        lock (_gate)
        {
            Directory.CreateDirectory(folder);
            AtomicFile.Write(Path.Combine(folder, "refresh.json"), JsonSerializer.Serialize(state, IntegrationJson.Options));
        }
    }

    // Em arquivo próprio: o que a varredura viu cresce com o projeto, e o refresh.json é lido a cada resumo do projeto.
    public KnowledgeScan? ReadScan(string projectId)
    {
        var folder = FolderFor(projectId);
        lock (_gate)
        {
            if (!File.Exists(Path.Combine(folder, "index.sqlite"))) return null;
            try
            {
                return AtomicFile.ReadJson<KnowledgeScan>(Path.Combine(folder, "scan.json"), IntegrationJson.Options,
                    scan => scan is { Rules.Length: > 0, Digest.Length: > 0, Dirty: not null, Sources: not null, Withheld: not null });
            }
            catch (IOException)
            {
                return null;
            }
        }
    }

    public void WriteScan(string projectId, KnowledgeScan scan)
    {
        var folder = FolderFor(projectId);
        lock (_gate)
        {
            Directory.CreateDirectory(folder);
            AtomicFile.Write(Path.Combine(folder, "scan.json"), JsonSerializer.Serialize(scan, IntegrationJson.Options));
        }
    }

    private string FolderFor(string projectId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(indexRoot, "projects", projectId, "knowledge")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");
}
