using System.Text;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>Grava o que cada passo deixa como evidência (retrato da página, resultado do motor, imagem da tela), dentro do limite de tamanho da avaliação.</summary>
internal sealed class StepEvidenceWriter(IAssessmentArtifacts artifacts, IClock clock, ExecutionLimits limits)
{
    private readonly ExecutionLimits _limits = limits;

    // Evidência que o motor monta por conta própria (resumo de API, resultado por regra de acessibilidade), e não o retrato da página.
    internal EvidenceRef? WriteStepEvidence(AssessmentRecord assessment, PlanScenario scenario, int index, (string Kind, string File, string Text) own, Func<string, string> redact, long used)
    {
        var at = clock.UtcNow;
        var body = $"# cenário {scenario.Id}, passo {index + 1} ({scenario.Steps[index].Kind}), {at:O}\n{redact(own.Text)}";
        if (used + Encoding.UTF8.GetByteCount(body) > _limits.MaxEvidenceBytes) return null;
        var stored = artifacts.WriteEvidence(assessment.ProjectId, assessment.Id, scenario.Id, own.File, body);
        return new EvidenceRef($"{scenario.Id}-{index + 1:00}", own.Kind, stored.File, stored.Sha256, stored.Bytes, index, at);
    }

    internal async Task<EvidenceRef?> CaptureAsync(
        AssessmentRecord assessment, IBrowserScenario browser, PlanScenario scenario, int index, string kind, Func<string, string> redact, long used, CancellationToken ct)
    {
        string text;
        try
        {
            text = redact(await browser.SnapshotAsync(_limits.MaxSnapshotChars, ct));
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return null;
        }
        if (text.Length > _limits.MaxSnapshotChars) text = text[.._limits.MaxSnapshotChars] + "\n[retrato cortado no limite de tamanho]";
        var at = clock.UtcNow;
        var body = $"# cenário {scenario.Id}, passo {index + 1} ({kind}), {at:O}\n{text}\n";
        if (used + Encoding.UTF8.GetByteCount(body) > _limits.MaxEvidenceBytes) return null;
        var stored = artifacts.WriteEvidence(assessment.ProjectId, assessment.Id, scenario.Id, $"{index + 1:00}-snapshot.txt", body);
        return new EvidenceRef($"{scenario.Id}-{index + 1:00}", "snapshot", stored.File, stored.Sha256, stored.Bytes, index, at);
    }

    // Imagens por cenário: um fluxo longo não pode encher o disco com quadros quase iguais.
    internal const int MaxImagesPerScenario = 12;

    internal sealed class ImageTally
    {
        public int Count;
        public string? LastHash;
        public bool Stopped;
    }

    // A imagem é evidência do que a página mostrou depois do passo. O que ela não pode ser: um segredo em arquivo. Por isso o adaptador
    // cobre os campos da credencial e recusa a imagem se o valor dela está no texto da página. Quando não sai imagem, o cenário
    // segue como estava e uma nota diz por quê: faltar a foto não reprova nem aprova ninguém.
    internal async Task<EvidenceRef?> CaptureImageAsync(
        AssessmentRecord assessment, IBrowserScenario browser, PlanScenario scenario, int index, ImageTally tally, List<string> notes, long used, CancellationToken ct)
    {
        if (tally.Stopped) return null;
        if (tally.Count >= MaxImagesPerScenario)
        {
            tally.Stopped = true;
            notes.Add($"Imagens da tela: só as {MaxImagesPerScenario} primeiras deste cenário foram guardadas.");
            return null;
        }
        EvidenceShot shot;
        try
        {
            shot = await browser.CaptureEvidenceAsync(ct);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            return null;
        }
        if (shot.Refused == EvidenceRefusals.SecretOnPage)
        {
            tally.Stopped = true;
            notes.Add($"Imagem da tela do passo {index + 1} não guardada, nem as dos passos seguintes: o valor da credencial de teste aparece no texto da página, e uma tarja sobre um campo não o cobriria.");
            return null;
        }
        if (shot.Png is not { Length: > 0 } png) return null;
        var hash = Hashing.Sha256(png);
        // A tela que não mudou desde o passo anterior não é outra evidência.
        if (hash == tally.LastHash) return null;
        if (used + png.Length > _limits.MaxEvidenceBytes)
        {
            tally.Stopped = true;
            notes.Add("Imagens da tela: o limite de tamanho das evidências da avaliação foi atingido, e as imagens deste ponto em diante não foram guardadas.");
            return null;
        }
        var at = clock.UtcNow;
        var stored = artifacts.WriteEvidenceImage(assessment.ProjectId, assessment.Id, scenario.Id, $"{index + 1:00}-screenshot.png", png);
        tally.Count++;
        tally.LastHash = hash;
        return new EvidenceRef($"{scenario.Id}-{index + 1:00}-img", "screenshot", stored.File, stored.Sha256, stored.Bytes, index, at);
    }
}
