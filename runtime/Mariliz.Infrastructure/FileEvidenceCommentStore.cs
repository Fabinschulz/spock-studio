using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Package;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Um arquivo por avaliação, em projects/<id>/assessments/<asm-id>/comments.json, ao lado do resto: apagar a avaliação apaga os comentários.
// Um arquivo ilegível ou que não tem a forma esperada é ignorado, como se não houvesse comentário.
public sealed class FileEvidenceCommentStore(string dataRoot) : IEvidenceCommentStore
{
    private const string FileName = "comments.json";

    private readonly object _gate = new();

    public EvidenceCommentFile? Find(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<EvidenceCommentFile>(PathOf(projectId, assessmentId), IntegrationJson.Options,
                file => !string.IsNullOrEmpty(file.RunId) && file.Comments is not null);
    }

    public void Save(string projectId, string assessmentId, EvidenceCommentFile file)
    {
        if (!AssessmentIds.IsValid(assessmentId)) throw new InvalidOperationException("Id de avaliação inválido.");
        lock (_gate)
        {
            // Só se grava numa avaliação que existe: apagá-la no meio não pode deixar a pasta renascer.
            var folder = Path.GetDirectoryName(PathOf(projectId, assessmentId))!;
            if (!File.Exists(Path.Combine(folder, "assessment.json"))) throw new InvalidOperationException("Avaliação inexistente.");
            AtomicFile.Write(PathOf(projectId, assessmentId), JsonSerializer.Serialize(file, IntegrationJson.Options));
        }
    }

    private string PathOf(string projectId, string assessmentId)
    {
        // O id vira nome de pasta: só o formato exato passa.
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "assessments", assessmentId, FileName);
    }
}
