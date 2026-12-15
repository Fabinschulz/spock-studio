using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Publication;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Um arquivo por publicação, em projects/<id>/assessments/<asm-id>/publications/<pub-id>.json, ao lado do resto da avaliação: apagar a
// avaliação apaga o histórico dela, e uma nova execução não o apaga (cada registro diz de qual execução é). Um arquivo ilegível ou que
// diz outro projeto ou outra avaliação é ignorado, sem derrubar os demais.
public sealed class FilePublicationStore(string dataRoot) : IPublicationStore
{
    private const string Folder = "publications";

    private readonly object _gate = new();

    public IReadOnlyList<PublicationRecord> List(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return [];
        lock (_gate)
        {
            var folder = FolderOf(projectId, assessmentId);
            if (!Directory.Exists(folder)) return [];
            var records = new List<PublicationRecord>();
            foreach (var path in Directory.EnumerateFiles(folder, PublicationIds.Prefix + "*.json"))
                if (Read(path, projectId, assessmentId) is { } record) records.Add(record);
            return [.. records.OrderBy(record => record.CreatedAt).ThenBy(record => record.Id, StringComparer.Ordinal)];
        }
    }

    public PublicationRecord? Find(string projectId, string assessmentId, string publicationId)
    {
        if (!AssessmentIds.IsValid(assessmentId) || !PublicationIds.IsValid(publicationId)) return null;
        lock (_gate) return Read(PathOf(projectId, assessmentId, publicationId), projectId, assessmentId);
    }

    public void Save(PublicationRecord record)
    {
        if (!AssessmentIds.IsValid(record.AssessmentId) || !PublicationIds.IsValid(record.Id)) throw new InvalidOperationException("Id inválido.");
        lock (_gate)
        {
            var assessment = Path.Combine(AssessmentsRoot(record.ProjectId), record.AssessmentId);
            if (!File.Exists(Path.Combine(assessment, "assessment.json"))) throw new InvalidOperationException("Avaliação inexistente.");
            AtomicFile.Write(PathOf(record.ProjectId, record.AssessmentId, record.Id), JsonSerializer.Serialize(record, IntegrationJson.Options));
        }
    }

    public void Delete(string projectId, string assessmentId, string publicationId)
    {
        if (!AssessmentIds.IsValid(assessmentId) || !PublicationIds.IsValid(publicationId)) return;
        lock (_gate) File.Delete(PathOf(projectId, assessmentId, publicationId));
    }

    private static PublicationRecord? Read(string path, string projectId, string assessmentId) =>
        AtomicFile.ReadJson<PublicationRecord>(path, IntegrationJson.Options,
            record => record.Contract == PublicationContract.Version && PublicationIds.IsValid(record.Id) && record.ProjectId == projectId
                && record.AssessmentId == assessmentId && Path.GetFileNameWithoutExtension(path) == record.Id
                && record.Items is not null && record.Destination is not null && record.Options is not null && record.Warnings is not null);

    private string AssessmentsRoot(string projectId)
    {
        // O id vira nome de pasta: só o formato exato passa.
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "assessments");
    }

    private string FolderOf(string projectId, string assessmentId) => Path.Combine(AssessmentsRoot(projectId), assessmentId, Folder);

    private string PathOf(string projectId, string assessmentId, string publicationId) => Path.Combine(FolderOf(projectId, assessmentId), publicationId + ".json");
}
