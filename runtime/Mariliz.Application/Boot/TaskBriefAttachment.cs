using Mariliz.Application.Execution;
using Mariliz.Application.Mcp;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Boot;

/// <summary>
/// Quando anexar o brief da tarefa ao Boot: o mesmo critério do MCP (<c>spock_boot</c>) e do protocolo da interface.
/// Pedido de mudança ou investigação que não foi respondido por leitura; escolha explícita por <c>capabilityId</c> e
/// pedido sem verbo de trabalho ficam sem brief. O brief é complemento: falha de leitura vira limitação, não derruba o Boot.
/// </summary>
public static class TaskBriefAttachment
{
    public static async Task<TaskBrief?> TryComposeAsync(
        TaskBriefReader? reader,
        WorkspaceAuthorizer authorizer,
        string projectId,
        BootRecord record,
        string? capabilityId,
        CancellationToken ct)
    {
        if (reader is null || capabilityId is not null || record.Request is null) return null;
        if (record.Result is null or { Outcome: BootOutcomes.Answered or BootOutcomes.Prepared }) return null;
        if (TaskSignalReader.Read(record.Request).Kind == TaskKinds.Other) return null;
        try
        {
            return await reader.ComposeAsync(authorizer, projectId, record.Request, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var code = ex is EngineException engine ? engine.Code : McpErrorCodes.Internal;
            return TaskBriefComposer.Compose(record.Request, new TaskBriefSources([], null, [],
                [$"[{code}] Falha ao reunir o contexto do brief ({ex.GetType().Name}): o plano vale só pelos sinais do pedido."]));
        }
    }
}
