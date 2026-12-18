using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Mcp;

/// <summary>Pedido que o protocolo recusa por parâmetro inválido (ferramenta ou resource desconhecido); o adaptador o devolve como erro de protocolo.</summary>
public sealed class McpInvalidParamsException(string message) : Exception(message);

/// <summary>O desfecho de uma chamada de ferramenta, já redigido: o adaptador só o põe no formato do protocolo.</summary>
/// <param name="Text">O texto da resposta, com o código entre colchetes quando é erro.</param>
/// <param name="Structured">A resposta em JSON, nula quando a chamada falhou ou a ferramenta só responde em texto.</param>
public sealed record McpToolOutcome(string Text, JsonNode? Structured, string? ErrorCode, string? WarningCode)
{
    public bool IsError => ErrorCode is not null;
}

// O que o Spock faz do servidor MCP, sem o protocolo: as ferramentas, todas de leitura, a redação de segredos, a trilha de
// auditoria e o nome do cliente. O protocolo é do SDK oficial (ADR-0009), que fica no adaptador da infraestrutura
// (Mariliz.Infrastructure.Mcp.McpServer); o servidor próprio que veio antes está registrado na ADR para restauração.
/// <param name="currentProject">O projeto da pasta da IDE, para atribuir uma recusa que não chegou a resolver projeto (ide.denied).
/// Nulo quando a pasta não é de projeto do Spock ou o servidor não sabe.</param>
/// <param name="liveTools">As ferramentas que dependem do que a pessoa liberou no Spock (as leituras de nuvem): são recalculadas a
/// cada tools/list, e a IDE é avisada (notifications/tools/list_changed) quando a lista muda no meio da sessão.</param>
/// <param name="watchInterval">De quanto em quanto tempo o servidor confere se a lista viva ou os resources mudaram; só vale com liveTools ou resources.</param>
/// <param name="resources">Pacotes de contexto anexáveis (spock://…/context); a IDE é avisada (notifications/resources/list_changed) quando o contextVersion muda.</param>
/// <param name="limits">Limite de taxa por ferramenta e prazo global por chamada; sem valor, vale McpLimits.Default.</param>
/// <param name="time">O relógio do limite e do prazo; os testes passam um falso.</param>
/// <param name="onCall">Avisado depois de cada chamada de ferramenta (nome e cliente): é o sinal de vida de quem trabalha na pasta de uma tarefa. Falha aqui nunca afeta a resposta.</param>
public sealed partial class McpDispatcher(string version, IReadOnlyList<McpTool> tools, IAuditLog? audit = null, Func<string?>? currentProject = null,
    Func<IReadOnlyList<McpTool>>? liveTools = null, TimeSpan? watchInterval = null, IMcpResources? resources = null, McpConnection? connection = null,
    McpLimits? limits = null, TimeProvider? time = null, bool newProjectOnly = false, Action<string, string?>? onCall = null)
{
    private readonly McpLimits callLimits = limits ?? McpLimits.Default;
    private readonly McpRateLimiter rateLimiter = new(limits ?? McpLimits.Default, time ?? TimeProvider.System);
    private readonly TimeProvider clockSource = time ?? TimeProvider.System;

    public const string ServerName = "spock-studio";
    public const string ErrorCodeMeta = "spock/errorCode";
    public const string WarningCodeMeta = "spock/warningCode";
    public const string ContractVersionMeta = "spock/contractVersion";
    public static readonly TimeSpan DefaultWatchInterval = TimeSpan.FromSeconds(5);

    // Assinaturas que a IDE já viu; nulas até o primeiro list (antes disso não há o que invalidar).
    private string? announcedTools;
    private string? announcedResources;
    private IReadOnlyList<McpTool> lastLive = [];
    // Tudo o que já foi oferecido nesta sessão: uma leitura que a pessoa tirou depois ainda chega à ferramenta, que a recusa com
    // POLICY_DENIED e deixa o ide.denied, em vez de sumir como se nunca tivesse existido.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, McpTool> everOffered = new(StringComparer.Ordinal);

    public string Version => version;

    // Sai do McpToolGuide, a mesma fonte do bloco que o Harness grava nos arquivos da equipe.
    public string Instructions { get; } = newProjectOnly ? NewProjectMode.Instructions() : McpToolGuide.ServerInstructions();

    public bool HasLiveTools => liveTools is not null;
    public bool HasResources => resources is not null;
    public TimeSpan WatchInterval => watchInterval ?? DefaultWatchInterval;

    // A lista fixa, mais a viva de agora. Quem pede a lista passa a ser quem a IDE conhece: o que mudar depois é avisado.
    // Nomes antigos (sem spock_) aparecem como alias na mesma lista, por uma versão.
    public IReadOnlyList<McpTool> ListTools()
    {
        var live = Live();
        Interlocked.Exchange(ref announcedTools, Signature(live));
        var listed = ExpandAliases([.. tools, .. live]);
        foreach (var tool in listed) everOffered[tool.Info.Name] = tool;
        return listed;
    }

    public IReadOnlyList<McpResourceEntry> ListResources()
    {
        var listed = SafeResources(() => resources!.List(), []);
        Interlocked.Exchange(ref announcedResources, SafeResources(() => resources!.Signature(), ""));
        return listed;
    }

    // Verdadeiro uma vez por mudança, depois de a IDE ter lido a lista: é quando o vigia deve avisá-la.
    public bool ToolsChanged()
    {
        if (liveTools is null || Volatile.Read(ref announcedTools) is null) return false;
        var signature = Signature(Live());
        return Interlocked.Exchange(ref announcedTools, signature) != signature;
    }

    public bool ResourcesChanged()
    {
        if (resources is null || Volatile.Read(ref announcedResources) is null) return false;
        var signature = SafeResources(() => resources.Signature(), Volatile.Read(ref announcedResources) ?? "");
        return Interlocked.Exchange(ref announcedResources, signature) != signature;
    }

    private IReadOnlyList<McpTool> Live()
    {
        if (liveTools is null) return [];
        try
        {
            var live = liveTools();
            foreach (var tool in ExpandAliases(live)) everOffered[tool.Info.Name] = tool;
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

    public async ValueTask<McpResourceContent> ReadResourceAsync(string? uri, string? client, CancellationToken ct)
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
            return read.Content;
        }
        catch (McpToolException ex)
        {
            errorCode = ex.Code;
            throw new McpInvalidParamsException($"[{ex.Code}] {ex.Message}");
        }
        catch (EngineException ex)
        {
            errorCode = ex.Code;
            throw new McpInvalidParamsException($"[{ex.Code}] {ex.Message}");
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

    private static IReadOnlyList<McpTool> ExpandAliases(IReadOnlyList<McpTool> source)
    {
        var listed = new List<McpTool>(source.Count + 8);
        foreach (var tool in source)
        {
            listed.Add(tool);
            if (tool.Info.Aliases is not { Count: > 0 } aliases) continue;
            foreach (var alias in aliases)
            {
                if (string.IsNullOrWhiteSpace(alias) || alias == tool.Info.Name) continue;
                listed.Add(tool.Reply is { } reply
                    ? McpTool.Structured(tool.Info with { Name = alias, Aliases = null }, reply)
                    : new McpTool(tool.Info with { Name = alias, Aliases = null }, tool.Call));
            }
        }
        return listed;
    }

    private static bool Matches(McpToolInfo info, string name) =>
        info.Name == name || (info.Aliases is { Count: > 0 } aliases && aliases.Contains(name, StringComparer.Ordinal));

    private McpTool? Find(string? name)
    {
        if (name is null) return null;
        var tool = tools.FirstOrDefault(item => Matches(item.Info, name));
        if (tool is not null) return tool;
        if (newProjectOnly && NewProjectMode.Refuse(name) is { } refused) return refused;
        if (liveTools is null) return everOffered.GetValueOrDefault(name);
        // Relê a lista viva: uma leitura liberada agora já pode ser chamada, mesmo que a IDE ainda não tenha relido a lista.
        Live();
        return everOffered.GetValueOrDefault(name);
    }

    public async ValueTask<McpToolOutcome> CallAsync(string? name, JsonObject arguments, string? client, CancellationToken ct)
    {
        connection?.Remember(client);
        var tool = Find(name) ?? throw new McpInvalidParamsException($"Ferramenta desconhecida: {name}.");

        string text;
        JsonObject? structured = null;
        string? errorCode = null;
        string? warningCode = null;
        // O prazo global vale para toda ferramenta, inclusive as que ignoram o token: passado o prazo o token é cancelado e a chamada
        // volta como TIMEOUT sem esperar a ferramenta, que termina (ou não) por conta própria.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var call = new McpCall(arguments, client, deadline.Token);
        var clock = Stopwatch.StartNew();
        var recorded = name ?? tool.Info.Name;
        // Recusa por taxa antes de qualquer leitura: a ferramenta nem é chamada. A mensagem diz só a ferramenta, o limite e a espera.
        if (rateLimiter.TryAcquire(tool.Info.Name) is var wait and > 0)
        {
            var refused = $"Muitas chamadas de {tool.Info.Name} em pouco tempo (limite de {callLimits.CallsPerWindow} por {(int)callLimits.Window.TotalSeconds} s). Espere {wait} s e chame de novo.";
            RecordRateLimit(recorded, call, wait);
            return new McpToolOutcome(SecretScanner.RedactLines($"[{McpErrorCodes.RateLimited}] {refused}"), null, McpErrorCodes.RateLimited, null);
        }
        try
        {
            if (tool.Reply is { } reply)
            {
                var answered = await WithinDeadline(reply(call), deadline, ct);
                (text, structured, warningCode) = (answered.Text, answered.Structured, answered.WarningCode);
            }
            else text = await WithinDeadline(tool.Call(call), deadline, ct);
        }
        catch (McpToolException ex)
        {
            (text, errorCode) = (ex.Message, ex.Code);
        }
        catch (EngineException ex)
        {
            (text, errorCode) = (ex.Message, ex.Code);
        }
        // Um tempo que estourou dentro de uma leitura (o cliente HTTP do runtime de IA, por exemplo) chega como cancelamento sem que a IDE tenha
        // cancelado nada: sem este caso o SDK devolvia "An error occurred invoking", sem código. Cancelamento pedido pela IDE segue como estava.
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            (text, errorCode) = ("A leitura demorou mais do que o Spock espera e foi interrompida. Chame de novo; se repetir, use spock_search_project ou um foco menor.", McpErrorCodes.Timeout);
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
        // O nome pedido (canônico ou alias) é o que entra na trilha, para a IDE antiga continuar reconhecível.
        if (errorCode is not null && McpErrorCodes.IsDenial(errorCode)) RecordDenial(recorded, call, errorCode, clock.ElapsedMilliseconds);
        else if (tool.Info.ServerAudits) RecordCall(recorded, call, errorCode, clock.ElapsedMilliseconds);
        Notify(tool.Info.Name, client);
        return new McpToolOutcome(
            SecretScanner.RedactLines(errorCode is null ? text : $"[{errorCode}] {text}"),
            structured is null || errorCode is not null ? null : Redact(structured),
            errorCode,
            errorCode is null ? warningCode : null);
    }

    private void Notify(string tool, string? client)
    {
        if (onCall is null) return;
        try
        {
            onCall(tool, client);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // O sinal de vida é um favor ao acompanhamento da tarefa: perdê-lo nunca pode custar a resposta da IDE.
        }
    }

    private async Task<T> WithinDeadline<T>(Task<T> running, CancellationTokenSource deadline, CancellationToken ct)
    {
        using var stopTimer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var timer = Task.Delay(callLimits.CallTimeout, clockSource, stopTimer.Token);
        if (await Task.WhenAny(running, timer) == running)
        {
            await stopTimer.CancelAsync();
            return await running;
        }
        // Se foi a IDE que cancelou, o timer lança aqui e o cancelamento segue como estava.
        await timer;
        await deadline.CancelAsync();
        _ = running.ContinueWith(late => late.Exception, TaskContinuationOptions.OnlyOnFaulted);
        throw new OperationCanceledException(deadline.Token);
    }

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

    // Sem conteúdo: só a ferramenta, o cliente, o projeto quando se sabe e a espera pedida. Vai como recusa, para o diagnóstico contar o laço.
    private void RecordRateLimit(string tool, McpCall call, int waitSeconds)
    {
        if (audit is null) return;
        var detail = new JsonObject
        {
            ["tool"] = tool,
            ["outcome"] = "refused",
            ["errorCode"] = McpErrorCodes.RateLimited,
            ["retryAfterSeconds"] = waitSeconds
        };
        if (CurrentProject() is { } projectId) detail["projectId"] = projectId;
        if (call.Client is not null) detail["client"] = call.Client;
        audit.Record(AuditActions.IdeContextRead, detail);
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

    // Vai para a trilha de auditoria: só o que parece um nome de programa, curto. É o que o cliente diz de si, não uma
    // identidade conferida.
    public static string? ClientName(string? name)
    {
        var trimmed = name?.Trim();
        return trimmed is { Length: > 0 and <= 60 } && ClientPattern().IsMatch(trimmed) ? trimmed : null;
    }

    [GeneratedRegex(@"^[\p{L}\p{N}][\p{L}\p{N} ._\-]*$")]
    private static partial Regex ClientPattern();
}
