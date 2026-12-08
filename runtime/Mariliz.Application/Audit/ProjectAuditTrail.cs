namespace Mariliz.Application.Audit;

// A linha do arquivo de auditoria nunca muda de lugar (o arquivo só cresce). Uma entrada tem uma das duas referências.
public sealed record AuditEntry(
    string Id, DateTimeOffset At, string Category, string Title, string Detail, string Source, string? RunId, int? AuditLine);

public sealed record AuditSource(string Source, string Label, int Count, bool Available);

// A contagem é da trilha inteira, sem olhar o filtro.
public sealed record AuditCategory(string Id, string Label, int Count);

/// <param name="NextBefore">Passe como <c>before</c> para a página seguinte. Nulo no fim.</param>
public sealed record ProjectAuditTrail(
    string ProjectId,
    DateTimeOffset GeneratedAt,
    IReadOnlyList<AuditEntry> Entries,
    DateTimeOffset? NextBefore,
    IReadOnlyList<AuditSource> Sources,
    IReadOnlyList<AuditCategory> Categories);
