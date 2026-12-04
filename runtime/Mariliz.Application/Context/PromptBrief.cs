using Mariliz.Application.Execution;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Context;

/// <param name="OriginalText">Pedido da pessoa depois da redação de segredos; nunca reescrito.</param>
/// <param name="ClarifiedBrief">Organização determinística do pedido + evidências; não substitui o original.</param>
public sealed record PromptBrief(
    string ProjectId,
    string ProjectName,
    string OriginalText,
    string ClarifiedBrief,
    bool Indexed,
    IReadOnlyList<PromptBriefEvidence> Evidence,
    int Withheld,
    IReadOnlyList<string> Limitations);

public sealed record PromptBriefEvidence(string Path, int StartLine, string? Heading, bool Stale, string Excerpt);

// Pedido vago → brief com evidências do índice, sem modelo e sem alterar a intenção original.
public static class PromptBriefComposer
{
    public const int MaxRequest = 500;
    public const int MaxEvidence = 5;
    public const int MaxExcerpt = 240;
    public const int DefaultLimit = 5;

    public static string NormalizeRequest(string? text)
    {
        var redacted = SecretScanner.RedactLines((text ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim());
        if (redacted.Length == 0) throw new EngineException("PROMPT_BRIEF_EMPTY", "Informe o pedido a organizar.");
        return redacted.Length <= MaxRequest ? redacted : redacted[..(MaxRequest - 1)] + "…";
    }

    public static PromptBrief Compose(string projectId, string projectName, string originalText, IndexSearchResult search)
    {
        var evidence = search.Delivered.Take(MaxEvidence)
            .Select(hit => new PromptBriefEvidence(hit.Path, hit.StartLine, hit.Heading.Length > 0 ? hit.Heading : null, hit.Stale, Excerpt(hit.Body)))
            .ToList();
        var limitations = Limitations(search, evidence.Count);
        return new PromptBrief(projectId, projectName, originalText, Brief(originalText, projectName, evidence, limitations),
            search.Indexed, evidence, search.Withheld, limitations);
    }

    private static IReadOnlyList<string> Limitations(IndexSearchResult search, int shown)
    {
        var lines = new List<string>
        {
            "O texto original do pedido não foi alterado; o brief só organiza evidências do índice local."
        };
        if (!search.Indexed)
            lines.Add("O índice do projeto ainda não foi montado; sem evidências até o Spock indexar (revisão de contexto ou execução de engenharia).");
        else if (search.Found == 0)
            lines.Add("Nada no índice casou com o pedido; o brief não inventa escopo — refine com nomes de classes, arquivos ou termos do domínio.");
        if (search.Withheld > 0)
            lines.Add($"{search.Withheld} trecho(s) casaram e ficaram de fora (regras de conhecimento, arquivo ausente ou fonte externa).");
        if (search.Found > shown)
            lines.Add($"Só os {shown} trechos mais relevantes entram no brief; peça search_project com limit maior se precisar de mais.");
        return lines;
    }

    private static string Brief(string original, string projectName, IReadOnlyList<PromptBriefEvidence> evidence, IReadOnlyList<string> limitations)
    {
        var lines = new List<string>
        {
            $"# Brief do pedido — {projectName}",
            "",
            "## Pedido original (inalterado)",
            original,
            "",
            "## Evidências no projeto"
        };
        if (evidence.Count == 0)
            lines.Add("- Nenhuma evidência anexada.");
        else
        {
            foreach (var item in evidence)
            {
                var title = item.Heading is { Length: > 0 } heading ? $"{item.Path}:{item.StartLine} · {heading}" : $"{item.Path}:{item.StartLine}";
                var stale = item.Stale ? " (arquivo mudou depois da indexação)" : "";
                lines.Add($"- {title}{stale}");
                lines.Add($"  {item.Excerpt}");
            }
        }

        lines.Add("");
        lines.Add("## Limitações");
        foreach (var limitation in limitations) lines.Add($"- {limitation}");
        return string.Join('\n', lines);
    }

    private static string Excerpt(string body)
    {
        var flat = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (flat.Length == 0) return "(trecho vazio)";
        return flat.Length <= MaxExcerpt ? flat : flat[..(MaxExcerpt - 1)] + "…";
    }
}
