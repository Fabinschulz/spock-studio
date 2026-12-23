using System.Text.Json;
using Mariliz.Application.Analysis.Parity;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Infrastructure;

// Um arquivo só, na raiz dos dados e fora de "projects": o par é de dois projetos, e remover a pasta de um deles não pode levar o par junto nem deixar metade dele.
public sealed class FileModernizationPairStore(string dataRoot) : IModernizationPairStore
{
    private readonly object _gate = new();
    private string FilePath => Path.Combine(dataRoot, "modernization-pairs.json");

    public IReadOnlyList<ModernizationPair> List()
    {
        lock (_gate) return Read();
    }

    public void Save(ModernizationPair pair)
    {
        lock (_gate) Write([.. Read().Where(item => item.Id != pair.Id), pair]);
    }

    public bool Remove(string pairId)
    {
        lock (_gate)
        {
            var current = Read();
            if (current.All(item => item.Id != pairId)) return false;
            Write([.. current.Where(item => item.Id != pairId)]);
            return true;
        }
    }

    // Uma linha editada à mão com id fora do formato não vira par: ela iria ao runtime de IA como nome de pasta.
    private List<ModernizationPair> Read() =>
        [.. (AtomicFile.ReadJson<List<ModernizationPair>>(FilePath, IntegrationJson.Options) ?? [])
            .Where(pair => pair is not null && Ids.Is(pair.Id, ModernizationPair.IdPrefix) && Ids.IsProjectId(pair.LegacyProjectId) && Ids.IsProjectId(pair.ModernProjectId)
                           && pair.LegacyProjectId != pair.ModernProjectId)];

    private void Write(List<ModernizationPair> pairs) => AtomicFile.Write(FilePath, JsonSerializer.Serialize(pairs, IntegrationJson.Options));
}
