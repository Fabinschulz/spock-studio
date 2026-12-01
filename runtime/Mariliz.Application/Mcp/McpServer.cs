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
public sealed partial class McpServer(string version, IReadOnlyList<McpTool> tools, IAuditLog? audit = null, Func<string?>? currentProject = null)
{
    public const string ServerName = "spock-studio";

    private const string Instructions =
        "Contexto do Spock Studio sobre os projetos que a pessoa abriu nele: tecnologias, comandos, estado do Harness, decisões registradas " +
        "e busca no índice de conhecimento. Só leitura. Numa sessão nova, comece por spock_context_bootstrap; para planejar uma mudança, " +
        "use project_briefing e search_project para achar o código e os documentos " +
        "de um assunto; sem 'project', vale o projeto da pasta atual. Para perguntar ao Spock o que ele sabe fazer ou o estado do projeto, " +
        "spock_boot (só leitura: o que altera algo volta como a tela do aplicativo onde a pessoa aprova). Para a descrição e os metadados de uma tarefa do Jira ou do GitHub pelo id, spock_work_item_context (só o que a política do projeto libera para a IDE). Antes de dizer que a tarefa está pronta, spock_delivery_check lê o estado da entrega que a Qualidade já apurou (só a revisão que a pessoa rodou, sem rodar nada). Para o que mudou no git (branch, commits, arquivos alterados, worktrees; nunca o conteúdo), spock_git_changes. Para o estado de um pull request que o Spock já sincronizou (arquivos, revisões, checks), spock_pull_request_status. Quando o projeto liberou conexões cloud para agentes, cloud_connections e as " +
        "ferramentas aws_*, azure_* e gcp_* leem a infraestrutura, também só leitura.";

    public McpServerOptions Options() => new()
    {
        ServerInfo = new Implementation { Name = ServerName, Title = "Spock Studio", Version = version },
        ServerInstructions = Instructions,
        Capabilities = new ServerCapabilities { Tools = new ToolsCapability { ListChanged = false } },
        Handlers = new McpServerHandlers
        {
            ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = [.. tools.Select(Describe)] }),
            CallToolHandler = (request, ct) => CallAsync(request.Params, ClientName(request.Server.ClientInfo?.Name), ct)
        }
    };

    // O modo mcp do motor: a IDE inicia o processo e conversa pelo stdin e stdout.
    public Task RunStdioAsync(CancellationToken ct) => RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput(), ct);

    public async Task RunAsync(Stream input, Stream output, CancellationToken ct)
    {
        await using var transport = new StreamServerTransport(new LeadingBomSkipStream(input), output, ServerName);
        await using var server = Sdk.McpServer.Create(transport, Options());
        await server.RunAsync(ct);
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
        var tool = tools.FirstOrDefault(item => item.Info.Name == parameters?.Name)
            ?? throw new McpProtocolException($"Ferramenta desconhecida: {parameters?.Name}.", McpErrorCode.InvalidParams);

        string text;
        JsonObject? structured = null;
        string? errorCode = null;
        var call = new McpCall(Arguments(parameters!), client, ct);
        try
        {
            if (tool.Reply is { } reply) (text, structured) = await reply(call);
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

        // Uma recusa do Spock vira ide.denied e só ele: o mesmo pedido em dois eventos seria contado duas vezes no diagnóstico.
        if (errorCode is not null && McpErrorCodes.IsDenial(errorCode)) RecordDenial(tool.Info.Name, call, errorCode);
        else if (tool.Info.ServerAudits) RecordCall(tool.Info.Name, call, errorCode);
        var result = new CallToolResult
        {
            Content = [new TextContentBlock { Text = SecretScanner.RedactLines(errorCode is null ? text : $"[{errorCode}] {text}") }],
            StructuredContent = structured is null || errorCode is not null ? null : JsonSerializer.SerializeToElement(Redact(structured)),
            IsError = errorCode is not null
        };
        if (errorCode is not null) result.Meta = new JsonObject { [ErrorCodeMeta] = errorCode };
        return result;
    }

    public const string ErrorCodeMeta = "spock/errorCode";

    // Sem o conteúdo entregue: só quem perguntou, qual ferramenta, de qual projeto e se foi atendida.
    private void RecordCall(string tool, McpCall call, string? errorCode)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["tool"] = tool, ["outcome"] = errorCode is null ? "ok" : "refused" };
        if (call.ProjectId is not null) detail["projectId"] = call.ProjectId;
        if (call.Client is not null) detail["client"] = call.Client;
        if (errorCode is not null) detail["errorCode"] = errorCode;
        audit.Record(AuditActions.IdeContextRead, detail);
    }

    // Sem conteúdo: o código, a ferramenta, quem perguntou e o projeto quando se sabe. O que a IDE pediu (nome, caminho, texto) não entra.
    private void RecordDenial(string tool, McpCall call, string errorCode)
    {
        if (audit is null) return;
        var detail = new JsonObject { ["code"] = errorCode, ["tool"] = tool };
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
