using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Pipeline;

/// <summary>O que o Spock escreveu no card do provedor ao iniciar a análise. <see cref="Reason"/> só vem quando algo não saiu, sem texto do provedor.</summary>
/// <param name="State"><c>done</c> (comentou e, se havia como, moveu), <c>partial</c> (um dos dois passos falhou) ou <c>failed</c> (nada foi escrito).</param>
/// <param name="Status">O nome do status para o qual o card foi movido; nulo quando já estava em andamento ou o fluxo não tem transição direta.</param>
public sealed record TrackerUpdate(string State, bool Commented, string? Status, string? Reason)
{
    public const string Done = "done";
    public const string Partial = "partial";
    public const string Failed = "failed";
}

/// <summary>
/// Mantém o card do provedor acompanhando a tarefa: ao iniciar a análise, comenta que o Spock começou e move o card para "em andamento".
/// Escreve num provedor compartilhado, então só age em vínculo que a pessoa ligou (<see cref="ContextualizationPolicy.TrackProgress"/>,
/// desligada por padrão), só na tarefa do projeto vinculado e nunca desfaz progresso. Uma falha aqui nunca derruba o pedido do usuário.
/// </summary>
public sealed class TaskProgressTracker(ProjectIntegrationService projects, ConnectionService connections, ConnectorRegistry connectors)
{
    private static readonly IReadOnlyList<RichBlock> StartedComment =
    [
        RichBlock.Para("O Spock iniciou a análise desta tarefa."),
        RichBlock.Para("Este comentário e a mudança de status foram feitos automaticamente pelo Spock; o andamento da entrega fica no ciclo da tarefa, no Spock.")
    ];

    /// <summary>Nulo quando nada se aplica: nenhum vínculo ligado a esta tarefa, ou o provedor não escreve.</summary>
    public async Task<TrackerUpdate?> AnnounceStartAsync(string projectId, string key, CancellationToken ct)
    {
        var link = projects.List(projectId).FirstOrDefault(candidate =>
            candidate.Policy.TrackProgress
            && candidate.Scope.DataKinds.Contains(DataKinds.Issues)
            && key.StartsWith(candidate.Scope.Resource + "-", StringComparison.OrdinalIgnoreCase));
        if (link is null || connectors.Find(link.Provider) is not IIssuePublisher publisher) return null;

        var connection = connections.List().FirstOrDefault(candidate => candidate.Id == link.ConnectionId);
        if (connection is null) return Failed("A conexão deste vínculo não existe mais.");
        var ability = publisher.Ability(connection.Settings);
        if (!ability.Allowed) return Failed(ability.Reason ?? "Esta conexão não escreve.");

        ConnectorAccess access;
        try
        {
            access = await connections.AccessForAsync(connection, ct);
        }
        catch (EngineException ex)
        {
            return Failed(ex.Message);
        }

        var commented = false;
        string? status = null;
        var reasons = new List<string>();
        try
        {
            await publisher.AddCommentAsync(access, key, StartedComment, ct);
            commented = true;
        }
        catch (EngineException ex)
        {
            reasons.Add($"Comentário: {ex.Message}");
        }

        try
        {
            status = await publisher.StartWorkAsync(access, key, ct);
        }
        catch (EngineException ex)
        {
            reasons.Add($"Status: {ex.Message}");
        }

        var state = reasons.Count == 0 ? TrackerUpdate.Done : commented || status is not null ? TrackerUpdate.Partial : TrackerUpdate.Failed;
        return new TrackerUpdate(state, commented, status, reasons.Count == 0 ? null : string.Join(" ", reasons));
    }

    private static TrackerUpdate Failed(string reason) => new(TrackerUpdate.Failed, false, null, reason);
}
