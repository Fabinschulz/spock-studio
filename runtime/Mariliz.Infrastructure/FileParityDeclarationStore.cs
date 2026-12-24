using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

public sealed class FileParityDeclarationStore(string dataRoot) : IParityDeclarationStore
{
    public const string AlreadyRecorded = "PARITY_DECLARATION_ALREADY_RECORDED";

    private readonly PairRecordFolder<ParityDeclaration> _folder = new(dataRoot, "parity-declarations", ParityDeclaration.IdPrefix, item => item.Id, item => item.PairId);

    public IReadOnlyList<ParityDeclaration> List(string pairId) =>
        [.. _folder.List(pairId).OrderBy(item => item.Sequence).ThenBy(item => item.DeclaredAt).ThenBy(item => item.Id, StringComparer.Ordinal)];

    public void Add(ParityDeclaration declaration)
    {
        // Uma declaração não se regrava: o id é novo a cada registro, e um id que já está no disco é tentativa de trocar o que a pessoa declarou.
        if (!_folder.TryAdd(declaration)) throw new EngineException(AlreadyRecorded, "Esta declaração já está registrada e não pode ser regravada.");
    }

    public void RemoveAll(string pairId) => _folder.RemoveAll(pairId);
}
