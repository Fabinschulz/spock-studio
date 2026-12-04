using Mariliz.Application.Context;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;

namespace Mariliz.Application.Mcp;

// Aviso SOURCE_STALE: a mesma regra do Context Engine (sync incompleta ou asOf > 24 h). Não é erro de ferramenta.
public static class McpSourceFreshness
{
    public static bool IsStale(SyncedData data, DateTimeOffset now)
    {
        var complete = PortfolioSignals.LastFinished(data)?.Status == SyncStatus.Succeeded;
        if (!complete) return true;
        return data.AsOf is { } asOf && now - asOf > ContextEngine.IntegrationFreshFor;
    }

    public static string Limitation(SyncedData data, DateTimeOffset now)
    {
        var complete = PortfolioSignals.LastFinished(data)?.Status == SyncStatus.Succeeded;
        if (!complete)
            return "A última sincronização da fonte não terminou: os dados podem estar incompletos ou desatualizados (SOURCE_STALE).";
        if (data.AsOf is { } asOf && now - asOf > ContextEngine.IntegrationFreshFor)
            return $"A última sincronização completa tem mais de {ContextEngine.IntegrationFreshFor.TotalHours:0} h ({asOf.UtcDateTime:yyyy-MM-dd HH:mm} UTC): os dados podem estar desatualizados (SOURCE_STALE).";
        return "Os dados da fonte podem estar desatualizados (SOURCE_STALE).";
    }
}
