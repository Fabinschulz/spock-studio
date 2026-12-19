using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.GitIgnore;

/// <param name="Stacks">As stacks que o Spock viu (ou que o plano do esqueleto vai criar).</param>
/// <param name="Added">As regras que o bloco passa a ter; vazio quando o estado é "ok" ou "blocked".</param>
/// <param name="Text">O arquivo inteiro como ficará, com o BOM do original quando havia; nulo quando nada será gravado.</param>
public sealed record GitIgnoreProposal(
    string State,
    string Message,
    IReadOnlyList<GitIgnoreStack> Stacks,
    IReadOnlyList<string> Added,
    string? Text);

/// <summary>Decide o que o .gitignore da raiz precisa para as stacks do projeto. Só lê; quem grava é o plano aprovado.</summary>
public static class GitIgnorePlanner
{
    public const string Path = ManagedScope.GitIgnore;
    private const int MaxListed = 8;

    /// <param name="plannedStacks">Stacks que ainda não têm arquivo (o esqueleto vai criá-las): entram junto com as que já existem.</param>
    public static GitIgnoreProposal Propose(IProjectFiles files, IEnumerable<string>? plannedStacks = null)
    {
        var stacks = GitIgnoreStacks.Detect(files).ToList();
        foreach (var id in plannedStacks ?? [])
            if (stacks.All(stack => stack.Id != id) && GitIgnoreCatalog.Find(id) is not null)
                stacks.Add(new GitIgnoreStack(id, GitIgnoreStacks.LabelOf(id), ["."]));

        var merge = GitIgnoreFile.Merge(files.ReadBytes(Path), GitIgnoreCatalog.For(stacks.Select(stack => stack.Id)));
        var text = merge.State is GitIgnoreStates.Create or GitIgnoreStates.Complement ? (merge.Bom ? "\uFEFF" : "") + merge.Text : null;
        return new GitIgnoreProposal(merge.State, Message(merge, stacks), stacks, merge.Added, text);
    }

    /// <summary>Para o esqueleto: o arquivo inteiro como deve ficar na raiz (o que já existe lá é mantido), ou nulo se já está certo.</summary>
    public static string? Skeleton(IProjectFiles files, IEnumerable<string> stacks) => Propose(files, stacks).Text;

    public static (ReviewedChange Change, ApprovedWrite Write)? Prepare(IProjectFiles files, GitIgnoreProposal proposal)
    {
        if (proposal.Text is null) return null;
        // O BOM não aparece na diferença (o arquivo lido já vem sem ele), mas volta na gravação e no hash conferido depois dela.
        var bom = proposal.Text.StartsWith('\uFEFF');
        var (change, write) = ReviewedChanges.Prepare(files, Path, bom ? proposal.Text[1..] : proposal.Text);
        if (!bom) return (change, write);
        var afterHash = Core.Text.Hashing.Sha256(proposal.Text);
        return (change with { AfterHash = afterHash }, write with { AfterHash = afterHash, Content = proposal.Text });
    }

    private static string Message(GitIgnoreMerge merge, IReadOnlyList<GitIgnoreStack> stacks)
    {
        var where = stacks.Count == 0 ? "só as regras comuns (nenhuma stack reconhecida ainda)" : string.Join(", ", stacks.Select(stack => stack.Label));
        return merge.State switch
        {
            GitIgnoreStates.Ok => $"O .gitignore já protege o que o Spock procura ({where}).",
            GitIgnoreStates.Create => $"O projeto não tem .gitignore. O Spock cria um com {merge.Added.Count} regra(s) para {where}.",
            GitIgnoreStates.Complement when merge.Added.Count == 0 => "O bloco do Spock no .gitignore será reorganizado: nenhuma regra nova, só o que você já cobre sai dele.",
            GitIgnoreStates.Complement => $"O .gitignore será complementado com {merge.Added.Count} regra(s) ({Preview(merge.Added)}) para {where}, num bloco marcado no fim. O que você escreveu fica como está.",
            _ => merge.Problem ?? "O .gitignore não pôde ser lido com segurança."
        };
    }

    private static string Preview(IReadOnlyList<string> rules) =>
        string.Join(", ", rules.Take(MaxListed)) + (rules.Count > MaxListed ? $" e mais {rules.Count - MaxListed}" : "");
}
