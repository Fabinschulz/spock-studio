using Mariliz.Application.Execution;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality.Delivery;

public sealed record DeliveryFreshness(string State, string? ReviewedTree, string? CurrentTree, string Message);

/// <param name="Changes">O diff que acabou de ser lido, só quando é o que a revisão leu; nulo quando a pasta mudou, quando não deu para ler ou quando a revisão não é da pasta de trabalho.</param>
public sealed record DeliveryFreshnessReading(DeliveryFreshness Freshness, ChangeSet? Changes);

/// <summary>
/// As leituras do git de que o frescor precisa. Só <paramref name="WorkingTree"/> é obrigatória: sem as outras duas, o frescor é o de antes
/// (só a pasta de trabalho de agora contra a que a revisão leu, e a revisão de branch não se compara com nada).
/// </summary>
/// <param name="WorkingTreeSince">A pasta de trabalho contra um commit de partida (o que mudou desde ele, já commitado ou não).</param>
/// <param name="Branch">O diff de uma branch contra a base (raiz, base, cabeça).</param>
public sealed record FreshnessReaders(
    Func<string, CancellationToken, Task<ChangeSet>> WorkingTree,
    Func<string, string, CancellationToken, Task<ChangeSet>>? WorkingTreeSince = null,
    Func<string, string, string?, CancellationToken, Task<ChangeSet>>? Branch = null)
{
    public static FreshnessReaders Of(GitChangeReader git) =>
        new(git.ReadWorkingTreeAsync, git.ReadWorkingTreeSinceAsync, (root, baseRef, head, ct) => git.ReadBranchAsync(root, baseRef, head, ct));
}

/// <summary>
/// A pasta de trabalho de agora contra a que a revisão leu. Falha de leitura ou revisão sem identidade nunca viram "fresca".
/// É o que <c>spock_delivery_check</c> usa, e a avaliação final lê o mesmo, para as duas dizerem a mesma coisa.
/// O commit não torna uma revisão velha por si só: o que vale é o conteúdo. Uma revisão feita antes do commit continua fresca depois dele se o
/// diff for o mesmo (comparado pelo hash do conteúdo, <see cref="TreeIdentity.ContentOf"/>); mudança real depois da revisão, commitada ou não, a torna velha.
/// </summary>
public static class DeliveryFreshnessReader
{
    public static Task<DeliveryFreshnessReading> ReadAsync(string? root, ReviewRecord review, Func<string, CancellationToken, Task<ChangeSet>>? readWorkingTree, CancellationToken ct) =>
        ReadAsync(root, review, readWorkingTree is null ? null : new FreshnessReaders(readWorkingTree), ct);

    public static async Task<DeliveryFreshnessReading> ReadAsync(string? root, ReviewRecord review, FreshnessReaders? readers, CancellationToken ct)
    {
        if (review.Mode == ReviewModes.Branch && review.ContentId is not null && review.Base is not null && readers?.Branch is not null && root is not null)
            return await ReadBranchAsync(root, review, readers, ct);
        if (review.Mode != ReviewModes.WorkingTree)
            return new(new(DeliveryFreshnessValues.NotApplicable, review.TreeId, null, "A revisão é de ramo ou de commit: não se compara com a pasta de trabalho de agora."), null);
        if (review.TreeId is null)
            return new(new(DeliveryFreshnessValues.Unknown, null, null, "Esta revisão não guardou a identidade da pasta de trabalho (é anterior a esse registro): não dá para saber se ela mudou. Chame spock_review_changes para renovar."), null);
        if (readers is null || root is null)
            return new(new(DeliveryFreshnessValues.Unknown, review.TreeId, null, "Não foi possível ler a pasta de trabalho agora: não dá para saber se ela mudou depois da revisão."), null);

        ChangeSet changes;
        try
        {
            changes = await readers.WorkingTree(root, ct);
        }
        catch (EngineException ex)
        {
            return new(new(DeliveryFreshnessValues.Unknown, review.TreeId, null, $"Não foi possível ler a pasta de trabalho agora ({ex.Message}): não dá para saber se ela mudou depois da revisão."), null);
        }

        var current = TreeIdentity.Of(changes);
        if (current == review.TreeId)
            return new(new(DeliveryFreshnessValues.Fresh, review.TreeId, current, "A pasta de trabalho é a mesma que a revisão leu."), changes);

        // O HEAD andou: o que foi revisado pode ter sido commitado. O que decide é o conteúdo, lido contra o commit em que a revisão partiu.
        if (review.ContentId is not null && review.HeadCommit is { } reviewedHead && changes.HeadCommit is { } head && head != reviewedHead && readers.WorkingTreeSince is not null)
        {
            try
            {
                var since = await readers.WorkingTreeSince(root, reviewedHead, ct);
                var content = TreeIdentity.ContentOf(since);
                if (content == review.ContentId)
                    return new(new(DeliveryFreshnessValues.Fresh, review.ContentId, content,
                        "O conteúdo é o mesmo que a revisão leu: o que ela revisou foi commitado depois, sem nenhuma alteração além disso."), since);
            }
            catch (EngineException)
            {
                // O commit de partida não existe mais (a história foi reescrita) ou o git falhou: cai na resposta de antes, que é a segura.
            }
        }

        return new(new(DeliveryFreshnessValues.Stale, review.TreeId, current,
            "A pasta de trabalho mudou depois desta revisão: o que está abaixo não vale para o código de agora. Chame spock_review_changes e confira de novo antes de dizer que terminou."), null);
    }

    // A revisão da branch (a de uma pasta limpa, depois do commit): vale enquanto o diff da branch contra a mesma base for o mesmo e nada novo estiver fora de commit.
    private static async Task<DeliveryFreshnessReading> ReadBranchAsync(string root, ReviewRecord review, FreshnessReaders readers, CancellationToken ct)
    {
        ChangeSet branch;
        ChangeSet working;
        try
        {
            branch = await readers.Branch!(root, review.Base!, review.Head, ct);
            working = await readers.WorkingTree(root, ct);
        }
        catch (EngineException ex)
        {
            return new(new(DeliveryFreshnessValues.Unknown, review.ContentId, null, $"Não foi possível ler a branch agora ({ex.Message}): não dá para saber se ela mudou depois da revisão."), null);
        }

        var content = TreeIdentity.ContentOf(branch);
        if (content != review.ContentId)
            return new(new(DeliveryFreshnessValues.Stale, review.ContentId, content,
                "A branch mudou depois desta revisão: o que está abaixo não vale para o código de agora. Chame spock_review_changes e confira de novo antes de dizer que terminou."), null);
        if (working.Files.Count > 0 || working.Conflicts.Count > 0)
            return new(new(DeliveryFreshnessValues.Stale, review.ContentId, content,
                "Há alterações fora de commit depois da revisão da branch: elas não foram revisadas. Chame spock_review_changes e confira de novo antes de dizer que terminou."), null);
        return new(new(DeliveryFreshnessValues.Fresh, review.ContentId, content, "A branch tem o mesmo conteúdo que a revisão leu, e não há alteração fora de commit."), branch);
    }
}
