using Mariliz.Application.Engineering;
using Mariliz.Core.Text;

namespace Mariliz.Application.Context;

// Ver docs/project-brain/README.md §4.7: o pacote reaproveitado enquanto nada do que o define mudou, e o registro do que foi entregue.
// O critério de reaproveitamento é o mesmo que os resources do MCP usam para avisar a IDE: o contextVersion.
public sealed partial class ContextEngine
{
    /// <param name="Budget">Já conferido por <see cref="Check"/>.</param>
    /// <param name="Focus">Já normalizado; nulo sem foco.</param>
    /// <param name="Question">O texto da pergunta já conferido (<see cref="ContextQuestions.Normalize"/>); nulo sem pergunta.</param>
    /// <param name="BudgetNote">Por que o orçamento pedido foi reduzido ao teto do canal; nulo quando valeu o pedido.</param>
    /// <param name="Role">Quem usa o pacote; só as intenções compostas (development, investigation...) filtram por ele.</param>
    /// <param name="Task">A execução e a tarefa a que a entrega serve; só vai para o registro.</param>
    private sealed record PackageRequest(string ProjectId, string Intent, int Budget, ContextConsumer Consumer, ContextDestination Destination,
        ContextFocusInput.Parsed? Focus, string? Question = null, string? BudgetNote = null, ContextRole Role = ContextRole.Implementer,
        ContextTaskRef? Task = null)
    {
        public string Kind => ContextQuestions.Classify(Question);
    }

    /// <summary>
    /// O <c>contextVersion</c> que o pacote desta intenção (sem foco) teria agora. Não compõe, não conta tokens e não registra: é para quem só quer
    /// saber se o contexto mudou (o vigia dos resources do MCP, o diagnóstico da IDE, a revisão).
    /// </summary>
    public string VersionOf(string projectId, string intent = ContextIntents.Bootstrap) =>
        Read(new PackageRequest(projectId, intent, Check(projectId, intent, null, ContextDestination.None).Budget, ContextConsumer.Ide, ContextDestination.None, null)).Version;

    /// <summary>
    /// O que muda quando o conteúdo do índice muda: o resumo das fontes e o quanto delas já entrou. A data da conferência fica de fora, porque
    /// conferir sem achar mudança não troca o que a busca devolve.
    /// </summary>
    internal static string? IndexGeneration(KnowledgeRefreshState? state) => state is null
        ? null
        : "idx-" + Hashing.Sha256($"{state.Digest}|{state.Last.Documents}|{state.Last.Chunks}|{state.Last.Pending}")[..12];

    private static ContextPackageCache.Key KeyOf(PackageRequest request) =>
        new(request.ProjectId, request.Intent, request.Budget, request.Consumer, request.Focus is null ? null : FocusKey(request.Focus), request.Question, request.Role);

    private ContextPackage? Reused(Reading reading)
    {
        if (cache?.Find(KeyOf(reading.Request), reading.Version, IndexGeneration(reading.Index), reading.Now) is not { } package) return null;
        Record(reading, package, reused: true);
        return package;
    }

    private ContextPackage Delivered(Reading reading, FocusResolution? focus, ArchitectureMap? map = null)
    {
        var draft = Draft(reading, focus, map);
        var package = Fit(reading, draft, focus?.Info);
        if (draft.Complete) cache?.Store(KeyOf(reading.Request), package, IndexGeneration(reading.Index));
        Record(reading, package, reused: false);
        return package;
    }

    private void Record(Reading reading, ContextPackage package, bool reused)
    {
        var request = reading.Request;
        if (deliveries is null || request.Destination.Channel == ContextChannels.None) return;
        try
        {
            deliveries.Append(ContextDeliveryRecord.Of(package, request.Destination, request.Consumer, IndexGeneration(reading.Index), reading.Now, reused,
                request.Role, request.Task));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // O registro não pode derrubar a entrega que ele registra.
            return;
        }
        ContextDeliveryRetention.PruneIfNeeded(deliveries, request.ProjectId);
    }
}
