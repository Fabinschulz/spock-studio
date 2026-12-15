using System.Text.Json.Nodes;
using Mariliz.Application.Quality;
using static Mariliz.Application.Boot.SummaryJson;

namespace Mariliz.Application.Boot;

/// <summary>Resumo da revisão de alterações: o veredito do motor e as contagens, sem caminhos nem trechos do projeto.</summary>
internal static class QualitySummaries
{
    /// <summary>Começo da linha de evidência dos juízes que não rodaram; o resultado do Boot a reconhece por ele.</summary>
    public const string NotRunPrefix = "Não rodaram: ";

    public static CapabilitySummary Review(JsonObject result)
    {
        if (Object(result, "review") is not { } review) return NoData("da revisão");
        var counts = Object(review, "counts");
        var verdict = Text(review, "verdict");
        var files = Number(counts, "files");
        var analyzed = Number(counts, "filesAnalyzed");

        // Os juízes que não rodaram ficam ditos: aprovação sem eles não é a revisão completa.
        var notRun = Array(review, "judges").Where(judge => Text(judge, "verdict") == ReviewVerdicts.NotRun && Text(judge, "id") != JudgeIds.Final).Select(judge => Text(judge, "name")).OfType<string>().ToList();

        var headline = verdict switch
        {
            ReviewVerdicts.Approved when notRun.Count > 0 => "Revisão parcial: o que rodou não achou problema, mas faltaram verificações. Isto ainda não é uma aprovação.",
            ReviewVerdicts.Approved => "Revisão concluída: nenhum problema encontrado pelas verificações determinísticas.",
            ReviewVerdicts.ApprovedWithWarnings when notRun.Count > 0 => "Revisão parcial com ressalvas: há pontos para conferir e faltaram verificações.",
            ReviewVerdicts.ApprovedWithWarnings => "Revisão concluída com ressalvas: há pontos para conferir.",
            ReviewVerdicts.Rejected => "Revisão concluída: há problema confirmado e grave; a entrega não deve seguir sem corrigir.",
            ReviewVerdicts.Inconclusive => "Revisão inconclusiva: parte da alteração não pôde ser lida.",
            ReviewVerdicts.NotRun => "Não há alterações para revisar.",
            _ => "Revisão concluída."
        };

        var evidence = new List<string>
        {
            $"{Count(analyzed)} de {Plural(files ?? 0, "arquivo alterado", "arquivos alterados")} analisados linha a linha.",
            $"{Plural(Number(counts, "confirmed") ?? 0, "problema confirmado", "problemas confirmados")}, {Plural(Number(counts, "needsCheck") ?? 0, "ponto a conferir", "pontos a conferir")} e {Plural(Number(counts, "recommendations") ?? 0, "recomendação", "recomendações")}."
        };
        if (notRun.Count > 0) evidence.Add(NotRunPrefix + string.Join(", ", notRun) + ".");
        evidence.Add("Só leitura: nada no projeto foi alterado e nenhum comando do projeto foi executado.");
        var judges = Array(review, "judges")
            .Where(judge => Text(judge, "id") != JudgeIds.Final)
            .Select(judge => new { Id = Text(judge, "id"), Name = Text(judge, "name"), Verdict = Text(judge, "verdict") })
            .Where(judge => judge.Id is not null && judge.Name is not null && judge.Verdict is not null)
            .Select(judge => new JudgeVerdictLine(judge.Id!, judge.Name!, judge.Verdict!))
            .ToList();
        return new CapabilitySummary(headline, evidence, judges.Count > 0 ? judges : null);
    }
}
