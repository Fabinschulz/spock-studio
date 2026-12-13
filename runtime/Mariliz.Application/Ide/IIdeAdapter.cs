namespace Mariliz.Application.Ide;

/// <param name="Capability">Um de <see cref="IdeCapabilities"/>.</param>
/// <param name="Support">Um de <see cref="IdeCapabilitySupport"/>.</param>
/// <param name="Evidence">Um de <see cref="IdeCapabilityEvidence"/>; Supported exige prova, nunca só arquivo gerado.</param>
/// <param name="Note">Texto curto para a UI ou auditoria.</param>
/// <param name="Surface">Um de <see cref="IdeHonestySurfaces"/> quando a capacidade alimenta o painel de limites.</param>
/// <param name="Title">Título do cartão de honestidade; só com Surface.</param>
public sealed record IdeCapabilityDeclaration(
    string Capability,
    string Support,
    string Evidence,
    string? Note = null,
    string? Surface = null,
    string? Title = null);

/// <summary>Contrato tipado de adaptador de IDE: declara o que a IDE permite de verdade (Fase 4).</summary>
public interface IIdeAdapter
{
    string Id { get; }
    string Name { get; }
    IReadOnlyList<IdeCapabilityDeclaration> Capabilities { get; }
}
