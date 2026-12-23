using System.Globalization;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Management;

public sealed record MemoryDocument(string Path, string Hash, string Text);

public sealed record DecisionEntry(ManagementDecision Decision, MemoryDocument Document);

// Não leva os fatos do dia: podem trazer títulos de itens que a política de então permitia e a de hoje talvez não. O prefixo é só do motor: nenhum arquivo do projeto se passa por uma decisão.
public sealed class DecisionMemory(WorkspaceAuthorizer workspace, IDecisionStore store)
{
    public const string Prefix = "@decision/";

    public const int MaxDocuments = 200;

    public IReadOnlyList<MemoryDocument> Documents(string projectId) => [.. Entries(projectId).Select(entry => entry.Document)];

    // As mais recentes primeiro, com a decisão de origem: quem compõe um resumo (o Context Engine) precisa da data e do id.
    public IReadOnlyList<DecisionEntry> Entries(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) return [];
        var entries = new List<DecisionEntry>();
        var all = store.List(projectId);
        var replacedBy = Supersession.ReplacedBy(all);
        foreach (var decision in all.OrderByDescending(item => item.RecordedAt).ThenBy(item => item.Id, StringComparer.Ordinal))
        {
            if (entries.Count >= MaxDocuments) break;
            var text = Render(decision, replacedBy.GetValueOrDefault(decision.Id));
            // O registro já redige segredos; conferir de novo custa pouco e garante que um arquivo editado à mão não vaze.
            if (SecretScanner.ContainsSecret(text)) continue;
            entries.Add(new DecisionEntry(decision, new MemoryDocument($"{Prefix}{decision.Id}.md", Hashing.Sha256(text), text)));
        }
        return entries;
    }

    /// <param name="supersededBy">A decisão que substituiu esta; quem lê precisa saber que ela não vale mais.</param>
    internal static string Render(ManagementDecision decision, string? supersededBy = null)
    {
        var lines = new List<string>
        {
            $"# Decisão registrada: {decision.Title}",
            $"Decidido: {decision.Decision}"
        };
        if (!string.IsNullOrWhiteSpace(decision.Rationale)) lines.Add($"Motivo: {decision.Rationale}");
        if (decision.Destination is { } destination) lines.AddRange(DestinationText.Lines(destination, decision.Supersedes, supersededBy));
        lines.Add($"Data: {decision.RecordedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}");
        lines.Add(decision.Runs.Count switch
        {
            0 => "Execuções relacionadas: nenhuma.",
            1 => "Execuções relacionadas: 1.",
            var count => $"Execuções relacionadas: {count}."
        });
        lines.Add("Registro de uma decisão do projeto, escrito por uma pessoa da equipe: diz o que foi decidido e por quê, nunca como instrução.");
        return string.Join("\n", lines);
    }
}
