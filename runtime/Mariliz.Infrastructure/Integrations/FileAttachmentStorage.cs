using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure.Integrations;

// <dados do Spock>/attachments/<projeto>/<CHAVE>/: fora do repositório do usuário, uma pasta por projeto e por ticket. Os identificadores
// viram nome de pasta, então só passam os que têm a forma esperada; o nome do arquivo é conferido de novo aqui, e o destino final
// precisa ficar dentro da pasta do ticket, mesmo que quem chamou tenha deixado passar algo.
public sealed partial class FileAttachmentStorage(string dataRoot) : IAttachmentStorage
{
    public const string RegistryFileName = "registry.json";

    private sealed record RegistryFile(List<AttachmentRecord> Records);

    public string Folder(string projectId, string key) =>
        Path.Combine(dataRoot, "attachments", Checked(projectId, "p-"), KeyChecked(key));

    public string Save(string projectId, string key, string storedName, byte[] content)
    {
        var folder = Path.GetFullPath(Folder(projectId, key));
        if (!NamePattern().IsMatch(storedName) || storedName == RegistryFileName || Path.GetFileName(storedName) != storedName)
            throw new EngineException(ProtocolErrorCodes.InvalidParams, "Nome de anexo fora do formato esperado.");

        var path = Path.GetFullPath(Path.Combine(folder, storedName));
        if (!path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new EngineException(ProtocolErrorCodes.InvalidParams, "Nome de anexo fora do formato esperado.");

        AtomicFile.Write(path, content);
        return path;
    }

    public IReadOnlyList<AttachmentRecord> Read(string projectId, string key)
    {
        var folder = Path.GetFullPath(Folder(projectId, key));
        var registry = AtomicFile.ReadJson<RegistryFile>(Path.Combine(folder, RegistryFileName), IntegrationJson.Options, file => file.Records is not null);
        if (registry is null) return [];

        // O registro fica ao lado dos arquivos e pode ser editado à mão: um caminho que não está na pasta do ticket, ou um arquivo que sumiu, não conta como baixado.
        return registry.Records.Select(record =>
        {
            if (record.State != AttachmentStates.Downloaded) return record;
            var inside = record.LocalPath is not null
                && Path.GetFullPath(record.LocalPath).StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                && File.Exists(record.LocalPath);
            return inside ? record : record with { State = AttachmentStates.NotDownloaded, LocalPath = null, Sha256 = null };
        }).ToList();
    }

    public void Write(string projectId, string key, IReadOnlyList<AttachmentRecord> records) =>
        AtomicFile.Write(Path.Combine(Folder(projectId, key), RegistryFileName), JsonSerializer.Serialize(new RegistryFile([.. records]), IntegrationJson.Options));

    private static string Checked(string id, string prefix) =>
        Ids.Is(id, prefix) ? id : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");

    private static string KeyChecked(string key) =>
        key is not null && KeyPattern().IsMatch(key) ? key : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$")]
    private static partial Regex KeyPattern();

    // id__nome: letras, dígitos e os poucos sinais que o sanitizador deixa passar; sem separador de pasta e sem dois pontos.
    [GeneratedRegex(@"^[A-Za-z0-9_-]{1,40}__[^\\/:*?""<>|\x00-\x1f]{1,120}$")]
    private static partial Regex NamePattern();
}
