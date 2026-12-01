using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Core.Evals;
using static Mariliz.Application.Validation.EvalResults;

namespace Mariliz.Application.Validation.Checks;

// C4: os hooks da IDE rodam a cada sessão e a cada prompt, então o texto que entregam tem teto. O resumo de abertura cabe no
// orçamento de tokens do hook (1.500 por padrão) e o aviso do prompt, no pior caso, fica curto.
internal sealed class ContextHookCheck : IEvalCheck
{
    public string Id => EvalIds.ContextHook;

    public Task<EvalResult> RunAsync(EvalSpec spec, ValidationContext ctx, IReadOnlyList<EvalResult> completed, CancellationToken ct) =>
        Task.FromResult(Run(spec, ctx));

    private static EvalResult Run(EvalSpec spec, ValidationContext ctx)
    {
        if (ctx.Context is null)
            return NotRun(spec, "O motor de contexto não está disponível nesta execução: o tamanho dos resumos dos hooks não foi medido.");

        var budget = HookSummaries.ConfiguredBudget(ctx) ?? ContextEngine.DefaultBootstrapBudget;
        if (budget is < ContextEngine.MinBudget or > ContextEngine.MaxBudget)
            return Fail(spec, $"O orçamento do hook de sessão ({budget} tokens) está fora do que o motor aceita.",
                [$"o orçamento precisa ficar entre {ContextEngine.MinBudget} e {ContextEngine.MaxBudget} tokens"]);

        ContextPackage session;
        string prompt;
        try
        {
            session = ctx.Context.Bootstrap(ctx.ProjectId, budget);
            prompt = HookSummaries.WorstCasePromptText(ctx.Context, ctx.ProjectId);
        }
        catch (EngineException ex)
        {
            return Fail(spec, $"O resumo do hook não pôde ser composto ({ex.Code}).", [$"código {ex.Code}"]);
        }

        // Recontado sobre o texto entregue: o número que o pacote declara não é a prova.
        var used = Math.Max(ctx.Context.CountTokens(session.Text), session.UsedTokens);
        var promptTokens = ctx.Context.CountTokens(prompt);
        var problems = new List<string>();
        if (used > budget) problems.Add($"o resumo da sessão tem {used} tokens, acima do orçamento de {budget}.");
        if (promptTokens > HookSummaries.PromptTokenCeiling)
            problems.Add($"o aviso do prompt tem {promptTokens} tokens no pior caso, acima do teto de {HookSummaries.PromptTokenCeiling}.");
        if (problems.Count > 0) return Fail(spec, "O resumo de um hook passa do teto de tokens.", problems);

        var limitations = new List<string>();
        if (session.Omitted.Count > 0)
            limitations.Add($"{Plural(session.Omitted.Count, "item ficou", "itens ficaram")} de fora do resumo da sessão pelo orçamento de {budget} tokens.");
        return Pass(spec,
            [$"Resumo da sessão: {used} de {budget} tokens", $"Aviso do prompt, no pior caso: {promptTokens} de {HookSummaries.PromptTokenCeiling} tokens"],
            limitations);
    }
}
