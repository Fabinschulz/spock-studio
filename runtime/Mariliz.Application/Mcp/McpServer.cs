using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Core.Policy;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sdk = ModelContextProtocol.Server;

namespace Mariliz.Application.Mcp;

// O protocolo é do SDK oficial (ADR-0009); o que é do Spock fica aqui: as ferramentas, todas de leitura, a redação de
// segredos e o nome do cliente para a auditoria. O servidor próprio que veio antes está registrado na ADR para restauração.
/// <param name="currentProject">O projeto da pasta da IDE, para atribuir uma recusa que não chegou a resolver projeto (ide.denied).
/// Nulo quando a pasta não é de projeto do Spock ou o servidor não sabe.</param>
/// <param name="liveTools">As ferramentas que dependem do que a pessoa liberou no Spock (as leituras de nuvem): são recalculadas a
/// cada tools/list, e a IDE é avisada (notifications/tools/list_changed) quando a lista muda no meio da sessão.</param>
/// <param name="watchInterval">De quanto em quanto tempo o servidor confere se a lista viva ou os resources mudaram; só vale com liveTools ou resources.</param>
/// <param name="resources">Pacotes de contexto anexáveis (spock://…/context); a IDE é avisada (notifications/resources/list_changed) quando o contextVersion muda.</param>
public sealed partial class McpServer(string version, IReadOnlyList<McpTool> tools, IAuditLog? audit = null, Func<string?>? currentProject = null,
    Func<IReadOnlyList<McpTool>>? liveTools = null, TimeSpan? watchInterval = null, IMcpResources? resources = null, McpConnection? connection = null)
{
    public const string ServerName = "spock-studio";
    public static readonly TimeSpan DefaultWatchInterval = TimeSpan.FromSeconds(5);

    // Assinaturas que a IDE já viu; nulas até o primeiro list (antes disso não há o que invalidar).
    private string? announcedTools;
    private string? announcedResources;
    private IReadOnlyList<McpTool> lastLive = [];
    // Tudo o que já foi oferecido nesta sessão: uma leitura que a pessoa tirou depois ainda chega à ferramenta, que a recusa com
    // POLICY_DENIED e deixa o ide.denied, em vez de sumir como se nunca tivesse existido.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, McpTool> everOffered = new(StringComparer.Ordinal);

    private const string Instructions =
        "Contexto do Spock Studio sobre os projetos que a pessoa abriu nele: tecnologias, comandos, estado do Harness, decisões registradas " +
        "e busca no índice de conhecimento. Só leitura, com uma exceção: spock_knowledge_propose sugere um conhecimento do projeto, que fica como candidato até a pessoa aprovar na tela do Spock e não entra em contexto nenhum antes disso. Numa sessão nova, comece por spock_context_bootstrap ou pelo resource " +
        "spock://project/<projectId>/context (resources/list); a IDE deve reler quando chegar notifications/resources/list_changed. " +
        "Pedido vago: spock_prompt_brief organiza evidências do índice sem alterar o texto original. " +
        "Para planejar uma mudança, use project_briefing e search_project para achar o código e os documentos " +
        "de um assunto; sem 'project', vale o projeto da pasta atual. Para perguntar ao Spock o que ele sabe fazer ou o estado do projeto, " +
        "spock_boot (só leitura: o que altera algo volta como a tela do aplicativo onde a pessoa aprova). Para a descrição e os metadados de uma tarefa do Jira ou do GitHub pelo id, spock_work_item_context (só o que a política do projeto libera para a IDE). Antes de encerrar um turno que alterou arquivo, spock_review_changes revisa as alterações locais (sem modelo e sem comando do projeto). Antes de dizer que a tarefa está pronta, spock_delivery_check lê o estado da entrega que a Qualidade já apurou (só a revisão já gravada, sem rodar outra). Para o que mudou no git (branch, commits, arquivos alterados, worktrees; nunca o conteúdo), spock_git_changes. Para o estado de um pull request que o Spock já sincronizou (arquivos, revisões, checks), spock_pull_request_status. Quando o projeto liberou conexões cloud para agentes, cloud_connections e as " +
        "ferramentas aws_*, azure_* e gcp_* leem a infraestrutura, também só leitura.";

    public McpServerOptions Options() => new()
    {
        ServerInfo = new Implementation { Name = ServerName, Title = "Spock Studio", Version = version },
        ServerInstructions = Instructions,
        Capabilities = new ServerCapabilities
        {
            Tools = new ToolsCapability { ListChanged = liveTools is not null },
            Resources = resources is null ? null : new ResourcesCapability { ListChanged = true }
        },
        Handlers = new McpServerHandlers
        {
            ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = [.. ListTools().Select(Describe)] }),
            CallToolHandler = (request, ct) => CallAsync(request.Params, ClientName(request.Server.ClientInfo?.Name), ct),
            ListResourcesHandler = resources is null ? null : (_, _) => ValueTask.FromResult(new ListResourcesResult { Resources = [.. ListResources()] }),
            ReadResourceHandler = resources is null ? null : (request, ct) => ReadResourceAsync(request.Params?.Uri, ClientName(request.Server.ClientInfo?.Name), ct)
        }
    };

    // O modo mcp do motor: a IDE inicia o processo e conversa pelo stdin e stdout.
    public Task RunStdioAsync(CancellationToken ct) => RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), ct);

    public async Task RunAsync(Stream input, Stream output, CancellationToken ct)
    {
        await using var transport = new StreamServerTransport(new LeadingBomSkipStream(input), output, ServerName);
        await using var server = Sdk.McpServer.Create(transport, Options());
        // O vigia nasce e morre com a sessão: o token é cancelado e a tarefa esperada antes de o servidor ser descartado.
        using var stopWatching = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var watching = liveTools is null && resources is null ? Task.CompletedTask : WatchAsync(server, stopWatching.Token);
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

    // A lista fixa, mais a viva de agora. Quem pede a lista passa a ser quem a IDE conhece: o que mudar depois é avisado.
    private IReadOnlyList<McpTool> ListTools()
    {
        var live = Live();
        Interlocked.Exchange(ref announcedTools, Signature(live));
        return [.. tools, .. live];
    }

    private IReadOnlyList<Resource> ListResources()
    {
        var listed = SafeResources(() => resources!.List(), []);
        Interlocked.Exchange(ref announcedResources, SafeResources(() => resources!.Signature(), ""));
        return listed;
    }

    private IReadOnlyList<McpTool> Live()
    {
        if (liveTools is null) return [];
        try
        {
            var live = liveTools();
            foreach (var tool in live) everOffered[tool.Info.Name] = tool;
            return lastLive = live;
        }
        // Um registro ilegível agora não pode esvaziar a lista da IDE nem derrubar o servidor: vale a última leitura boa.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EngineException or System.Text.Json.JsonException)
        {
            return lastLive;
        }
    }

    private static string Signature(IReadOnlyList<McpTool> live) =>
        string.Join('|', live.Select(tool => tool.Info.Name).Order(StringComparer.Ordinal));

    private async Task WatchAsync(Sdk.McpServer server, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(watchInterval ?? DefaultWatchInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                if (liveTools is not null && Volatile.Read(ref announcedTools) is not null)
                {
                    var signature = Signature(Live());
                    if (Interlocked.Exchange(ref announcedTools, signature) != signature)
                        await server.SendNotificationAsync(NotificationMethods.ToolListChangedNotification, ct);
                }

                if (resources is not null && Volatile.Read(ref announcedResources) is not null)
                {
                    var signature = SafeResources(() => resources.Signature(), Volatile.Read(ref announcedResources) ?? "");
                    if (Interlocked.Exchange(ref announcedResources, signature) != signature)
                        await server.SendNotificationAsync(NotificationMethods.ResourceListChangedNotification, ct);
                }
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

    private static T SafeResources<T>(Func<T> read, T fallback)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EngineException or System.Text.Json.JsonException)
        {
            return fallback;
        }
    }

    private async ValueTask<ReadResourceResult> ReadResourceAsync(string? uri, string? client, CancellationToken ct)
    {
        connection?.Remember(client);
        var clock = Stopwatch.StartNew();
        string? projectId = null;
        string? errorCode = null;
        string? contextVersion = null;
        try
        {
            var read = await resources!.ReadAsync(uri, ct);
            projectId = read.ProjectId;
            contextVersion = read.ContextVersion;
            return read.Result;
        }
        catch (McpToolException ex)
        {
            errorCode = ex.Code;
            throw new McpProtocolException($"[{ex.Code}] {ex.Message}", McpErrorCode.InvalidParams);
        }
        catch (EngineException ex)
        {
            errorCode = ex.Code;
            throw new McpProtocolException($"[{ex.Code}] {ex.Message}", McpErrorCode.InvalidParams);
        }
        finally
        {
            clock.Stop();
            if (errorCode is not null && McpErrorCodes.IsDenial(errorCode))
                RecordResourceDenial(uri, client, projectId, errorCode, clock.ElapsedMilliseconds);
            else
                RecordResourceRead(uri, client, projectId, contextVersion, errorCode, clock.ElapsedMilliseconds);
        }
    }

    // Sem o corpo do resource: só URI, versão, projeto, cliente, desfecho e latência.
    private void RecordResourceRead(string? uri, string? client, string? projectId, string? contextVersion, string? errorCode, long durationMs)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["resource"] = uri ?? "",
            ["outcome"] = errorCode is null ? "ok" : "refused",
            ["durationMs"] = Math.Max(0, durationMs)
        };
        if (projectId is not null) detail["projectId"] = projectId;
        if (client is not null) detail["client"] = client;
        if (contextVersion is not null) detail["contextVersion"] = contextVersion;
        if (errorCode is not null) detail["errorCode"] = errorCode;
        audit.Record(AuditActions.IdeContextRead, detail);
    }

    private void RecordResourceDenial(string? uri, string? client, string? projectId, string errorCode, long durationMs)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["code"] = errorCode,
            ["resource"] = uri ?? "",
            ["durationMs"] = Math.Max(0, durationMs)
        };
        if ((projectId ?? CurrentProject()) is { } known) detail["projectId"] = known;
        if (client is not null) detail["client"] = client;
        audit.Record(AuditActions.IdeDenied, detail);
    }

    private McpTool? Find(string? name)
    {
        var tool = tools.FirstOrDefault(item => item.Info.Name == name);
        if (tool is not null || name is null || liveTools is null) return tool;
        // Relê a lista viva: uma leitura liberada agora já pode ser chamada, mesmo que a IDE ainda não tenha relido a lista.
        Live();
        return everOffered.GetValueOrDefault(name);
    }

    private static Tool Describe(McpTool tool) => new()
    {
        Name = tool.Info.Name,
        Title = tool.Info.Title,
        Description = tool.Info.Description,
        InputSchema = JsonSerializer.SerializeToElement(tool.Info.InputSchema),
        OutputSchema = tool.Info.OutputSchema is { } output ? JsonSerializer.SerializeToElement(output) : null,
        Annotations = tool.Info.ReadOnly
            ? new ToolAnnotations { ReadOnlyHint = true, OpenWorldHint = tool.Info.OpenWorld }
            : new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false, IdempotentHint = false, OpenWorldHint = tool.Info.OpenWorld }
    };

    private async ValueTask<CallToolResult> CallAsync(CallToolRequestParams? parameters, string? client, CancellationToken ct)
    {
        connection?.Remember(client);
        var tool = Find(parameters?.Name)
            ?? throw new McpProtocolException($"Ferramenta desconhecida: {parameters?.Name}.", McpErrorCode.InvalidParams);

        string text;
        JsonObject? structured = null;
        string? errorCode = null;
        string? warningCode = null;
        var call = new McpCall(Arguments(parameters!), client, ct);
        var clock = Stopwatch.StartNew();
        try
        {
            if (tool.Reply is { } reply)
            {
                var answered = await reply(call);
                (text, structured, warningCode) = (answered.Text, answered.Structured, answered.WarningCode);
            }
            else text = await tool.Call(call);
        }
        catch (McpToolException ex)
        {
            (text, errorCode) = (ex.Message, ex.Code);
        }
        catch (EngineException ex)
        {
            (text, errorCode) = (ex.Message, ex.Code);
        }
        // Uma falha de leitura não pode derrubar o servidor: a IDE perderia o Spock até reiniciar.
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            (text, errorCode) = ($"Falha inesperada ao ler o contexto ({ex.GetType().Name}).", McpErrorCodes.Internal);
        }
        finally
        {
            clock.Stop();
        }

        // Uma recusa do Spock vira ide.denied e só ele: o mesmo pedido em dois eventos seria contado duas vezes no diagnóstico.
        if (errorCode is not null && McpErrorCodes.IsDenial(errorCode)) RecordDenial(tool.Info.Name, call, errorCode, clock.ElapsedMilliseconds);
        else if (tool.Info.ServerAudits) RecordCall(tool.Info.Name, call, errorCode, clock.ElapsedMilliseconds);
        var result = new CallToolResult
        {
            Content = [new TextContentBlock { Text = SecretScanner.RedactLines(errorCode is null ? text : $"[{errorCode}] {text}") }],
            StructuredContent = structured is null || errorCode is not null ? null : JsonSerializer.SerializeToElement(Redact(structured)),
            IsError = errorCode is not null
        };
        if (errorCode is not null) result.Meta = new JsonObject { [ErrorCodeMeta] = errorCode };
        else if (warningCode is not null) result.Meta = new JsonObject { [WarningCodeMeta] = warningCode };
        return result;
    }

    public const string ErrorCodeMeta = "spock/errorCode";
    public const string WarningCodeMeta = "spock/warningCode";

    // Sem o conteúdo entregue: só quem perguntou, qual ferramenta, de qual projeto, se foi atendida e quanto durou.
    private void RecordCall(string tool, McpCall call, string? errorCode, long durationMs)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["tool"] = tool,
            ["outcome"] = errorCode is null ? "ok" : "refused",
            ["durationMs"] = Math.Max(0, durationMs)
        };
        if (call.ProjectId is not null) detail["projectId"] = call.ProjectId;
        if (call.Client is not null) detail["client"] = call.Client;
        if (errorCode is not null) detail["errorCode"] = errorCode;
        audit.Record(AuditActions.IdeContextRead, detail);
    }

    // Sem conteúdo: o código, a ferramenta, quem perguntou, o projeto quando se sabe e a latência. O pedido da IDE não entra.
    private void RecordDenial(string tool, McpCall call, string errorCode, long durationMs)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["code"] = errorCode,
            ["tool"] = tool,
            ["durationMs"] = Math.Max(0, durationMs)
        };
        if ((call.ProjectId ?? CurrentProject()) is { } projectId) detail["projectId"] = projectId;
        if (call.Client is not null) detail["client"] = call.Client;
        audit.Record(AuditActions.IdeDenied, detail);
    }

    private string? CurrentProject()
    {
        try
        {
            return currentProject?.Invoke();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EngineException)
        {
            return null;
        }
    }

    // A mesma regra do texto: nenhuma linha com cara de credencial sai para a IDE, nem dentro do JSON.
    private static JsonNode? Redact(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj.Select(pair => KeyValuePair.Create(pair.Key, Redact(pair.Value)))),
        JsonArray array => new JsonArray(array.Select(Redact).ToArray()),
        JsonValue value when value.TryGetValue<string>(out var text) => JsonValue.Create(SecretScanner.RedactLines(text)),
        _ => node?.DeepClone()
    };

    private static JsonObject Arguments(CallToolRequestParams parameters)
    {
        var arguments = new JsonObject();
        foreach (var (name, value) in parameters.Arguments ?? new Dictionary<string, JsonElement>())
            arguments[name] = JsonNode.Parse(value.GetRawText());
        return arguments;
    }

    // Vai para a trilha de auditoria: só o que parece um nome de programa, curto. É o que o cliente diz de si, não uma
    // identidade conferida.
    private static string? ClientName(string? name)
    {
        var trimmed = name?.Trim();
        return trimmed is { Length: > 0 and <= 60 } && ClientPattern().IsMatch(trimmed) ? trimmed : null;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} ._\-]*$")]
    private static partial Regex ClientPattern();
}
