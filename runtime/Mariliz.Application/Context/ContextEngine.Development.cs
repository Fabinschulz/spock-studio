using System.Globalization;
using Mariliz.Application.Engineering;
using Mariliz.Application.Management;

namespace Mariliz.Application.Context;

// Intenção development: o que o agente precisa saber antes de mexer no código. Só o que o Spock já guarda do projeto (perfil, Harness,
// decisões da equipe); trechos de código e o item da tarefa ficam nas ferramentas de busca, que o pacote aponta em vez de repetir.
public sealed partial class ContextEngine
{
    public const int DevelopmentDecisions = 5;
    private const int MaxDecisionText = 400;

    private IntentComposition Development(IntentScope s)
    {
        var items = new List<ContextItem>();
        var limitations = new List<string>();
        var versionParts = new List<string>();

        items.AddRange(s.Versions);
        if (s.Focus is { } focus)
        {
            items.AddRange(focus.Focus);
            items.AddRange(focus.Evidence);
            items.AddRange(focus.History ?? []);
            limitations.AddRange(focus.Limitations);
            versionParts.Add(focus.VersionPart);
        }
        items.AddRange(Stacks(s.Profile));
        items.AddRange(Commands(s.Profile, s.Now));
        items.AddRange(Harness(s.Status, s.Naming));
        DecisionItems(s, items, limitations, versionParts);
        items.AddRange(Warnings(s.StableId, s.Profile, s.Now, s.Naming));

        limitations.Add(s.Focus is null
            ? "Trechos de código e de documentação não entram aqui: busque com search_project. O texto de um padrão está em spock_architecture_reference, " +
              "a tarefa em andamento em spock_work_item_context (pelo id do item), e este pacote não é filtrado por arquivo ou módulo: " +
              "com 'focus' (arquivo, pasta ou item) ele traz a evidência do índice e o contexto do item."
            : "Além da evidência do foco, trechos de código e de documentação não entram aqui: busque com search_project. O texto de um padrão está em " +
              "spock_architecture_reference e a tarefa pelo id em spock_work_item_context. Versões, comandos, Harness e decisões valem para o projeto inteiro, não só para o foco.");
        return new IntentComposition(DevelopmentSections, items, limitations, versionParts);
    }

    private static IEnumerable<ContextItem> Commands(TechnologyProfile? profile, DateTimeOffset now)
    {
        if (profile is null) yield break;
        var freshness = AgeFreshness(profile.AnalyzedAt, now, ProfileFreshFor);
        foreach (var tool in profile.Tooling)
            yield return Item("commands", Redacted(tool.Command is null ? $"{tool.Kind}: {tool.Name}." : $"{tool.Kind}: {tool.Name}, comando `{tool.Command}`."),
                "spock", $"{tool.Kind}:{tool.Name}", ContextClassifications.Discovered, profile.AnalyzedAt, freshness);
    }

    // As decisões entram na versão: uma nova, ou uma que sai, muda o que o agente deve saber.
    private void DecisionItems(IntentScope s, List<ContextItem> items, List<string> limitations, List<string> versionParts)
    {
        if (sources?.Decisions is not { } store)
        {
            limitations.Add("As decisões registradas não estão disponíveis nesta montagem do motor.");
            return;
        }

        var entries = new DecisionMemory(workspace, store).Entries(s.ProjectId);
        if (entries.Count == 0)
        {
            limitations.Add("Nenhuma decisão registrada neste projeto.");
            return;
        }

        versionParts.Add("d|" + string.Join(",", entries.Select(entry => entry.Decision.Id).Order(StringComparer.Ordinal)));
        foreach (var entry in entries.Take(DevelopmentDecisions))
        {
            var decision = entry.Decision;
            var reason = string.IsNullOrWhiteSpace(decision.Rationale) ? "" : $" Motivo: {Clip(decision.Rationale)}.";
            items.Add(Item("decisions",
                Redacted($"{decision.RecordedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} · {Clip(decision.Title)}: {Clip(decision.Decision)}.{reason}"),
                "decision", decision.Id, ContextClassifications.Approved, decision.RecordedAt, ContextFreshness.Fresh));
        }
        if (entries.Count > DevelopmentDecisions)
            limitations.Add($"Há {entries.Count} decisões registradas; o pacote traz as {DevelopmentDecisions} mais recentes. As demais estão em decisions.");
    }

    // Decisão é texto de uma pessoa da equipe, em linha única; o que passa do teto some com reticências.
    private static string Clip(string? text)
    {
        var flat = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd('.');
        return flat.Length <= MaxDecisionText ? flat : flat[..(MaxDecisionText - 1)].TrimEnd() + "…";
    }
}
