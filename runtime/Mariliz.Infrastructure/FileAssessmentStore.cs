using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Uma pasta por avaliação, em projects/<id>/assessments/<asm-id>/: o registro e, nas fases seguintes, as evidências dela. Apagar a
// avaliação apaga a pasta inteira. Um registro ilegível vai para .corrupt-* e some da lista, sem derrubar os outros.
public sealed class FileAssessmentStore(string dataRoot) : IAssessmentStore
{
    private const string RecordFile = "assessment.json";

    private readonly object _gate = new();

    public void Save(AssessmentRecord record)
    {
        if (!AssessmentIds.IsValid(record.Id)) throw new InvalidOperationException("Id de avaliação inválido.");
        lock (_gate) AtomicFile.Write(Path.Combine(FolderOf(record.ProjectId, record.Id), RecordFile), JsonSerializer.Serialize(record, IntegrationJson.Options));
    }

    public AssessmentRecord? Find(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate) return Read(projectId, FolderOf(projectId, assessmentId));
    }

    public IReadOnlyList<AssessmentRecord> List(string projectId)
    {
        lock (_gate)
        {
            var root = RootOf(projectId);
            if (!Directory.Exists(root)) return [];
            var records = new List<AssessmentRecord>();
            foreach (var folder in Directory.EnumerateDirectories(root, AssessmentIds.Prefix + "*"))
                if (Read(projectId, folder) is { } record) records.Add(record);
            return [.. records.OrderByDescending(record => record.CreatedAt).ThenByDescending(record => record.Id, StringComparer.Ordinal)];
        }
    }

    public bool Delete(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return false;
        lock (_gate)
        {
            var folder = FolderOf(projectId, assessmentId);
            if (!Directory.Exists(folder)) return false;
            Directory.Delete(folder, recursive: true);
            return true;
        }
    }

    private string RootOf(string projectId)
    {
        // Os ids viram nomes de pasta: só o formato exato de cada um passa.
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "assessments");
    }

    private string FolderOf(string projectId, string assessmentId) => Path.Combine(RootOf(projectId), assessmentId);

    // O registro só vale se disser o projeto e a avaliação da pasta em que está, e se tiver as listas que a regra de rede lê:
    // um arquivo mexido à mão não pode gravar em outro projeto nem deixar a conferência sem fixação.
    private static AssessmentRecord? Read(string projectId, string folder) =>
        AtomicFile.ReadJson<AssessmentRecord>(Path.Combine(folder, RecordFile), IntegrationJson.Options,
            record => AssessmentIds.IsValid(record.Id) && record.Contract == AssessmentContract.Version && Path.GetFileName(folder) == record.Id
                && record.ProjectId == projectId && record.Check is not null && record.Stages is not null && record.Source is not null
                && record.Environment is { AllowedOrigins: not null, ReadOnlyOrigins: not null, Pinned: not null, BaseUrl: not null, Kind: not null }
                && record.Environment.Pinned.All(pin => pin is { Host: not null, Addresses: not null }));
}
