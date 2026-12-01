using Mariliz.Application.Harness;

namespace Mariliz.Application.Validation.Checks;

// C4: o que o Harness gera para ligar uma IDE ao Spock, lido do lock. Os Evals EV-CTX só olham o trecho do Spock; o resto dos
// arquivos é da equipe.
internal static class IdeArtifacts
{
    public static readonly string[] Bootstrap = [Catalog.IdeClaudeBootstrap, Catalog.IdeCodexBootstrap, Catalog.IdeCursorRule];

    public static readonly string[] Mcp = [Catalog.IdeMcpServer, Catalog.IdeCodexMcp, Catalog.IdeCursorMcp];

    public static readonly string[] Generated =
        [.. Bootstrap, .. Mcp, Catalog.IdeDatabaseMcp, Catalog.IdeCodexDatabaseMcp, Catalog.IdeCursorDatabaseMcp];

    public static IReadOnlyList<ManagedLockFile.ManagedFileEntry> Entries(ValidationContext ctx, string[] components) =>
        ctx.Lock?.ManagedFiles.Where(entry => components.Contains(entry.Component, StringComparer.Ordinal)).ToList() ?? [];

    public static string Describe(ManagedLockFile.ManagedFileEntry entry) =>
        ManagedRegion.IsRegionMode(entry.Mode) ? $"{entry.Path} ({entry.Region})" : entry.Path;

    /// <returns>O que é do Spock no arquivo (o trecho, ou o arquivo inteiro); nulo quando sumiu.</returns>
    /// <exception cref="FormatException">O trecho não pode ser lido com segurança (marcadores quebrados, JSON ou TOML inválido).</exception>
    public static string? Own(ManagedLockFile.ManagedFileEntry entry, string text) =>
        ManagedRegion.IsRegionMode(entry.Mode) ? ManagedRegion.Extract(entry.Mode, entry.Region ?? "", text) : text;
}
