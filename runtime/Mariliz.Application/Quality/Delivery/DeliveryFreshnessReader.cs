using Mariliz.Application.Execution;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

public sealed record DeliveryFreshness(string State, string? ReviewedTree, string? CurrentTree, string Message);

/// <param name="Changes">O diff que acabou de ser lido, só quando é o que a revisão leu; nulo quando a pasta mudou, quando não deu para ler ou quando a revisão não é da pasta de trabalho.</param>
public sealed record DeliveryFreshnessReading(DeliveryFreshness Freshness, ChangeSet? Changes);

/// <summary>
/// A pasta de trabalho de agora contra a que a revisão leu (INT-06). Falha de leitura ou revisão sem identidade nunca viram "fresca".
/// É o que <c>spock_delivery_check</c> usa, e a avaliação final lê o mesmo, para as duas dizerem a mesma coisa.
/// </summary>
public static class DeliveryFreshnessReader
{
    public static async Task<DeliveryFreshnessReading> ReadAsync(string? root, ReviewRecord review, Func<string, CancellationToken, Task<ChangeSet>>? readWorkingTree, CancellationToken ct)
    {
        if (review.Mode != ReviewModes.WorkingTree)
            return new(new(DeliveryFreshnessValues.NotApplicable, review.TreeId, null, "A revisão é de ramo ou de commit: não se compara com a pasta de trabalho de agora."), null);
        if (review.TreeId is null)
            return new(new(DeliveryFreshnessValues.Unknown, null, null, "Esta revisão não guardou a identidade da pasta de trabalho (é anterior a esse registro): não dá para saber se ela mudou. Chame spock_review_changes para renovar."), null);
        if (readWorkingTree is null || root is null)
            return new(new(DeliveryFreshnessValues.Unknown, review.TreeId, null, "Não foi possível ler a pasta de trabalho agora: não dá para saber se ela mudou depois da revisão."), null);

        ChangeSet changes;
        try
        {
            changes = await readWorkingTree(root, ct);
        }
        catch (EngineException ex)
        {
            return new(new(DeliveryFreshnessValues.Unknown, review.TreeId, null, $"Não foi possível ler a pasta de trabalho agora ({ex.Message}): não dá para saber se ela mudou depois da revisão."), null);
        }

        var current = TreeIdentity.Of(changes);
        return current == review.TreeId
            ? new(new(DeliveryFreshnessValues.Fresh, review.TreeId, current, "A pasta de trabalho é a mesma que a revisão leu."), changes)
            : new(new(DeliveryFreshnessValues.Stale, review.TreeId, current,
                "A pasta de trabalho mudou depois desta revisão: o que está abaixo não vale para o código de agora. Chame spock_review_changes e confira de novo antes de dizer que terminou."), null);
    }
}
