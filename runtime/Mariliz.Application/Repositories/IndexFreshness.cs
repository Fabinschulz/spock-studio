using Mariliz.Application.Engineering;

namespace Mariliz.Application.Repositories;

public static class IndexStates
{
    /// <summary>O índice leu exatamente o commit-base.</summary>
    public const string Current = "current";
    /// <summary>O índice leu um commit anterior: a base andou e o que ele sabe pode estar velho.</summary>
    public const string Behind = "behind";
    /// <summary>O índice leu um commit que a base ainda não tem (por exemplo, outra branch em andamento).</summary>
    public const string Ahead = "ahead";
    /// <summary>O commit do índice e a base seguiram caminhos diferentes a partir de um ancestral comum.</summary>
    public const string Diverged = "diverged";
    /// <summary>O commit do índice não existe neste repositório: é de outro repositório ou de um histórico reescrito.</summary>
    public const string Unrelated = "unrelated";
    /// <summary>Não há como comparar: o índice não registrou o commit, ou a base é desconhecida.</summary>
    public const string Unknown = "unknown";
}

/// <param name="IndexedCommit">O commit que o índice do projeto leu por último; nulo se ele não registrou.</param>
/// <param name="BaseCommit">O commit da base do ambiente, ou o commit aberto do projeto.</param>
/// <param name="CommitsBehind">Só em <c>behind</c>: quantos commits a base tem a mais que o índice.</param>
public sealed record IndexFreshness(string State, string? IndexedCommit, string? BaseCommit, int? CommitsBehind, string Message)
{
    /// <summary>Só <c>current</c> deixa o agente confiar no índice sem conferir o arquivo.</summary>
    public bool Trustworthy => State == IndexStates.Current;
}

/// <summary>
/// Compara o commit que o índice do projeto leu por último com o commit-base de uma tarefa. Só lê: o git responde por
/// <c>merge-base --is-ancestor</c> e <c>rev-list --count</c>, e o índice por um arquivo da pasta de dados. Nunca reindexa, e
/// nunca dá o índice de um commit ou repositório como se fosse o de outro: sem prova de que é o mesmo, o estado é outro que
/// não <c>current</c>.
/// </summary>
public sealed class IndexFreshnessChecker(IKnowledgeScanStore? scans, GitExecutor git)
{
    public async Task<IndexFreshness> CheckAsync(string projectId, string root, string? baseCommit, CancellationToken ct)
    {
        var indexed = scans?.ReadScan(projectId)?.Head;
        if (scans is null || indexed is null)
            return Unknown(null, baseCommit, "O índice do projeto ainda não registrou de qual commit leu; não dá para saber se está atual.");
        if (baseCommit is null)
            return Unknown(indexed, null, "A base da tarefa não tem commit conhecido; não dá para comparar com o índice.");
        // O valor vem de um arquivo: só um identificador de commit chega ao git, nunca algo que ele leia como opção.
        if (!IsCommit(indexed) || !IsCommit(baseCommit))
            return Unknown(null, null, "O registro do índice não traz um commit válido; não dá para comparar.");
        if (string.Equals(indexed, baseCommit, StringComparison.OrdinalIgnoreCase))
            return new IndexFreshness(IndexStates.Current, indexed, baseCommit, null, "O índice leu o mesmo commit da base.");

        if (!await git.SucceedsAsync(["cat-file", "-e", $"{indexed}^{{commit}}"], root, ct))
            return new IndexFreshness(IndexStates.Unrelated, indexed, baseCommit, null,
                "O commit que o índice leu não existe neste repositório: o índice é de outro repositório ou de um histórico reescrito. Não use o contexto dele.");

        if (await IsAncestorAsync(indexed, baseCommit, root, ct) is true)
        {
            var count = int.TryParse(await git.TextAsync(["rev-list", "--count", $"{indexed}..{baseCommit}"], root, ct), out var behind) ? behind : (int?)null;
            return new IndexFreshness(IndexStates.Behind, indexed, baseCommit, count,
                count is { } n
                    ? $"O índice está {n} commit{(n == 1 ? "" : "s")} atrás da base. Confira o arquivo antes de confiar no que ele diz."
                    : "O índice está atrás da base. Confira o arquivo antes de confiar no que ele diz.");
        }
        if (await IsAncestorAsync(baseCommit, indexed, root, ct) is true)
            return new IndexFreshness(IndexStates.Ahead, indexed, baseCommit, null,
                "O índice leu um commit que a base ainda não tem (outra branch em andamento). O que ele diz pode não existir na base.");
        return new IndexFreshness(IndexStates.Diverged, indexed, baseCommit, null,
            "O índice e a base seguiram caminhos diferentes. Confira o arquivo antes de confiar no que o índice diz.");
    }

    private static bool IsCommit(string value) => value.Length is 40 or 64 && value.All(Uri.IsHexDigit);

    private static IndexFreshness Unknown(string? indexed, string? baseCommit, string message) =>
        new(IndexStates.Unknown, indexed, baseCommit, null, message);

    // 0: é ancestral; 1: não é; qualquer outro código: o git não soube responder.
    private async Task<bool?> IsAncestorAsync(string ancestor, string descendant, string root, CancellationToken ct)
    {
        var result = await git.RunAsync(["merge-base", "--is-ancestor", ancestor, descendant], root, ct);
        return result.ExitCode switch { 0 => true, 1 => false, _ => null };
    }
}
