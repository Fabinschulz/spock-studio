using System.Text;
using System.Text.RegularExpressions;
using Mariliz.Application.Harness;
using Mariliz.Core.Evals;
using Mariliz.Core.Text;
using static Mariliz.Application.Validation.EvalResults;

namespace Mariliz.Application.Validation.Checks;

// C4: o texto que diz à IDE como chegar ao contexto do Spock (bloco no CLAUDE.md e no AGENTS.md, regra do Cursor) está como o Spock
// o gravou. Um bloco editado à mão ou apagado deixa a IDE sem a instrução, e o Spock não percebe.
internal sealed class ContextBlockCheck : IEvalCheck
{
    public string Id => EvalIds.ContextBlock;

    public Task<EvalResult> RunAsync(EvalSpec spec, ValidationContext ctx, IReadOnlyList<EvalResult> completed, CancellationToken ct) =>
        Task.FromResult(Run(spec, ctx));

    private static EvalResult Run(EvalSpec spec, ValidationContext ctx)
    {
        if (ctx.Lock is null) return Block(spec, $"Sem {ctx.Naming.Lock}, não há bloco de IDE a conferir.");
        var entries = IdeArtifacts.Entries(ctx, IdeArtifacts.Bootstrap);
        if (entries.Count == 0)
            return Pass(spec, ["Nenhum bloco de IDE gerenciado"], ["O Harness deste projeto não grava o bloco de abertura para nenhuma IDE."]);

        var problems = new List<string>();
        var evidence = new List<string>();
        foreach (var entry in entries)
        {
            var problem = ManagedRegion.IsRegionMode(entry.Mode) ? BlockProblem(ctx, entry) : RuleProblem(ctx, entry);
            if (problem is null) evidence.Add($"{IdeArtifacts.Describe(entry)}: íntegro (delimitadores, cabeçalho e hash conferem com o lock)");
            else problems.Add($"{IdeArtifacts.Describe(entry)}: {problem}");
        }

        return problems.Count == 0
            ? Pass(spec, evidence)
            : Fail(spec, $"{Plural(problems.Count, "bloco de IDE com problema", "blocos de IDE com problema")}.", problems);
    }

    private static string? BlockProblem(ValidationContext ctx, ManagedLockFile.ManagedFileEntry entry)
    {
        var text = ctx.Files.ReadText(entry.Path);
        if (text is null) return "o arquivo não existe.";
        string? body;
        try
        {
            body = ManagedRegion.Extract(entry.Mode, entry.Region ?? "", text);
        }
        catch (FormatException)
        {
            return "os delimitadores do bloco estão incompletos, repetidos ou fora de ordem.";
        }
        if (body is null) return "o bloco do Spock sumiu.";
        if (ManagedRegion.Hash(body) != entry.Sha256) return "o bloco foi editado à mão: difere do hash registrado no lock.";

        // Só em Markdown o cabeçalho carrega o hash; num JSON ou TOML a chave é o próprio marcador.
        if (entry.Mode == ManagedRegion.Block && Header(text, entry.Region ?? "") is { } header && !ManagedRegion.Hash(body).StartsWith(header, StringComparison.Ordinal))
            return "o cabeçalho do bloco não bate com o conteúdo.";
        return null;
    }

    // Regra do Cursor: arquivo inteiro do Spock, que só vale se for sempre aplicada.
    private static string? RuleProblem(ValidationContext ctx, ManagedLockFile.ManagedFileEntry entry)
    {
        var bytes = ctx.Files.ReadBytes(entry.Path);
        if (bytes is null) return "o arquivo não existe.";
        if (Hashing.Sha256(bytes) != entry.Sha256) return "o arquivo foi editado à mão: difere do hash registrado no lock.";
        var text = Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n");
        return text.StartsWith("---\n", StringComparison.Ordinal) && text.Contains("\nalwaysApply: true\n", StringComparison.Ordinal)
            ? null
            : "o cabeçalho da regra não a marca como sempre aplicada (alwaysApply: true).";
    }

    private static string? Header(string text, string id)
    {
        var match = Regex.Match(text, $@"^<!-- spock:begin {Regex.Escape(id)} sha256=([0-9a-f]+) -->\s*$", RegexOptions.Multiline);
        return match.Success ? match.Groups[1].Value : null;
    }
}
