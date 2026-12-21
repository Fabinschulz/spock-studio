namespace Mariliz.Application.Integrations;

public interface IAuditReader
{
    IReadOnlyList<AuditRecord> ReadAll();
}
