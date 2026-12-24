using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

public sealed class FileParityObservationStore(string dataRoot) : IParityObservationStore
{
    public const string AlreadyRecorded = "PARITY_OBSERVATION_ALREADY_RECORDED";

    private readonly PairRecordFolder<ParityObservation> _folder = new(dataRoot, "parity-observations", ParityObservation.IdPrefix, item => item.Id, item => item.PairId);

    public IReadOnlyList<ParityObservation> List(string pairId) =>
    [
        .. _folder.List(pairId)
            .Where(item => item.Contract == ParityObservation.Version && item.Scenarios is not null && item.Legacy is not null && item.Modern is not null)
            .OrderBy(item => item.Sequence).ThenBy(item => item.RequestedAt).ThenBy(item => item.Id, StringComparer.Ordinal)
    ];

    public void Add(ParityObservation observation)
    {
        if (!_folder.TryAdd(observation)) throw new EngineException(AlreadyRecorded, "Esta observação já está registrada e não pode ser regravada.");
    }

    public void RemoveAll(string pairId) => _folder.RemoveAll(pairId);
}
