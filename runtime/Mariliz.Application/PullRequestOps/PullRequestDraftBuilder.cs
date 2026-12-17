using System.Text;
using Mariliz.Application.Integrations;
using Mariliz.Application.Intelligence;
using Mariliz.Application.Pipeline;

namespace Mariliz.Application.PullRequestOps;

/// <summary>
/// O rascunho do título e do corpo do pull request, feito só do que o Spock já sabe: a chave e o título da tarefa e o que cada passo do ciclo
/// registrou (tipo, fatos e um pedaço do hash). Não vem de modelo e não inclui diff, comentário nem anexo. É um ponto de partida: a pessoa edita
/// antes de confirmar.
/// </summary>
public static class PullRequestDraftBuilder
{
    private static readonly (string Kind, string Label)[] Evidence =
    [
        (ArtifactKinds.PlanApproval, "Plano aprovado"),
        (ArtifactKinds.ContextPackage, "Contexto entregue ao agente"),
        (ArtifactKinds.ReviewReport, "Revisão de código"),
        (ArtifactKinds.TestReport, "Testes"),
        (ArtifactKinds.JudgeVerdict, "Juízes"),
        (ArtifactKinds.EvalReport, "Evals"),
        (ArtifactKinds.DeliveryEvaluation, "Avaliação da entrega pelo Spock")
    ];

    public static (string Title, string Body) Build(PipelineTask? task, string? ticketTitle, string head, IntelligenceCarry? intelligence = null)
    {
        var key = task?.Key;
        var summary = Clean(ticketTitle) ?? HumanBranch(head);
        var title = Clip(key is null ? summary : $"{key}: {summary}", PrLimits.MaxTitleChars);

        var body = new StringBuilder();
        if (key is not null) body.Append("## Tarefa\n\n").Append(key).Append(ticketTitle is null ? "" : " - " + Clean(ticketTitle)).Append("\n\n");
        body.Append("## O que muda\n\n_Descreva aqui a mudança com as suas palavras._\n\n");
        if (IntelligenceNarrative.PullRequestSection(intelligence) is { } section) body.Append(section).Append('\n');

        if (task is not null)
        {
            var lines = Evidence
                .Select(item => (item.Label, Artifact: PipelineGuard.LatestOf(task, item.Kind)))
                .Where(item => item.Artifact is not null)
                .Select(item => $"- {item.Label}: {Facts(item.Artifact!)} (hash {item.Artifact!.Hash[..12]})")
                .ToList();
            body.Append("## Evidências do ciclo\n\n");
            body.Append(lines.Count == 0 ? "_Nenhuma evidência registrada para esta tarefa ainda._\n\n" : string.Join('\n', lines) + "\n\n");
        }

        body.Append("---\n_Rascunho gerado pelo Spock a partir do que o ciclo da tarefa registrou; revisado e enviado por uma pessoa._");
        return (title, body.ToString());
    }

    private static string Facts(PipelineArtifact artifact) =>
        artifact.Facts.Count == 0 ? "registrado" : string.Join(", ", artifact.Facts.OrderBy(fact => fact.Key, StringComparer.Ordinal).Select(fact => $"{fact.Key}={fact.Value}"));

    private static string HumanBranch(string head)
    {
        var last = head[(head.LastIndexOf('/') + 1)..].Replace('-', ' ').Replace('_', ' ').Trim();
        return last.Length == 0 ? head : char.ToUpperInvariant(last[0]) + last[1..];
    }

    // O título da tarefa vem de fora: sem caracteres de controle e com o tamanho cortado.
    private static string? Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var cleaned = new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length == 0 ? null : Clip(cleaned, 160);
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..(max - 1)] + "…";
}
