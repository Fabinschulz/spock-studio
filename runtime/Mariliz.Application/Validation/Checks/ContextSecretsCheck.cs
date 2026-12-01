using Mariliz.Application.Execution;
using Mariliz.Application.Harness;
using Mariliz.Core.Evals;
using Mariliz.Core.Policy;
using static Mariliz.Application.Validation.EvalResults;

namespace Mariliz.Application.Validation.Checks;

// C4: nada que o Spock entrega à IDE (blocos e configurações que ele gera, resumos dos hooks) carrega formato conhecido de
// credencial. Usa o mesmo SecretScanner do EV-SEC-001; o valor achado nunca sai daqui, só o lugar e a regra.
internal sealed class ContextSecretsCheck : IEvalCheck
{
    public string Id => EvalIds.ContextSecrets;

    public Task<EvalResult> RunAsync(EvalSpec spec, ValidationContext ctx, IReadOnlyList<EvalResult> completed, CancellationToken ct) =>
        Task.FromResult(Run(spec, ctx));

    private static EvalResult Run(EvalSpec spec, ValidationContext ctx)
    {
        if (ctx.Lock is null) return Block(spec, $"Sem {ctx.Naming.Lock}, não há arquivo de IDE gerado a conferir.");
        var findings = new List<string>();
        var scanned = new List<string>();
        var limitations = new List<string>();

        foreach (var entry in IdeArtifacts.Entries(ctx, IdeArtifacts.Generated))
        {
            var text = ctx.Files.ReadText(entry.Path);
            if (text is null) continue;
            string? own;
            try
            {
                own = IdeArtifacts.Own(entry, text);
            }
            catch (FormatException)
            {
                // Trecho ilegível não pode ser separado do resto do arquivo: o arquivo inteiro é varrido, que é mais seguro.
                own = text;
            }
            if (own is null) continue;
            scanned.Add(IdeArtifacts.Describe(entry));
            foreach (var found in SecretScanner.Scan(own)) findings.Add($"{IdeArtifacts.Describe(entry)}:{found.Line} ({found.Rule})");
        }

        if (ctx.Context is null)
            limitations.Add("O motor de contexto não está disponível nesta execução: os resumos dos hooks não foram varridos.");
        else
        {
            try
            {
                var summaries = new (string Name, string Text)[]
                {
                    ("resumo do hook de sessão", ctx.Context.Bootstrap(ctx.ProjectId, null).Text),
                    ("aviso do hook por prompt", HookSummaries.WorstCasePromptText(ctx.Context, ctx.ProjectId))
                };
                foreach (var (name, text) in summaries)
                {
                    scanned.Add(name);
                    foreach (var found in SecretScanner.Scan(text)) findings.Add($"{name}:{found.Line} ({found.Rule})");
                }
            }
            catch (EngineException ex)
            {
                limitations.Add($"Os resumos dos hooks não puderam ser compostos ({ex.Code}) e não foram varridos.");
            }
        }

        if (findings.Count > 0)
            return Fail(spec, $"{Plural(findings.Count, "possível credencial encontrada", "possíveis credenciais encontradas")} no que o Spock entrega à IDE; os valores não são exibidos.", findings);
        return scanned.Count == 0
            ? Pass(spec, ["Nenhum arquivo de IDE gerado nem resumo de hook para varrer"], limitations)
            : Pass(spec, [$"{Plural(scanned.Count, "item verificado", "itens verificados")}; nenhum formato conhecido de credencial"], limitations);
    }
}
