using System.Text.Json.Nodes;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using ModelContextProtocol.Protocol;

namespace Mariliz.Application.Mcp;

// Contrato mínimo do servidor MCP com resources: listar, ler e assinar (para notifications/resources/list_changed).
public interface IMcpResources
{
    IReadOnlyList<Resource> List();
    string Signature();
    Task<McpResourceRead> ReadAsync(string? uri, CancellationToken ct);
}

public sealed record McpResourceRead(string ProjectId, string ContextVersion, ReadResourceResult Result);

// Pacote bootstrap do Context Engine como resource MCP: mesma fonte da ferramenta, URI estável e invalidação por contextVersion.
public sealed class McpContextResources(
    Func<WorkspaceAuthorizer> workspaces,
    Func<WorkspaceAuthorizer, ContextEngine> context,
    string workingDirectory,
    IReadOnlySet<string> scope) : IMcpResources
{
    public const string UriPrefix = "spock://project/";
    public const string ContextSuffix = "/context";
    public const string MimeType = "text/plain";

    public static string UriFor(string projectId) => $"{UriPrefix}{projectId}{ContextSuffix}";

    public static bool TryParse(string? uri, out string projectId)
    {
        projectId = "";
        if (uri is null || !uri.StartsWith(UriPrefix, StringComparison.Ordinal) || !uri.EndsWith(ContextSuffix, StringComparison.Ordinal))
            return false;
        var id = uri[UriPrefix.Length..^ContextSuffix.Length];
        if (id.Length is 0 || id.Contains('/') || id.Contains('?') || id.Contains('#')) return false;
        projectId = id;
        return true;
    }

    // Lista os projetos do escopo; a versão entra em _meta para a IDE saber se o anexo envelheceu.
    public IReadOnlyList<Resource> List()
    {
        var workspace = workspaces();
        return Projects(workspace).Select(project => Describe(project, VersionOf(workspace, project.ProjectId))).ToList();
    }

    // Assinatura barata o bastante para o vigia: URI + contextVersion por projeto, na mesma ordem da lista.
    public string Signature()
    {
        var workspace = workspaces();
        return string.Join('|', Projects(workspace)
            .Select(project => $"{UriFor(project.ProjectId)}@{VersionOf(workspace, project.ProjectId) ?? "-"}"));
    }

    public async Task<McpResourceRead> ReadAsync(string? uri, CancellationToken ct)
    {
        if (!TryParse(uri, out var projectId))
            throw new McpToolException(
                $"Recurso desconhecido. Use {UriPrefix}<projectId>{ContextSuffix} (veja resources/list).",
                McpErrorCodes.InvalidArgument);

        var workspace = workspaces();
        // Resolve aceita o id da cópia (p-) da URI e as mesmas regras de escopo das ferramentas.
        var project = new McpProjectResolver(workspace, workingDirectory, scope).Resolve(projectId);
        var package = await context(workspace).ComposeAsync(project.ProjectId, ContextIntents.Bootstrap,
            ContextIntents.DefaultBudget(ContextIntents.Bootstrap), focus: null, ct);
        var body = SecretScanner.RedactLines(package.Text);
        return new McpResourceRead(project.ProjectId, package.ContextVersion, new ReadResourceResult
        {
            Contents =
            [
                new TextResourceContents
                {
                    Uri = UriFor(project.ProjectId),
                    MimeType = MimeType,
                    Text = body,
                    Meta = Meta(package.ContextVersion, package.ComposedAt)
                }
            ]
        });
    }

    private IReadOnlyList<AuthorizedProject> Projects(WorkspaceAuthorizer workspace)
    {
        var resolver = new McpProjectResolver(workspace, workingDirectory, scope);
        var projects = resolver.Projects();
        var current = resolver.Current()?.ProjectId;
        return current is null
            ? projects
            : [.. projects.OrderBy(project => project.ProjectId == current ? 0 : 1).ThenBy(project => project.ProjectId, StringComparer.Ordinal)];
    }

    private string? VersionOf(WorkspaceAuthorizer workspace, string projectId)
    {
        try
        {
            // O menor orçamento basta: a versão não depende do conteúdo cortado pelo budget.
            return context(workspace).Compose(projectId, ContextIntents.Bootstrap, ContextEngine.MinBudget).ContextVersion;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EngineException)
        {
            return null;
        }
    }

    private static Resource Describe(AuthorizedProject project, string? contextVersion) => new()
    {
        Uri = UriFor(project.ProjectId),
        Name = "context",
        Title = $"Contexto de {project.DisplayName}",
        Description =
            "Pacote de abertura do Spock (identidade, vínculos, Harness e avisos), o mesmo de spock_context_bootstrap. " +
            "A IDE deve reler quando contextVersion em _meta mudar ou chegar notifications/resources/list_changed.",
        MimeType = MimeType,
        Meta = contextVersion is null ? null : Meta(contextVersion, composedAt: null)
    };

    private static JsonObject Meta(string contextVersion, DateTimeOffset? composedAt)
    {
        var meta = new JsonObject { ["contextVersion"] = contextVersion };
        if (composedAt is { } at) meta["composedAt"] = at.ToString("O");
        return meta;
    }
}
