using System.Text.Json;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure;

// Um arquivo por declaração, numa pasta por par, na raiz dos dados: gravar uma declaração nova nunca reescreve uma anterior. Os identificadores
// viram nome de pasta e de arquivo, então só passam os que têm a forma gerada pelo motor. Um arquivo ilegível fica de fora da lista.
public sealed class FileParityDeclarationStore(string dataRoot) : IParityDeclarationStore
{
    public const string AlreadyRecorded = "PARITY_DECLARATION_ALREADY_RECORDED";

    private readonly object _gate = new();

    public IReadOnlyList<ParityDeclaration> List(string pairId)
    {
        var dir = DirectoryOf(pairId);
        lock (_gate)
        {
            if (!Directory.Exists(dir)) return [];
            return
            [
                .. Directory.EnumerateFiles(dir, ParityDeclaration.IdPrefix + "*.json").Select(Read).OfType<ParityDeclaration>()
                    .Where(item => item.PairId == pairId && Ids.Is(item.Id, ParityDeclaration.IdPrefix))
                    .OrderBy(item => item.Sequence).ThenBy(item => item.DeclaredAt).ThenBy(item => item.Id, StringComparer.Ordinal)
            ];
        }
    }

    public void Add(ParityDeclaration declaration)
    {
        var path = PathOf(declaration.PairId, declaration.Id);
        lock (_gate)
        {
            // Uma declaração não se regrava: o id é novo a cada registro, e um id que já está no disco é tentativa de trocar o que a pessoa declarou.
            if (File.Exists(path)) throw new EngineException(AlreadyRecorded, "Esta declaração já está registrada e não pode ser regravada.");
            AtomicFile.Write(path, JsonSerializer.Serialize(declaration, IntegrationJson.Options));
        }
    }

    public void RemoveAll(string pairId)
    {
        var dir = DirectoryOf(pairId);
        lock (_gate)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    private static ParityDeclaration? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<ParityDeclaration>(File.ReadAllText(path), IntegrationJson.Options);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return null;
        }
    }

    private string DirectoryOf(string pairId) =>
        Ids.Is(pairId, ModernizationPair.IdPrefix)
            ? Path.Combine(dataRoot, "parity-declarations", pairId)
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");

    private string PathOf(string pairId, string declarationId) =>
        Ids.Is(declarationId, ParityDeclaration.IdPrefix)
            ? Path.Combine(DirectoryOf(pairId), declarationId + ".json")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");
}
