namespace Mariliz.Application.Models.Local;

// Regra pura, sem leitura de máquina: recebe a memória e decide. A memória total, e não a livre, é o que importa: a livre muda a cada
// aba aberta e faria o "recomendado" pular de um modelo para outro a cada visita.
public static class LocalFitPolicy
{
    private const long Gb = 1_000_000_000;

    // Um modelo "cabe" com a memória que ele pede; "apertado" ainda roda, mas disputa a memória com o resto do computador.
    private const double TightRatio = 0.75;

    // O sistema e o Spock também usam memória: recomendar só o que sobra com folga, metade a mais do que o modelo pede.
    private const double RecommendedHeadroom = 1.5;

    public static string Classify(LocalModelSpec spec, long totalMemoryBytes)
    {
        if (totalMemoryBytes <= 0) return LocalFits.Unknown;
        var need = spec.RamGb * Gb;
        if (totalMemoryBytes >= need) return LocalFits.Fits;
        return totalMemoryBytes >= need * TightRatio ? LocalFits.Tight : LocalFits.TooLarge;
    }

    // O maior modelo de cada categoria que cabe com folga. Sem leitura da memória, nenhum: recomendar no escuro seria chute.
    public static IReadOnlySet<string> Recommended(IReadOnlyList<LocalModelSpec> catalog, long totalMemoryBytes)
    {
        if (totalMemoryBytes <= 0) return new HashSet<string>();
        return catalog
            .Where(spec => spec.RamGb * Gb * RecommendedHeadroom <= totalMemoryBytes)
            .GroupBy(spec => spec.Category)
            .Select(group => group.OrderByDescending(spec => spec.RamGb).ThenByDescending(spec => spec.SizeBytes).First().Ref)
            .ToHashSet(StringComparer.Ordinal);
    }

    // O download e o arquivo desempacotado convivem por um instante: pede um pouco mais que o tamanho do modelo.
    public static bool HasRoomFor(LocalModelSpec spec, long freeDiskBytes) =>
        freeDiskBytes <= 0 || freeDiskBytes >= spec.SizeBytes + spec.SizeBytes / 10;
}
