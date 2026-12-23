using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mariliz.Application.Design;

/// <summary>
/// Onde fica e como se chama cada arquivo do código de interface, num lugar só. O esqueleto nasce assim, o teste de arquitetura gerado reprova o que foge,
/// o Harness e o pedido ao agente dizem o mesmo e o juiz de interface (QR-UI-021 a QR-UI-023) aponta a cada tarefa. Padrão <c>REF-R27</c> do catálogo.
/// </summary>
public static partial class SourceLayoutRules
{
    public const string Pattern = "REF-R27";

    /// <summary>A casca do app: o App, as rotas e o que monta o resto. Na raiz do código fica só o ponto de entrada.</summary>
    public const string AppFolder = "src/app";

    /// <summary>Os testes que não são de uma unidade só (arquitetura, segurança, acessibilidade, fluxo entre telas) e os auxiliares deles.</summary>
    public const string CrossCuttingTestFolder = "src/test";

    /// <summary>Um arquivo novo maior que isto costuma juntar mais de uma responsabilidade: o juiz pede conferência, não reprova.</summary>
    public const int MaxLinesPerNewFile = 250;

    /// <summary>Palavras que nomeiam uma rodada de trabalho num teste sem unidade ao lado: "ajustes-ui.test.tsx" não diz o que testa.</summary>
    public static readonly IReadOnlyList<string> TestWorkWords =
    [
        "ajuste", "ajustes", "refacao", "refatoracao", "redesenho", "redesign", "rework", "refactor", "refactoring", "correcao", "correcoes", "conserto", "fix",
        "fixes", "bugfix", "hotfix", "melhoria", "melhorias", "rodada", "tweaks", "adjustments", "followup", "wip"
    ];

    /// <summary>
    /// No código de produção valem só as que não são nome de assunto do produto: "ajustes" pode ser a tela de configurações ou o ajuste de estoque,
    /// e "correcao" pode ser a correção de uma prova.
    /// </summary>
    public static readonly IReadOnlyList<string> CodeWorkWords = ["refacao", "refatoracao", "redesenho", "rework", "bugfix", "hotfix", "wip"];

    // Chave de ticket no nome do arquivo ("app-12-login"): só vale para teste sem unidade ao lado, para não confundir com "sha-256".
    public const string TicketKeyPattern = @"^[a-z]{2,10}-\d{1,6}(?:$|[-_.])";

    [GeneratedRegex(TicketKeyPattern)]
    private static partial Regex TicketKey();

    [GeneratedRegex(@"(?<=[a-z0-9])(?=[A-Z])|[-_.\s]+")]
    private static partial Regex Separators();

    /// <summary>A rodada de trabalho que o nome do arquivo (sem extensão nem ".test") carrega, ou nulo.</summary>
    public static string? WorkRoundIn(string stem, bool test)
    {
        var plain = new string(stem.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        var words = test ? TestWorkWords : CodeWorkWords;
        var found = Separators().Split(plain).Select(part => part.ToLowerInvariant()).FirstOrDefault(words.Contains);
        if (found is not null) return found;
        return test && TicketKey().Match(plain.ToLowerInvariant()) is { Success: true } key ? key.Value.TrimEnd('-', '_', '.') : null;
    }

    /// <summary>A regra em inglês, para o Harness (as regras do agente são em inglês).</summary>
    public static IReadOnlyList<string> EnglishLines =>
    [
        $"`src/` holds only the entry point (`main.tsx`) and `*.d.ts`; `App.tsx` and the routing live in `{AppFolder}/`.",
        "A test sits beside the unit it tests and takes its name (`x.tsx` has `x.test.tsx`, `index.tsx` has `index.test.tsx`). Add cases to that file instead of creating another one.",
        $"Cross-cutting tests (architecture, security, accessibility, flows across screens) and test helpers go in `{CrossCuttingTestFolder}/`, named after what they check.",
        "Never name a file after a work round or a task (`adjustments.test.tsx`, `redesign.test.tsx`, a ticket key).",
        $"One responsibility per component, hook and service file: when a screen grows, split it into components and hooks, each with its own test (a new file over {MaxLinesPerNewFile} lines is flagged)."
    ];

    /// <summary>A mesma regra em português, para o brief da tarefa e o documento de arquitetura.</summary>
    public static string PortugueseLine =>
        $"Na raiz de src/ fica só o ponto de entrada (main.tsx e *.d.ts), e App e rotas ficam em {AppFolder}/. Cada teste fica ao lado da unidade que testa, com o nome dela " +
        $"(x.tsx tem x.test.tsx); os transversais (arquitetura, segurança, acessibilidade, fluxo entre telas) ficam em {CrossCuttingTestFolder}/. Nenhum arquivo é nomeado por rodada ou tarefa " +
        "(ajustes, redesenho, chave de ticket), e cada componente, hook e serviço tem uma responsabilidade.";
}
