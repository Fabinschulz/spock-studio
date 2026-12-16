using Mariliz.Application.AiTools;
using Mariliz.Application.Discovery;
using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;
using Mariliz.Application.Cloud;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Boot;

/// <summary>O que é verdade agora sobre o projeto e a máquina; é a única entrada de disponibilidade e de permissão.</summary>
/// <param name="ModelProvider">Id do provedor padrão quando a sessão conhece o gateway; nulo se desconhecido ou sem chave.</param>
/// <param name="ConnectedIntegrations">Conexões de GitHub ou Jira que respondem agora, vinculadas ou não a algum projeto.</param>
/// <param name="LinkedProjects">Nomes dos projetos autorizados que têm GitHub ou Jira vinculado, para sugerir quando falta escolher.</param>
public sealed record BootFacts(
    string? ProjectId,
    bool ProjectAuthorized,
    string? ProjectName,
    IReadOnlySet<string> RoutedMethods,
    bool ModelConfigured,
    int IntegrationLinks,
    int PortfolioIntegrationLinks,
    int CloudLinks,
    bool HarnessApplied,
    DateTimeOffset? ProfileAnalyzedAt,
    IReadOnlyList<string> Unknown,
    IReadOnlyList<string>? AgentTools = null,
    string? ModelProvider = null,
    int HarnessModified = 0,
    int HarnessMissing = 0,
    int ConnectedIntegrations = 0,
    IReadOnlyList<string>? LinkedProjects = null)
{
    public const int MaxLinkedProjects = 5;

    /// <summary>Os agentes de IA com suporte do Harness que estão instalados neste computador (Claude Code, Cursor Agent, Codex).</summary>
    public IReadOnlyList<string> Agents => AgentTools ?? [];

    public IReadOnlyList<string> ProjectsWithIntegration => LinkedProjects ?? [];
}

/// <summary>
/// Lê os serviços que já existem; não guarda nada. Um serviço ausente nesta sessão do motor vira "desconhecido" nos fatos, e
/// a capacidade que depende dele aparece como indisponível em vez de ser dada como pronta.
/// </summary>
public sealed class BootFactsProbe(
    WorkspaceAuthorizer workspace,
    ModelGateway? models = null,
    IntegrationHub? integrations = null,
    CloudHub? cloud = null,
    HarnessStatusService? harness = null,
    ITechnologyProfileStore? profiles = null,
    bool modelDecidedByScreen = false,
    IExecutableLocator? executables = null)
{
    public BootFacts Read(string? projectId, IReadOnlySet<string> routedMethods)
    {
        var unknown = new List<string>();
        var authorized = projectId is not null && workspace.IsAuthorized(projectId);
        var name = authorized ? workspace.DisplayNameOf(projectId!) : null;

        var modelConfigured = false;
        string? modelProvider = null;
        if (models is null)
        {
            unknown.Add("model");
            // O MCP não lê a chave (o chaveiro pode migrar e gravar ao ler): quem precisa de modelo só abre a tela, e ela confere.
            modelConfigured = modelDecidedByScreen;
        }
        else
        {
            var status = models.Status();
            modelConfigured = status.Configured;
            // Só o provedor padrão configurado; o id do modelo da chamada fica no gasto do Boot quando houver.
            if (status.Configured && !string.IsNullOrEmpty(status.Provider)) modelProvider = status.Provider;
        }

        var links = 0;
        var portfolio = 0;
        var connected = 0;
        List<string> linkedProjects = [];
        if (integrations is null) unknown.Add("integrations");
        else
        {
            if (authorized) links = integrations.Projects.List(projectId!).Count;
            var perProject = workspace.Projects().Select(project => (project.DisplayName, Links: integrations.Projects.List(project.ProjectId).Count)).ToList();
            portfolio = perProject.Sum(project => project.Links);
            linkedProjects = [.. perProject.Where(project => project.Links > 0).Select(project => project.DisplayName)
                .Order(StringComparer.CurrentCultureIgnoreCase).Take(BootFacts.MaxLinkedProjects)];
            connected = integrations.Connections.List().Count(connection => connection.Status == ConnectionStatus.Connected);
        }

        var cloudLinks = 0;
        if (cloud is null) unknown.Add("cloud");
        else if (authorized) cloudLinks = cloud.Projects.List(projectId!).Count;

        var harnessApplied = false;
        var harnessModified = 0;
        var harnessMissing = 0;
        if (harness is null) unknown.Add("harness");
        else if (authorized)
        {
            var status = harness.Inspect(projectId!);
            harnessApplied = status.Applied;
            harnessModified = status.Modified;
            harnessMissing = status.Missing;
        }

        DateTimeOffset? analyzed = null;
        if (profiles is null) unknown.Add("profile");
        else if (authorized) analyzed = profiles.Read(projectId!)?.AnalyzedAt;

        return new BootFacts(projectId, authorized, name, routedMethods, modelConfigured, links, portfolio, cloudLinks, harnessApplied, analyzed, unknown,
            InstalledAgents(), modelProvider, harnessModified, harnessMissing, connected, linkedProjects);
    }

    // Só procura o executável no PATH, sem rodá-lo: os fatos são lidos a cada pedido e não podem esperar um processo.
    private List<string> InstalledAgents() =>
        executables is null
            ? []
            : [.. AiToolCatalog.All.Where(tool => AiEnvironments.Supported.Contains(tool.Id) && executables.Find(tool.Binary) is not null).Select(tool => tool.Name)];
}
