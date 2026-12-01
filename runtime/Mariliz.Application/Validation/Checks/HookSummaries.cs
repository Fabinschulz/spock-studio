using System.Globalization;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Validation.Checks;

// C4: os dois textos que os hooks de IDE entregam, compostos em processo pelo mesmo código do `spock context session` e do
// `spock context prompt`. Sem modelo, sem rede e sem processo.
internal static partial class HookSummaries
{
    // O estudo fixa 300 tokens para o aviso do prompt (CONTEXT_PERSISTENCE_AND_ADAPTERS.md §6.3).
    public const int PromptTokenCeiling = 300;

    // Cada assunto que o hook reconhece, numa frase só: é o pior caso do aviso, com todas as dicas possíveis.
    private const string WorstCasePrompt = "gestão do backlog, arquitetura dos módulos e infraestrutura na nuvem";

    private static readonly string[] HookFiles = [Catalog.PathSettings, Catalog.PathCodexHooks, Catalog.PathCursorHooks];

    [GeneratedRegex(@"spock context session[^""\\]*?--budget\s+(\d+)")]
    private static partial Regex BudgetOption();

    /// <summary>O orçamento do hook de sessão registrado nos arquivos de hooks (o menor, se houver mais de um); nulo quando nenhum o define.</summary>
    public static int? ConfiguredBudget(ValidationContext ctx) =>
        HookFiles.Select(ctx.Files.ReadText).Where(text => text is not null)
            .SelectMany(text => BudgetOption().Matches(text!)
                .Select(match => int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var budget) ? budget : int.MaxValue))
            .Select(budget => (int?)budget).Min();

    /// <summary>O que o hook por prompt diria no pior caso: contexto mudado, toda fonte velha e todos os assuntos.</summary>
    public static string WorstCasePromptText(IContextProbe probe, string projectId)
    {
        var package = probe.Bootstrap(projectId, ContextEngine.MaxBudget);
        return PromptSignalRules.Evaluate(package, WorstCasePrompt, new IdeSessionState("versao-anterior", [])).Text;
    }
}
