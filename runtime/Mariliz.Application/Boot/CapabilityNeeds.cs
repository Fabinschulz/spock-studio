namespace Mariliz.Application.Boot;

[Flags]
public enum CapabilityNeeds
{
    None = 0,
    Project = 1,
    Model = 2,
    // Ao menos uma integração (GitHub, Jira) vinculada ao projeto.
    ProjectIntegration = 4,
    // Ao menos uma integração vinculada a algum projeto (portfólio).
    AnyIntegration = 8
}
