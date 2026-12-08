namespace Mariliz.Application.Boot;

public enum CapabilityAvailability
{
    Available,
    Partial,
    Unavailable,
    NotConfigured,
    BlockedByPermission,
    DependsOnIntegration,
    Maintenance
}
