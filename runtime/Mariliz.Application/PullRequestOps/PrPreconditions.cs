using Mariliz.Application.Integrations;

namespace Mariliz.Application.PullRequestOps;

/// <summary>As pré-condições de uma operação de pull request, avaliadas a partir dos fatos que o provedor devolveu. Funções puras: a revisão e a confirmação chegam ao mesmo resultado para os mesmos fatos.</summary>
internal static class PrPreconditions
{
    internal static async Task<PrPrecondition> BranchPrecondition(IPullRequestProvider provider, ConnectorAccess access, string repository, string branch, string id, string label, CancellationToken ct) =>
        await provider.BranchExistsAsync(access, repository, branch, ct)
            ? Ok(id, label, $"A branch {branch} existe no provedor.")
            : Blocked(id, label, $"A branch {branch} não existe no provedor: envie-a (push) antes.");

    internal static PrPrecondition WritePermission(RepositoryFacts repo) => repo.WriteAccess switch
    {
        "granted" => Ok("permission", "Permissão da conta", $"A conta {repo.ViewerLogin} pode escrever neste repositório."),
        "unknown" => Ok("permission", "Permissão da conta", "O provedor não informa a permissão da conta; ele confirma ao enviar."),
        "scope_missing" => Blocked("permission", "Permissão da conta", "O token clássico não tem o escopo «repo»: crie outro com escrita em pull requests."),
        _ => Blocked("permission", "Permissão da conta", $"A conta {repo.ViewerLogin} não tem permissão de escrita neste repositório.")
    };

    internal static PrPrecondition MergeableState(PullFacts pull) => pull.MergeableState switch
    {
        "clean" or "has_hooks" or "unstable" => Ok("mergeable", "Sem conflito", "O provedor considera o pull request mesclável."),
        "dirty" => Blocked("mergeable", "Sem conflito", "Há conflito com a branch de destino: resolva-o antes."),
        "blocked" => Blocked("mergeable", "Sem conflito", "A proteção do branch ainda exige algo (aprovação ou checks). O Spock não contorna proteções."),
        "draft" => Blocked("mergeable", "Sem conflito", "O pull request é um rascunho."),
        "behind" => Pending("mergeable", "Sem conflito", "A branch está atrás da base: atualize-a no provedor."),
        _ => Pending("mergeable", "Sem conflito", "O provedor ainda calcula se dá para mesclar. Tente de novo em instantes.")
    };

    internal static PrPrecondition ChecksPrecondition(PullGate gate)
    {
        if (!gate.ChecksRead) return Blocked("checks", "Checks passaram", "A credencial não deixa ler os checks: o Spock não mescla sem saber se passaram.");
        var failed = gate.Checks.Where(check => check.State == "failed").Select(check => check.Name).ToList();
        if (failed.Count > 0) return Blocked("checks", "Checks passaram", $"{failed.Count} check(s) falharam: {string.Join(", ", failed.Take(5).Select(PrInput.Clean))}.");
        var pending = gate.Checks.Where(check => check.State == "pending").Select(check => check.Name).ToList();
        if (pending.Count > 0) return Pending("checks", "Checks passaram", $"{pending.Count} check(s) ainda rodam: {string.Join(", ", pending.Take(5).Select(PrInput.Clean))}.");
        return Ok("checks", "Checks passaram", gate.Checks.Count == 0 ? "Nenhum check configurado neste commit." : $"{gate.Checks.Count} check(s) passaram.");
    }

    internal static PrPrecondition ReviewsPrecondition(PullGate gate)
    {
        var changes = gate.Reviews.Where(review => review.State == "CHANGES_REQUESTED").Select(review => review.Reviewer).ToList();
        if (changes.Count > 0) return Blocked("reviews", "Revisões", $"{string.Join(", ", changes.Select(PrInput.Clean))} pediu(ram) alterações e ainda não retirou(aram).");
        var approvals = gate.Reviews.Where(review => review.State == "APPROVED").Select(review => review.Reviewer).ToList();
        return Ok("reviews", "Revisões", approvals.Count == 0 ? "Nenhuma aprovação registrada no provedor." : $"Aprovado por {string.Join(", ", approvals.Select(PrInput.Clean))}.");
    }

    internal static string? ResolveMethod(string? asked, IReadOnlyList<string> allowed, out PrPrecondition condition)
    {
        var usable = allowed.Count == 0 ? PrMergeMethods.All : allowed;
        var method = asked ?? (usable.Contains(PrMergeMethods.Squash) ? PrMergeMethods.Squash : usable[0]);
        condition = usable.Contains(method)
            ? Ok("merge_method", "Método de merge", $"O repositório permite «{method}».")
            : Blocked("merge_method", "Método de merge", $"O repositório não permite «{method}». Permitidos: {string.Join(", ", usable)}.");
        return method;
    }

    internal static PrPrecondition Ok(string id, string label, string detail) => new(id, label, PrPreconditionStatus.Ok, detail);

    internal static PrPrecondition Pending(string id, string label, string detail) => new(id, label, PrPreconditionStatus.Pending, detail);

    internal static PrPrecondition Blocked(string id, string label, string detail) => new(id, label, PrPreconditionStatus.Blocked, detail);
}
