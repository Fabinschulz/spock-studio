using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Application.Repositories;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Intelligence;

/// <summary>
/// Leva a inteligência que o Spock aplicou na pasta do projeto (Harness, regras, MCP, hooks, declaração) para a branch da tarefa, num
/// commit só dela, para que o PR a entregue ao time e o agente já a encontre. A pasta original só é lida. Na tarefa, grava só o que o
/// <see cref="HarnessCarryPlanner"/> aprova (dentro do escopo gerenciado, sem segredo, sem caminho da máquina, sem pisar em edição manual),
/// e só cria commit se houve mudança real. É o único ponto do motor que commita, e só na branch que o próprio Spock criou.
/// </summary>
public sealed class HarnessCarryService(GitExecutor git, IProjectFilesFactory files)
{
    private const int PathBatch = 60;
    private const string FallbackName = "Spock Studio";
    internal const string FallbackEmail = "spock-studio@users.noreply.invalid";
    private static readonly TimeSpan CommitTimeout = TimeSpan.FromMinutes(1);

    public async Task<IntelligenceCarry> CarryAsync(string sourceRoot, string worktree, CancellationToken ct)
    {
        var source = files.Open(sourceRoot);
        var target = files.Open(worktree);
        CarryPlan plan;
        try
        {
            plan = HarnessCarryPlanner.Plan(source, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            return Failed($"Não consegui ler a inteligência do projeto: {ex.Message}");
        }
        if (!plan.Applied) return IntelligenceCarry.NotApplied;

        var items = plan.Items.ToList();
        var writes = plan.Writes.ToList();
        if (writes.Count > 0 && IgnoreBlockWrite(target) is { } ignore)
        {
            writes.Add(ignore);
            items.Add(new CarryItem(IntelligencePolicy.GitIgnorePath, IntelligenceCategories.Local, Catalog.ConfigDeclaration, CarryActions.Carry,
                "mantém rascunhos e estado local do Spock fora do Git"));
        }

        var written = new List<(string Path, byte[]? Before)>();
        try
        {
            foreach (var write in writes)
            {
                var before = target.ReadBytes(write.Path);
                target.WriteAtomic(write.Path, write.Content, WriteScope.Intelligence);
                written.Add((write.Path, before));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Restore(target, written);
            return Failed($"Não consegui gravar a inteligência na pasta da tarefa ({ex.Message}); nada foi alterado.");
        }

        var setup = LocalSetup(source, items);
        var counts = CarryCounts.Of(items);
        if (writes.Count == 0)
            return new IntelligenceCarry(CarryStates.Reused, items, counts, null, setup,
                counts.Attention == 0 ? "Toda a inteligência do projeto já estava na branch da tarefa: nada foi gravado."
                                      : $"A inteligência que estava na base foi reaproveitada; {counts.Attention} item(ns) pedem atenção.");

        var commit = await CommitAsync(worktree, [.. writes.Select(write => write.Path)], counts, ct);
        return commit.Sha is not null
            ? new IntelligenceCarry(CarryStates.Carried, items, counts with { InPullRequest = counts.Created + counts.Updated }, commit.Sha, setup,
                $"{writes.Count} arquivo(s) de inteligência levados para a branch da tarefa, num commit só deles.")
            : new IntelligenceCarry(CarryStates.Uncommitted, items, counts, null, setup,
                $"{writes.Count} arquivo(s) de inteligência gravados na pasta da tarefa, mas o git não commitou ({commit.Error}). Eles entram no próximo commit de quem trabalhar nela.");
    }

    private static IntelligenceCarry Failed(string message) =>
        new(CarryStates.Failed, [], new CarryCounts(0, 0, 0, 0), null, [], message);

    private static void Restore(IProjectFiles target, IEnumerable<(string Path, byte[]? Before)> written)
    {
        foreach (var (path, before) in written.Reverse())
        {
            try
            {
                if (before is null) target.Delete(path, WriteScope.Intelligence);
                else target.WriteAtomic(path, before, WriteScope.Intelligence);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Desfazer o que deu para desfazer: o restante é dito na mensagem de falha.
            }
        }
    }

    // O bloco gerenciado do .gitignore (só o que a política classifica como local). Nulo quando já está igual ou o arquivo não aceita.
    private static CarryWrite? IgnoreBlockWrite(IProjectFiles target)
    {
        var current = target.ReadText(IntelligencePolicy.GitIgnorePath) ?? "";
        var block = string.Join('\n', IntelligencePolicy.IgnoreLines);
        // O bloco do .gitignore que o Spock gerencia por stack (esqueleto e Configurar) já traz estas linhas: não repete o que o arquivo já tem.
        if (!current.Contains($"spock:begin {IntelligencePolicy.IgnoreBlockId}", StringComparison.Ordinal)
            && IntelligencePolicy.IgnoreLines.All(line => current.Split('\n').Any(existing => existing.Trim() == line))) return null;
        try
        {
            var next = ManagedRegion.Upsert(ManagedRegion.Block, IntelligencePolicy.IgnoreBlockId, current, block);
            return next == current ? null : new CarryWrite(IntelligencePolicy.GitIgnorePath, new System.Text.UTF8Encoding(false).GetBytes(next));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private async Task<(string? Sha, string? Error)> CommitAsync(string worktree, IReadOnlyList<string> paths, CarryCounts counts, CancellationToken ct)
    {
        foreach (var batch in paths.Chunk(PathBatch))
        {
            var added = await git.RunAsync(["--literal-pathspecs", "add", "--", .. batch], worktree, ct, CommitTimeout);
            if (added.ExitCode != 0) return (null, FirstLine(added.StandardError));
        }
        // Os arquivos podem ser exatamente os que o commit-base já tem (um .gitignore igual, por exemplo): sem mudança, sem commit.
        if ((await git.RunAsync(["diff", "--cached", "--quiet"], worktree, ct)).ExitCode == 0) return (null, "nenhuma mudança a commitar");

        List<string> identity = [];
        if (await git.TextAsync(["config", "user.name"], worktree, ct) is null) identity.AddRange(["-c", $"user.name={FallbackName}"]);
        if (await git.TextAsync(["config", "user.email"], worktree, ct) is null) identity.AddRange(["-c", $"user.email={FallbackEmail}"]);

        var message = "chore(spock): leva a inteligência do projeto para esta tarefa\n\n"
            + "Harness, regras e integração com as IDEs e o MCP que o Spock Studio aplicou no projeto e que ainda não estavam na base. "
            + "Não tem código da tarefa: revise à parte.\n\n"
            + $"- criados: {counts.Created}\n- atualizados: {counts.Updated}\n- reaproveitados: {counts.Reused}\n- pedem atenção: {counts.Attention}\n";
        var commit = await git.RunAsync([.. identity, "-c", "commit.gpgsign=false", "commit", "-q", "--no-verify", "-m", message], worktree, ct, CommitTimeout);
        if (commit.ExitCode != 0) return (null, FirstLine(commit.StandardError));
        return (await git.TextAsync(["rev-parse", "HEAD"], worktree, ct), null);
    }

    private static IReadOnlyList<string> LocalSetup(IProjectFiles source, IReadOnlyList<CarryItem> items) =>
        IntelligenceInspector.LocalSetup(source, items.Any(item => item.Category == IntelligenceCategories.Integration && item.Action is CarryActions.Carry or CarryActions.Update or CarryActions.Reused));

    private static string FirstLine(string error) =>
        error.Split('\n').Select(line => line.Trim()).FirstOrDefault(line => line.Length > 0) is { } line ? (line.Length > 200 ? line[..200] : line) : "falha desconhecida";
}
