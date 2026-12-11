namespace Mariliz.Application.Integrations;

/// <summary>
/// Quanto a trilha de auditoria guarda: o arquivo ativo gira ao passar de <see cref="DefaultMaxBytes"/> e ficam os
/// <see cref="DefaultKeepFiles"/> rodados mais novos. É a mesma ideia da retenção do Boot e das entregas de contexto (um limite
/// conservador, o mais antigo sai primeiro), mas por tamanho, porque a trilha é um arquivo único e não uma pasta de registros.
/// </summary>
public static class AuditRetention
{
    public const long DefaultMaxBytes = 8L * 1024 * 1024;

    public const int DefaultKeepFiles = 10;

    public const string MaxMegabytesVariable = "MARILIZ_AUDIT_MAX_MB";

    public const string KeepFilesVariable = "MARILIZ_AUDIT_KEEP_FILES";
}

/// <param name="MaxBytes">Tamanho a partir do qual o arquivo ativo vira um arquivo rodado.</param>
/// <param name="KeepFiles">Quantos arquivos rodados ficam; o mais novo nunca sai, é dele que a numeração das linhas continua.</param>
public sealed record AuditRotationPolicy(long MaxBytes, int KeepFiles)
{
    public static AuditRotationPolicy Default { get; } = new(AuditRetention.DefaultMaxBytes, AuditRetention.DefaultKeepFiles);

    // Valor ausente, não numérico ou menor que 1 fica no padrão: configuração errada não pode desligar a retenção nem apagar a trilha.
    public static AuditRotationPolicy FromEnvironment(Func<string, string?> read) => new(
        Positive(read(AuditRetention.MaxMegabytesVariable)) is { } megabytes ? megabytes * 1024 * 1024 : AuditRetention.DefaultMaxBytes,
        Positive(read(AuditRetention.KeepFilesVariable)) is { } keep && keep <= int.MaxValue ? (int)keep : AuditRetention.DefaultKeepFiles);

    private static long? Positive(string? text) =>
        long.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value) && value is >= 1 and <= 1_000_000 ? value : null;
}
