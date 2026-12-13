using Mariliz.Application.Mcp;

namespace Mariliz.Application.Ide;

/// <summary>Registro dos adaptadores tipados; a matriz viva não se inventa a partir de arquivos gerados.</summary>
public static class IdeAdapterCatalog
{
    private static readonly IReadOnlyDictionary<string, IIdeAdapter> ById =
        new IIdeAdapter[] { new ClaudeCodeIdeAdapter(), new CursorIdeAdapter(), new CodexIdeAdapter() }
            .ToDictionary(adapter => adapter.Id, StringComparer.Ordinal);

    public static IReadOnlyList<IIdeAdapter> All { get; } = ById.Values.OrderBy(adapter => adapter.Id, StringComparer.Ordinal).ToList();

    public static IIdeAdapter? Find(string ideId) => ById.GetValueOrDefault(ideId);

    public static IReadOnlyList<IdeCapabilityDeclaration> CapabilitiesOf(string ideId) =>
        Find(ideId)?.Capabilities ?? [];

    /// <summary>Limites de honestidade com Surface (Cursor, Codex, Claude e qualquer IDE que declare superfície).</summary>
    public static IReadOnlyList<IdeCapabilityDeclaration> HonestyLimits(string ideId) =>
        CapabilitiesOf(ideId).Where(row => row.Surface is not null).ToList();
}
