using System.Text.Json.Nodes;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Management.Investigation;

// Arquivo do projeto nunca entra; as decisões (mais recentes primeiro) vêm antes dos itens. O texto de cada documento fica no índice
// do projeto, o mesmo da busca de engenharia: a investigação já teve um índice só dela, com a cópia das mesmas decisões e itens, e as
// duas cópias podiam discordar. O pedido leva só o caminho e o hash do que esta investigação pode ler do índice.
internal sealed class InvestigationMemory(DecisionMemory? memory, IntegrationHub hub, string? indexRoot, KnowledgeRefreshService? refresh,
    Registry.ApprovedKnowledgeMemory? approved = null, Registry.SharedKnowledgeMemory? shared = null)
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
        // As decisões vêm antes: são o que a equipe registrou como decisão. Depois o conhecimento aprovado (a equipe), o de outros projetos da pessoa
        // (só com o consumo ligado, e nunca como convenção deste) e, por último, os itens das integrações, escritos por terceiros.
        var candidates = (memory?.Documents(projectId) ?? [])
            .Concat(approved?.Documents(projectId) ?? [])
            .Concat(shared?.Documents(projectId) ?? [])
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

    // A trilha de leitura do que veio de outro projeto: só os trechos que a investigação trouxe e o motor reconhece como seus.
    public void RecordSharedReads(string projectId, JsonNode? retrieved, IReadOnlyList<MemoryDocument> documents)
    {
        if (shared is null || retrieved is not JsonArray array) return;
        var known = documents.Select(document => document.Path).ToHashSet(StringComparer.Ordinal);
        shared.RecordReads(projectId, array.OfType<JsonObject>().Select(item => item["path"]?.GetValue<string>() ?? "")
            .Where(path => path.StartsWith(Registry.SharedKnowledgeMemory.Prefix, StringComparison.Ordinal) && known.Contains(path)));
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
        try
        {
            // Pelo caminho rápido: a investigação tem pouco tempo, e a conferência completa já roda quando o projeto abre. Em segundo
            // plano: a atualização que não coube na espera continua, e a próxima investigação acha o índice mais perto de em dia.
            state = await refresh.StartDetached(projectId, KnowledgeRefreshMode.Fast).WaitAsync(refreshBudget, ct);
            complete = state.Pending == 0;
        }
        catch (Exception ex) when (ex is EngineException or IOException or UnauthorizedAccessException or TimeoutException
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
