using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Mcp;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sdk = ModelContextProtocol.Server;

namespace Mariliz.Infrastructure.Mcp;

// Adaptador do protocolo: liga o SDK oficial (ADR-0009) ao McpDispatcher, que tem o que é do Spock (ferramentas, redação de
// segredos, auditoria, nome do cliente). Só aqui o SDK aparece, para a camada de aplicação não depender dele.
/// <param name="currentProject">O projeto da pasta da IDE, para atribuir uma recusa que não chegou a resolver projeto (ide.denied).</param>
/// <param name="liveTools">As ferramentas que dependem do que a pessoa liberou no Spock; recalculadas a cada tools/list.</param>
/// <param name="watchInterval">De quanto em quanto tempo o servidor confere se a lista viva ou os resources mudaram.</param>
/// <param name="resources">Pacotes de contexto anexáveis (spock://…/context).</param>
/// <param name="limits">Limite de taxa por ferramenta e prazo por chamada.</param>
/// <param name="newProjectOnly">Pasta sem spock.yaml: as ferramentas de fora da lista passada recusam com o motivo (NewProjectMode).</param>
public sealed class McpServer(string version, IReadOnlyList<McpTool> tools, IAuditLog? audit = null, Func<string?>? currentProject = null,
    Func<IReadOnlyList<McpTool>>? liveTools = null, TimeSpan? watchInterval = null, IMcpResources? resources = null, McpConnection? connection = null,
    McpLimits? limits = null, TimeProvider? time = null, bool newProjectOnly = false, Action<string, string?>? onCall = null)
{
    private readonly McpDispatcher dispatcher = new(version, tools, audit, currentProject, liveTools, watchInterval, resources, connection, limits, time, newProjectOnly, onCall);

    public McpServerOptions Options() => new()
    {
        ServerInfo = new Implementation { Name = McpDispatcher.ServerName, Title = "Spock Studio", Version = dispatcher.Version },
        ServerInstructions = dispatcher.Instructions,
        Capabilities = new ServerCapabilities
        {
            Tools = new ToolsCapability { ListChanged = dispatcher.HasLiveTools },
            Resources = dispatcher.HasResources ? new ResourcesCapability { ListChanged = true } : null
        },
        Handlers = new McpServerHandlers
        {
            ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = [.. dispatcher.ListTools().Select(Describe)] }),
            CallToolHandler = (request, ct) => CallAsync(request.Params, McpDispatcher.ClientName(request.Server.ClientInfo?.Name), ct),
            ListResourcesHandler = dispatcher.HasResources ? (_, _) => ValueTask.FromResult(new ListResourcesResult { Resources = [.. dispatcher.ListResources().Select(Describe)] }) : null,
            ReadResourceHandler = dispatcher.HasResources ? (request, ct) => ReadResourceAsync(request.Params?.Uri, McpDispatcher.ClientName(request.Server.ClientInfo?.Name), ct) : null
        }
    };

    // O modo mcp do motor: a IDE inicia o processo e conversa pelo stdin e stdout.
    public Task RunStdioAsync(CancellationToken ct) => RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), ct);

    public async Task RunAsync(Stream input, Stream output, CancellationToken ct)
    {
        await using var transport = new StreamServerTransport(new LeadingBomSkipStream(input), output, McpDispatcher.ServerName);
        await using var server = Sdk.McpServer.Create(transport, Options());
        // O vigia nasce e morre com a sessão: o token é cancelado e a tarefa esperada antes de o servidor ser descartado.
        using var stopWatching = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var watching = !dispatcher.HasLiveTools && !dispatcher.HasResources ? Task.CompletedTask : WatchAsync(server, stopWatching.Token);
        try
        {
            await server.RunAsync(ct);
        }
        finally
        {
            await stopWatching.CancelAsync();
            await watching;
        }
    }

    private async Task WatchAsync(Sdk.McpServer server, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(dispatcher.WatchInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (dispatcher.ToolsChanged())
                    await server.SendNotificationAsync(NotificationMethods.ToolListChangedNotification, ct);
                if (dispatcher.ResourcesChanged())
                    await server.SendNotificationAsync(NotificationMethods.ResourceListChangedNotification, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
        // O aviso é só uma cortesia à IDE: o canal fechado no meio dele, ou qualquer falha da conferência, não pode derrubar a
        // sessão nem mascarar o fim dela. A lista segue valendo a cada tools/list ou resources/list.
        catch (Exception)
        {
        }
    }

    private async ValueTask<ReadResourceResult> ReadResourceAsync(string? uri, string? client, CancellationToken ct)
    {
        try
        {
            var content = await dispatcher.ReadResourceAsync(uri, client, ct);
            return new ReadResourceResult
            {
                Contents = [new TextResourceContents { Uri = content.Uri, MimeType = content.MimeType, Text = content.Text, Meta = content.Meta }]
            };
        }
        catch (McpInvalidParamsException ex)
        {
            throw new McpProtocolException(ex.Message, McpErrorCode.InvalidParams);
        }
    }

    private static Resource Describe(McpResourceEntry entry) => new()
    {
        Uri = entry.Uri,
        Name = entry.Name,
        Title = entry.Title,
        Description = entry.Description,
        MimeType = entry.MimeType,
        Meta = entry.Meta
    };

    private static Tool Describe(McpTool tool) => new()
    {
        Name = tool.Info.Name,
        Title = tool.Info.Title,
        Description = tool.Info.Description,
        InputSchema = JsonSerializer.SerializeToElement(tool.Info.InputSchema),
        OutputSchema = tool.Info.OutputSchema is { } output ? JsonSerializer.SerializeToElement(output) : null,
        Meta = new JsonObject { [McpDispatcher.ContractVersionMeta] = tool.Info.ContractVersion },
        Annotations = tool.Info.ReadOnly
            ? new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = tool.Info.OpenWorld }
            : new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = tool.Info.OpenWorld }
    };

    private async ValueTask<CallToolResult> CallAsync(CallToolRequestParams? parameters, string? client, CancellationToken ct)
    {
        McpToolOutcome outcome;
        try
        {
            outcome = await dispatcher.CallAsync(parameters?.Name, Arguments(parameters), client, ct);
        }
        catch (McpInvalidParamsException ex)
        {
            throw new McpProtocolException(ex.Message, McpErrorCode.InvalidParams);
        }

        var result = new CallToolResult
        {
            Content = [new TextContentBlock { Text = outcome.Text }],
            StructuredContent = outcome.Structured is null ? null : JsonSerializer.SerializeToElement(outcome.Structured),
            IsError = outcome.IsError
        };
        if (outcome.ErrorCode is not null) result.Meta = new JsonObject { [McpDispatcher.ErrorCodeMeta] = outcome.ErrorCode };
        else if (outcome.WarningCode is not null) result.Meta = new JsonObject { [McpDispatcher.WarningCodeMeta] = outcome.WarningCode };
        return result;
    }

    private static JsonObject Arguments(CallToolRequestParams? parameters)
    {
        var arguments = new JsonObject();
        foreach (var (name, value) in parameters?.Arguments ?? new Dictionary<string, JsonElement>())
            arguments[name] = JsonNode.Parse(value.GetRawText());
        return arguments;
    }
}
