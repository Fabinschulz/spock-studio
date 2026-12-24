using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Discovery;
using static Mariliz.Application.Ideas.IdeaChecks;

namespace Mariliz.Application.Ideas;

// A identidade visual e o design system definem a stack de interface: deixá-los como pergunta em aberto fez um projeto React novo sair
// sem biblioteca de componentes e sem tema. Com interface web na stack, a arquitetura só passa com a decisão registrada, o motivo e o
// requisito não funcional de qualidade que ela atende. O que a decisão é (o kit, outra identidade, nenhum) é da pessoa; o motor só exige que exista.
internal static partial class InterfaceChecks
{
    [GeneratedRegex(@"acess|responsiv|contraste|teclado|usabilidade|apresenta|qualidade de produto|wcag|leitor de tela", RegexOptions.IgnoreCase)]
    private static partial Regex QualityNonFunctional();

    [GeneratedRegex(@"design system|identidade visual|ui-kit|biblioteca de componentes|sistema de design|guia de marca", RegexOptions.IgnoreCase)]
    private static partial Regex DesignQuestion();

    /// <summary>Um requisito não funcional de qualidade de interface: responsivo, acessível, contraste, teclado.</summary>
    public static bool IsQualityRequirement(string text) => QualityNonFunctional().IsMatch(text);

    public static IReadOnlyList<string> QualityRequirementIds(JsonObject spec) =>
        [.. Objects(spec, "nonFunctional").Where(item => IsQualityRequirement(Text(item, "text"))).Select(item => Text(item, "id")).Where(id => id.Length > 0)];

    /// <summary>A stack tem uma interface web a criar? O escopo só de backend não tem; Flutter tem o próprio conjunto de componentes.</summary>
    public static bool HasWebInterface(JsonObject architecture, ProjectScope? scope)
    {
        if (scope is { CreatesFrontend: false }) return false;
        return Objects(architecture, "stack").Any(item => ScopeChecks.IsFrontendToCreate(item) && Technologies.Named(Text(item, "choice"))?.Id != Technologies.Flutter.Id);
    }

    public static IReadOnlyList<IdeaCheck> For(JsonObject architecture, JsonObject spec, ProjectScope? scope)
    {
        if (!HasWebInterface(architecture, scope)) return [];

        var problems = new List<string>();
        var node = architecture["designSystem"] as JsonObject;
        var decision = InterfaceDecision.From(node);
        if (decision is null)
        {
            problems.Add(node is null
                ? "falta \"designSystem\" na arquitetura: escolha @mariliz/ui-kit (recomendado para React da organização), outra identidade (diga qual) ou nenhum (diga por quê)"
                : "\"designSystem.choice\" precisa ser @mariliz/ui-kit, outra identidade ou nenhum");
            if (Strings(spec, "openQuestions").FirstOrDefault(question => DesignQuestion().IsMatch(question)) is { } open)
                problems.Add($"a pergunta em aberto da especificação (\"{Clip(open)}\") é esta decisão e não pode ficar sem resposta");
        }
        else
        {
            if (decision.Reason.Length == 0) problems.Add("\"designSystem.reason\" precisa dizer por que essa é a escolha");
            if (decision.Choice == DesignSystemChoices.Other && decision.Identity is null) problems.Add("com outra identidade, \"designSystem.identity\" diz qual");
            if (decision.UsesKit && !UsesReact(architecture)) problems.Add("o @mariliz/ui-kit é para React; com outro framework, escolha outra identidade e diga qual");

            if (decision.UsesKit && node!["theme"] is not null && decision.Theme is null)
                problems.Add("\"designSystem.theme\" tem proposta, modo, densidade, raio ou cor (#RRGGBB) que o Spock não aceita");

            var known = Objects(spec, "nonFunctional").Select(item => Text(item, "id")).ToHashSet(StringComparer.Ordinal);
            var unknown = decision.Requirements.Where(id => !known.Contains(id)).ToList();
            if (unknown.Count > 0) problems.Add($"\"designSystem.requirements\" cita requisito não funcional que não existe ({string.Join(", ", unknown)})");
            var quality = QualityRequirementIds(spec);
            if (quality.Count > 0 && !decision.Requirements.Intersect(quality).Any())
                problems.Add($"a especificação tem requisito não funcional de qualidade de interface ({string.Join(", ", quality)}): cite-o em \"designSystem.requirements\" e diga em \"verification\" como ele é provado");
        }

        var checks = new List<IdeaCheck>
        {
            new("design-system",
                "Decide o design system da interface (@mariliz/ui-kit, outra identidade ou nenhum), com o motivo e o requisito não funcional de qualidade que ele atende",
                problems.Count == 0, problems.Count == 0 ? null : string.Join("; ", problems))
        };
        if (architecture[InterfaceAnalysis.DeclaredKey] is JsonObject declared) checks.Add(DeclaredLayout(declared));
        return checks;
    }

    // O formato da interface é calculado pelo motor a partir do escopo. O modelo só escreve "interfaceLayout" para decidir diferente da recomendação,
    // e a decisão só vale com um motivo e com valores que o motor conhece: o contrário seria uma ordem sem justificativa.
    private static IdeaCheck DeclaredLayout(JsonObject declared)
    {
        var problems = new List<string>();
        var kind = Text(declared, "kind");
        if (kind.Length > 0 && !InterfaceKinds.All.Contains(kind, StringComparer.OrdinalIgnoreCase)) problems.Add($"\"interfaceLayout.kind\" é {string.Join(", ", InterfaceKinds.All)}");
        var navigation = Text(declared, "navigation");
        if (navigation.Length > 0 && !NavigationKinds.All.Contains(navigation, StringComparer.OrdinalIgnoreCase)) problems.Add($"\"interfaceLayout.navigation\" é {string.Join(", ", NavigationKinds.All)}");
        foreach (var resource in Objects(declared, "resources"))
            foreach (var field in new[] { "create", "edit", "detail" })
                if (Text(resource, field) is { Length: > 0 } pattern && !InteractionPatterns.All.Contains(pattern, StringComparer.OrdinalIgnoreCase))
                    problems.Add($"\"interfaceLayout.resources.{field}\" é {string.Join(", ", InteractionPatterns.All)}");
        if (Objects(declared, "resources").Any(resource => Text(resource, "label").Length > 0 && ResourceLabels.Clean(Text(resource, "label")) is null))
            problems.Add($"\"interfaceLayout.resources.label\" tem até {ResourceLabels.MaxLength} caracteres");
        if (Text(declared, "reason").Length == 0 && DesignDecision(declared)) problems.Add("\"interfaceLayout.reason\" precisa dizer por que a decisão difere da recomendação do escopo");
        return new IdeaCheck("interface-layout", "Uma decisão de formato da interface diferente da recomendação traz valores conhecidos e o motivo", problems.Count == 0,
            problems.Count == 0 ? null : string.Join("; ", problems));
    }

    // Só nomes de tela (e telas pedidas com o que reúnem) não é decisão de formato e não pede motivo; o que não for só isso (mesmo vazio ou desconhecido) continua pedindo.
    private static bool DesignDecision(JsonObject declared)
    {
        var resources = Objects(declared, "resources").ToList();
        return resources.Count == 0 || Text(declared, "kind").Length > 0 || Text(declared, "navigation").Length > 0 || Text(declared, "structure").Length > 0
            || resources.Any(resource => (Text(resource, "label").Length == 0 && Strings(resource, "covers").Count == 0) || new[] { "create", "edit", "detail" }.Any(field => Text(resource, field).Length > 0));
    }

    private static bool UsesReact(JsonObject architecture) =>
        Objects(architecture, "stack").Any(item => ScopeChecks.IsFrontendToCreate(item)
            && Technologies.Named(Text(item, "choice"))?.Id is { } id && (id == Technologies.React.Id || id == Technologies.Nextjs.Id));

    private static string Clip(string text) => text.Length <= 120 ? text : text[..117] + "...";
}
