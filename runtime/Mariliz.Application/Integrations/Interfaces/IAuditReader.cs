using System.Text.Json.Nodes;

namespace Mariliz.Application.Integrations;

public interface IAuditReader
{
    IReadOnlyList<AuditRecord> ReadAll();
}
