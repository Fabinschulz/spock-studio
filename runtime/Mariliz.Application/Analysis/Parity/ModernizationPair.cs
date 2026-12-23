namespace Mariliz.Application.Analysis.Parity;

/// <summary>O par de modernização: um projeto legado e o projeto moderno que o substitui. Só a pessoa cria e remove.</summary>
public sealed record ModernizationPair(string Id, string LegacyProjectId, string ModernProjectId, DateTimeOffset CreatedAt)
{
    public const string IdPrefix = "pair-";

    public bool Has(string projectId) => LegacyProjectId == projectId || ModernProjectId == projectId;
}

/// <param name="Authorized">Falso quando o projeto saiu das pastas autorizadas depois que o par foi criado: o par continua listado, mas nada dele é lido.</param>
public sealed record PairProject(string ProjectId, string DisplayName, bool Authorized);

public sealed record ModernizationPairView(string Id, PairProject Legacy, PairProject Modern, DateTimeOffset CreatedAt);

/// <param name="SpaceDropped">Falso quando o espaço de comparação não pôde ser apagado (o motivo vem em <paramref name="Limitations"/>): o par sai mesmo assim.</param>
public sealed record PairRemoval(string PairId, bool SpaceDropped, IReadOnlyList<ParityLimitation> Limitations);
