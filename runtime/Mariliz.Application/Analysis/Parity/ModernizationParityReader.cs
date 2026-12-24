namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// A paridade como uma conexão com escopo (o vínculo de uma IDE) a enxerga. Só tem a leitura: quem recebe este tipo não alcança o cálculo do
/// casamento nem a declaração, que são da pessoa.
/// </summary>
public sealed class ModernizationParityReader(ModernizationPairService pairs, ModernizationParityService parity)
{
    public IReadOnlyList<ModernizationPair> PairsOf(string projectId, Func<string, bool> inBinding) => pairs.ReadableWith(projectId, inBinding);

    /// <summary>A mesma leitura da tela, por padrão com o mesmo limite: o que passar dele vem contado no corte do relatório.</summary>
    public Task<ParityView> ReadAsync(string pairId, Func<string, bool> inBinding, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit) =>
        parity.ReadAsync(pairId, ct, limit, inBinding);
}
