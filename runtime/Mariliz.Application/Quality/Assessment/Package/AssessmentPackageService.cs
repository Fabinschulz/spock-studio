using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment.Package;

/// <summary>
/// O pacote de uma avaliação para levar para fora do Spock: o relatório, as evidências que o resultado registrou e que ainda conferem com o hash,
/// os comentários da pessoa e um manifesto que amarra cada arquivo ao cenário e ao passo. Vai para a pasta Downloads da pessoa, num arquivo
/// novo a cada vez. Nada sai do computador por aqui: quem manda o zip a alguém é a pessoa.
/// </summary>
public sealed class AssessmentPackageService(
    QualityAssessmentService assessments,
    IAssessmentArtifacts artifacts,
    EvidenceCommentService comments,
    IDownloadsFolder downloads,
    AssessmentSecrets secrets,
    IClock clock,
    IAuditLog audit)
{
    public const long MaxBytes = 200L * 1024 * 1024;
    public const string Contract = "spock.assessment-package/1";

    // O manifesto e o LEIAME entram em todo pacote, além do que o resultado e a pessoa produziram.
    private const int FixedFiles = 2;

    private static readonly UTF8Encoding Utf8 = new(false);

    private static readonly JsonSerializerOptions ManifestJson = new(IntegrationJson.Options) { WriteIndented = true };

    public PackagePreview Preview(string projectId, string assessmentId)
    {
        var content = Gather(projectId, assessmentId);
        return new PackagePreview(content.Environment, content.NonLocal, content.Entries.Count + FixedFiles, content.Entries.Count(entry => entry.Kind == "screenshot"),
            content.Comments.Count, content.Entries.Sum(entry => (long)entry.Data.Length), downloads.Resolve(), content.Omitted);
    }

    public PackageResult Export(string projectId, string assessmentId, bool acknowledgeNonLocal)
    {
        var content = Gather(projectId, assessmentId);
        // Um ambiente que não é o da máquina da pessoa pode ter mostrado dados de gente de verdade nas imagens: ela precisa dizer que sabe.
        if (content.NonLocal && !acknowledgeNonLocal)
            throw new EngineException(PackageErrors.NeedsAcknowledgement, "As imagens vêm de um ambiente que não é local e podem mostrar dados pessoais de verdade. Confirme que sabe disso para gerar o pacote.");

        var folder = downloads.Resolve();
        var final = FreeName(folder, $"spock-avaliacao-{content.AssessmentId}-{clock.UtcNow:yyyyMMdd-HHmm}");
        var temporary = Path.Combine(folder, $".spock-{Guid.NewGuid():N}.tmp");
        try
        {
            WriteZip(temporary, content);
            File.Move(temporary, final);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }

        var info = new FileInfo(final);
        string hash;
        using (var stream = File.OpenRead(final)) hash = Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        audit.Record(AuditActions.QualityPackageExported, new JsonObject
        {
            ["projectId"] = projectId,
            ["assessmentId"] = content.AssessmentId,
            ["runId"] = content.RunId,
            ["files"] = content.Entries.Count + FixedFiles,
            ["omitted"] = content.Omitted.Count,
            ["bytes"] = info.Length,
            ["nonLocal"] = content.NonLocal
        });
        return new PackageResult(info.Name, final, info.Length, hash, content.Entries.Count + FixedFiles, content.NonLocal, content.Omitted);
    }

    private PackageContent Gather(string projectId, string assessmentId)
    {
        var view = assessments.Detail(projectId, assessmentId);
        var record = view.Assessment;
        var execution = artifacts.FindExecution(projectId, record.Id);
        var report = artifacts.FindReport(projectId, record.Id);
        if (execution is null || report is null) throw new EngineException(PackageErrors.NoResult, "Esta avaliação ainda não tem resultado e relatório para empacotar.");
        if (execution.State == ExecutionStates.Running) throw new EngineException(PackageErrors.Running, "Espere a execução terminar para gerar o pacote.");
        if (artifacts.EvidenceSize(projectId, record.Id) > MaxBytes) throw new EngineException(PackageErrors.TooLarge, "As evidências desta avaliação passam do limite de um pacote (200 MB).");

        var redactor = secrets.RedactorFor(record.Id);
        var entries = new List<PackageEntry>();
        var omitted = new List<PackageOmission>();
        var commentList = comments.Current(projectId, record.Id, execution);
        var byStep = commentList.ToDictionary(comment => (comment.ScenarioId, comment.StepIndex));

        foreach (var scenario in execution.Scenarios ?? [])
        foreach (var evidence in scenario.Evidence)
        {
            // Só o que o resultado registrou e ainda confere com o hash: um arquivo largado na pasta ou alterado não entra.
            var data = artifacts.ReadEvidence(projectId, record.Id, evidence);
            if (data is null) { omitted.Add(new PackageOmission(evidence.File, PackageReasons.HashMismatch)); continue; }
            // Um texto que ainda tem o valor da credencial fica de fora inteiro: trocar o valor mudaria o hash e o arquivo deixaria de ser a evidência.
            if (evidence.Kind != "screenshot" && redactor.Redact(Utf8.GetString(data)) != Utf8.GetString(data)) { omitted.Add(new PackageOmission(evidence.File, PackageReasons.SecretFound)); continue; }
            byStep.TryGetValue((scenario.ScenarioId, evidence.StepIndex), out var comment);
            entries.Add(new PackageEntry("evidencias/" + evidence.File["evidence/".Length..], data, evidence.Kind, scenario.ScenarioId, evidence.StepIndex, comment?.Text));
        }

        var nonLocal = record.Environment.Kind != EnvironmentKinds.Local;
        var content = new PackageContent(record.Id, execution.RunId, execution.PlanHash, execution.State, execution.FinishedAt, record.Environment.Kind,
            record.Environment.BaseUrl, nonLocal, redactor, entries, commentList, omitted);

        var reportBytes = Utf8.GetBytes(redactor.Redact(report));
        entries.Insert(0, new PackageEntry("relatorio.md", reportBytes, "report", null, null, null));
        if (commentList.Count > 0) entries.Add(new PackageEntry("comentarios.md", Utf8.GetBytes(CommentsMarkdown(commentList, execution)), "comments", null, null, null));
        return content;
    }

    private void WriteZip(string path, PackageContent content)
    {
        var stamp = content.FinishedAt ?? clock.UtcNow;
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var entry in content.Entries) Add(zip, entry.Path, entry.Data, stamp);
        Add(zip, "manifest.json", Utf8.GetBytes(content.Redactor.Redact(Manifest(content))), stamp);
        Add(zip, "LEIAME.txt", Utf8.GetBytes(Readme(content)), stamp);
    }

    private static void Add(ZipArchive zip, string name, byte[] data, DateTimeOffset stamp)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        // Hora fixa (a do fim da execução): o mesmo resultado gera o mesmo conteúdo, e o zip não conta a hora em que a pessoa clicou.
        entry.LastWriteTime = stamp < new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) ? new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) : stamp;
        using var target = entry.Open();
        target.Write(data);
    }

    private string Manifest(PackageContent content)
    {
        var manifest = new JsonObject
        {
            ["contract"] = Contract,
            ["assessmentId"] = content.AssessmentId,
            ["runId"] = content.RunId,
            ["planHash"] = content.PlanHash,
            ["state"] = content.State,
            ["finishedAt"] = content.FinishedAt,
            ["exportedAt"] = clock.UtcNow,
            ["environment"] = new JsonObject { ["kind"] = content.Environment, ["baseUrl"] = content.BaseUrl, ["local"] = !content.NonLocal },
            ["files"] = new JsonArray([.. content.Entries.Select(entry => (JsonNode)new JsonObject
            {
                ["path"] = entry.Path,
                ["kind"] = entry.Kind,
                ["sha256"] = Convert.ToHexString(SHA256.HashData(entry.Data)).ToLowerInvariant(),
                ["bytes"] = entry.Data.Length,
                ["scenarioId"] = entry.ScenarioId,
                ["stepIndex"] = entry.StepIndex,
                ["comment"] = entry.Comment
            })]),
            ["omitted"] = new JsonArray([.. content.Omitted.Select(item => (JsonNode)new JsonObject { ["file"] = item.File, ["reason"] = item.Reason })])
        };
        return manifest.ToJsonString(ManifestJson);
    }

    private static string CommentsMarkdown(IReadOnlyList<EvidenceComment> list, ExecutionRecord execution)
    {
        var builder = new StringBuilder("# Comentários sobre as evidências\n");
        foreach (var group in list.GroupBy(comment => comment.ScenarioId))
        {
            var title = execution.Scenarios?.FirstOrDefault(scenario => scenario.ScenarioId == group.Key)?.Title ?? group.Key;
            builder.Append("\n## ").Append(title).Append(" (").Append(group.Key).Append(")\n");
            foreach (var comment in group)
                builder.Append("\n**Passo ").Append(comment.StepIndex + 1).Append("**\n\n").Append(comment.Text).Append('\n');
        }
        return builder.ToString();
    }

    private static string Readme(PackageContent content)
    {
        var builder = new StringBuilder()
            .AppendLine("Pacote de uma avaliação do Spock Studio")
            .AppendLine()
            .AppendLine("relatorio.md      o relatório da avaliação")
            .AppendLine("evidencias/       as evidências por cenário (imagens PNG e textos), só as que o resultado registrou")
            .AppendLine("comentarios.md    o que a pessoa escreveu sobre as evidências (só existe se houver)")
            .AppendLine("manifest.json     cada arquivo com o cenário, o passo e o SHA-256; o que ficou de fora e por quê")
            .AppendLine()
            .AppendLine("Para conferir um arquivo, calcule o SHA-256 dele e compare com o do manifest.json.")
            .AppendLine("A senha da credencial de teste nunca entra neste pacote.");
        if (content.NonLocal)
            builder.AppendLine().AppendLine("Atenção: as imagens vêm de um ambiente que não é local e podem mostrar dados pessoais de verdade. Trate o pacote como dado sensível.");
        return builder.ToString();
    }

    // Nunca sobrescreve: um pacote anterior da mesma hora ganha um número no nome.
    private static string FreeName(string folder, string baseName)
    {
        for (var attempt = 1; ; attempt++)
        {
            var path = Path.Combine(folder, attempt == 1 ? baseName + ".zip" : $"{baseName}-{attempt}.zip");
            if (!File.Exists(path)) return path;
        }
    }

    private sealed record PackageEntry(string Path, byte[] Data, string Kind, string? ScenarioId, int? StepIndex, string? Comment);

    private sealed record PackageContent(string AssessmentId, string RunId, string PlanHash, string State, DateTimeOffset? FinishedAt, string Environment, string? BaseUrl,
        bool NonLocal, Mariliz.Core.Policy.ValueRedactor Redactor, List<PackageEntry> Entries, IReadOnlyList<EvidenceComment> Comments, List<PackageOmission> Omitted);
}
