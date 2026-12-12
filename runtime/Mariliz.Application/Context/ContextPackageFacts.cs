using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

/// <summary>
/// O pacote do ContextEngine para o fluxo de engenharia: o mesmo conteúdo que uma IDE recebe pelo MCP (identidade, mapa do módulo,
/// conhecimento aprovado, referências de outros projetos), com o orçamento do canal interno e a pergunta do pedido. Vai ao runtime como
/// fatos do projeto e entra no prompt como conteúdo, nunca como instrução. Quem consome é o planejamento: o recorte é o do papel
/// <see cref="ContextRole.Planner"/> (sem o histórico de commits, os comandos e o estado do harness), que não edita nem roda nada.
/// </summary>
public sealed partial class ContextPackageFacts(ContextEngine engine, ModelGateway? models = null) : IWorkflowProjectFacts
{
    public const string Client = "engineering";

    // O texto do pacote divide o prompt com os trechos recuperados (12 mil caracteres): o que passa daqui fica de fora, com os trechos intactos.
    private const int MaxChars = 5_000;
    private const int MaxFacts = 12;
    private const int MaxFactText = 1_200;

    public async Task<IReadOnlyList<ProjectFact>> ForAsync(string projectId, string goal, CancellationToken ct)
    {
        var purposeBudget = models?.Budget(ModelPurposes.Workflow) ?? ModelBudgets.Default(ModelPurposes.Workflow);
        ContextPackage package;
        try
        {
            package = await engine.ComposeAsync(projectId, ContextIntents.Development, ContextBudgets.ForInternal(purposeBudget), null, ct,
                ContextConsumer.Ide, new ContextDestination(ContextChannels.Internal, Client), Question(goal), ContextRole.Planner);
        }
        catch (EngineException)
        {
            // O pacote é um extra do pedido: sem ele o fluxo segue com a busca que já faz.
            return [];
        }

        var facts = new List<ProjectFact>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var chars = 0;
        foreach (var item in package.Items)
        {
            var text = Clip($"[{item.Classification}; {item.Section}] {item.Text}");
            if (facts.Count >= MaxFacts || chars + text.Length > MaxChars) break;
            var id = Unique(Id($"{item.Section}/{item.Ref}"), used);
            facts.Add(new ProjectFact(id, text));
            chars += text.Length;
        }
        return facts;
    }

    // A pergunta do pacote tem teto e não aceita quebra de linha: o objetivo do pedido pode ter as duas coisas.
    internal static string? Question(string goal)
    {
        var flat = Whitespace().Replace(goal, " ").Trim();
        if (flat.Length == 0) return null;
        return flat.Length <= ContextQuestions.MaxLength ? flat : flat[..ContextQuestions.MaxLength].TrimEnd();
    }

    private static string Clip(string text)
    {
        var flat = text.Trim();
        return flat.Length <= MaxFactText ? flat : flat[..MaxFactText];
    }

    private static string Id(string raw)
    {
        var clean = IdChars().Replace(raw, "-");
        return clean.Length <= 120 ? clean : clean[..120];
    }

    private static string Unique(string id, HashSet<string> used)
    {
        var candidate = id;
        for (var n = 2; !used.Add(candidate); n++)
        {
            var suffix = $".{n}";
            candidate = (id.Length + suffix.Length <= 120 ? id : id[..(120 - suffix.Length)]) + suffix;
        }
        return candidate;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"[^A-Za-z0-9._:/#-]")]
    private static partial Regex IdChars();
}
