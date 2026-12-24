namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// O que a pessoa pode declarar. <see cref="Confirm"/> e <see cref="Refuse"/> são sobre um par de capacidades (uma do legado e uma do moderno);
/// <see cref="Replaced"/> e <see cref="NotApplicable"/> são sobre a capacidade do legado e exigem o motivo.
/// </summary>
public static class ParityVerdicts
{
    public const string Confirm = "confirm";
    public const string Refuse = "refuse";
    public const string Replaced = "replaced";
    public const string NotApplicable = "not_applicable";

    internal static readonly string[] All = [Confirm, Refuse, Replaced, NotApplicable];
    internal static readonly string[] AboutPair = [Confirm, Refuse];
}

/// <summary>
/// Uma declaração da pessoa sobre a paridade de um par. Não se altera nem se apaga: declarar de novo o mesmo assunto grava outra, que aponta para
/// a anterior em <paramref name="Supersedes"/>. O assunto são os ids das capacidades, não o id da correspondência: a declaração não depende de o
/// casamento continuar propondo o par, e sobrevive ao espaço de comparação ser refeito.
/// </summary>
/// <param name="Sequence">A ordem de gravação dentro do par, a partir de 1.</param>
/// <param name="ModernCapabilityId">Nulo quando a declaração é sobre a capacidade do legado.</param>
/// <param name="Author">Quem declarou. Só a pessoa declara: o valor é sempre o papel dela, porque o produto não tem usuário nomeado.</param>
public sealed record ParityDeclaration(string Id, string PairId, int Sequence, string Verdict, string LegacyCapabilityId, string? ModernCapabilityId, string? Reason,
    string Author, DateTimeOffset DeclaredAt, string? Supersedes)
{
    public const string IdPrefix = "pdc-";

    public bool SameSubject(string legacyCapabilityId, string? modernCapabilityId) =>
        LegacyCapabilityId == legacyCapabilityId && ModernCapabilityId == modernCapabilityId;
}

/// <param name="SupersededBy">A declaração mais nova do mesmo assunto; nulo na que vale hoje.</param>
public sealed record ParityDeclarationView(string Id, int Sequence, string Verdict, string LegacyCapabilityId, string? ModernCapabilityId, string? Reason, string Author,
    DateTimeOffset DeclaredAt, string? Supersedes, string? SupersededBy)
{
    public bool InForce => SupersededBy is null;
}

public sealed record ParityDeclarationRequest(string Verdict, string LegacyCapabilityId, string? ModernCapabilityId, string? Reason);

/// <summary>Os estados de paridade do par e as declarações guardadas, da mais nova para a mais antiga.</summary>
public sealed record ParityView(ParityStateReport Parity, IReadOnlyList<ParityDeclarationView> Declarations);

/// <param name="Redacted">Verdadeiro quando o motivo trazia algo com cara de segredo e foi guardado sem ele.</param>
public sealed record ParityDeclared(ParityView View, string DeclarationId, bool Redacted);
