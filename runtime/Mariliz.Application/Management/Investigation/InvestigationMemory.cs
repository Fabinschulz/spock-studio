using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Management.Investigation;

// Arquivo do projeto nunca entra; as decisões (mais recentes primeiro) vêm antes dos itens. O texto de cada documento fica no índice
// do projeto, o mesmo da busca de engenharia: a investigação já teve um índice só dela, com a cópia das mesmas decisões e itens, e as
// duas cópias podiam discordar. O pedido leva só o caminho e o hash do que esta investigação pode ler do índice.
internal sealed class InvestigationMemory(DecisionMemory? memory, IntegrationHub hub, string? indexRoot, KnowledgeRefreshService? refresh)
{
    public const string Unavailable = "INVESTIGATION_MEMORY_UNAVAILABLE";
    public const string Outdated = "INVESTIGATION_MEMORY_OUTDATED";

    private const int MaxDocuments = 1200;
    private const int MaxChars = 1_000_000;
    private const int MaxText = 4000;

    public IReadOnlyList<MemoryDocument> Documents(string projectId)
    {
        var documents = new List<MemoryDocument>();
        var chars = 0;
        var candidates = (memory?.Documents(projectId) ?? [])
            .Concat((hub.ExternalKnowledge?.Documents(projectId) ?? []).Select(item => new MemoryDocument(item.Path, item.Hash, item.Text)));
        foreach (var document in candidates)
        {
            var text = InvestigationWire.Clip(document.Text, MaxText);
            if (documents.Count >= MaxDocuments || chars + text.Length > MaxChars) break;
            if (text.Length == 0) continue;
            documents.Add(document with { Text = text });
            chars += text.Length;
        }
        return documents;
    }

    /// <summary>
    /// Deixa o índice do projeto em dia antes da busca e monta o pedido. A atualização tem um tempo curto: se não terminar ou falhar, a
    /// investigação segue com o índice que existe e diz isso; sem índice nenhum, segue sem a memória e também diz.
    /// </summary>
    public async Task<(JsonObject? Request, InvestigationLimitation? Limitation)> OpenAsync(
        string projectId, IReadOnlyList<MemoryDocument> documents, TimeSpan refreshBudget, CancellationToken ct)
    {
        if (indexRoot is null || documents.Count == 0) return (null, null);
        var request = InvestigationWire.MemoryRequest(indexRoot, documents);
        if (refresh is null) return (request, null);

        KnowledgeRefresh? state;
        var complete = false;
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(refreshBudget);
        // Fora desta thread: listar as fontes lê os arquivos do projeto sem ponto de cancelamento, e o tempo curto precisa valer também aí.
        // Pelo caminho rápido: a investigação tem pouco tempo, e a conferência completa já roda quando o projeto abre.
        var work = Task.Run(() => refresh.RefreshAsync(projectId, budget.Token, KnowledgeRefreshMode.Fast), CancellationToken.None);
        // Largada pelo tempo ou pelo cancelamento, a atualização para no próximo ponto de cancelamento e ninguém mais lê a falha dela.
        _ = work.ContinueWith(static abandoned => _ = abandoned.Exception, TaskContinuationOptions.OnlyOnFaulted);
        try
        {
            state = await work.WaitAsync(budget.Token);
            complete = state.Pending == 0;
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            state = refresh.Last(projectId);
        }

        if (state is null)
            return (null, new InvestigationLimitation(Unavailable,
                "A memória do projeto não foi consultada: o índice do projeto ainda não foi montado."));
        return complete
            ? (request, null)
            : (request, new InvestigationLimitation(Outdated,
                "O índice do projeto não foi atualizado por inteiro antes desta investigação: decisões e itens recentes podem ter ficado de fora da busca."));
    }
}
