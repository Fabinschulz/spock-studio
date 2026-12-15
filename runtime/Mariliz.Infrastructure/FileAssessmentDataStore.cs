using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Quality.Assessment.Data;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// O alvo, o plano de dados e o inventário ficam na pasta da avaliação, ao lado do registro dela (projects/<id>/assessments/<asm-id>/).
// Nada aqui guarda usuário, senha nem valor de coluna sensível: o plano só aceita valores que a pessoa viu e aprovou, e as colunas
// sensíveis o validador recusa.
public sealed class FileAssessmentDataStore(string dataRoot) : IAssessmentDataStore
{
    private const string RecordFile = "assessment.json";
    private const string TargetFile = "data-target.json";
    private const string PlanFile = "data-plan.json";
    private const string InventoryFile = "data-inventory.json";

    private readonly object _gate = new();

    public void SaveTarget(string projectId, string assessmentId, DataTarget target)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), TargetFile), JsonSerializer.Serialize(target, IntegrationJson.Options));
    }

    public DataTarget? FindTarget(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<DataTarget>(Path.Combine(FolderOf(projectId, assessmentId), TargetFile), IntegrationJson.Options,
                target => !string.IsNullOrEmpty(target.ConnectionId) && DataIsolation.IsKnown(target.Isolation));
    }

    public void ClearTarget(string projectId, string assessmentId) => Delete(projectId, assessmentId, TargetFile);

    public void SavePlan(string projectId, string assessmentId, StoredDataPlan plan)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), PlanFile), JsonSerializer.Serialize(plan, IntegrationJson.Options));
    }

    // Um plano mexido à mão não confere com o hash gravado e não é devolvido: o que se executa é o que foi aprovado.
    public StoredDataPlan? FindPlan(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<StoredDataPlan>(Path.Combine(FolderOf(projectId, assessmentId), PlanFile), IntegrationJson.Options,
                stored => stored.Plan is { Operations: not null } && DataPlanHash.Of(stored.Plan) == stored.Hash);
    }

    public void ClearPlan(string projectId, string assessmentId) => Delete(projectId, assessmentId, PlanFile);

    public void SaveInventory(string projectId, string assessmentId, DataInventory inventory)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), InventoryFile), JsonSerializer.Serialize(inventory, IntegrationJson.Options));
    }

    public DataInventory? FindInventory(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<DataInventory>(Path.Combine(FolderOf(projectId, assessmentId), InventoryFile), IntegrationJson.Options,
                inventory => inventory.Contract == DataContract.Version && inventory.AssessmentId == assessmentId && inventory.Entries is not null
                    && inventory.Entries.All(entry => entry.Key is not null));
    }

    private void Delete(string projectId, string assessmentId, string file)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return;
        lock (_gate) File.Delete(Path.Combine(FolderOf(projectId, assessmentId), file));
    }

    // Só se grava numa avaliação que existe: apagá-la no meio não pode deixar a pasta renascer.
    private string ExistingFolder(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) throw new InvalidOperationException("Id de avaliação inválido.");
        var folder = FolderOf(projectId, assessmentId);
        return File.Exists(Path.Combine(folder, RecordFile)) ? folder : throw new InvalidOperationException("Avaliação inexistente.");
    }

    private string FolderOf(string projectId, string assessmentId)
    {
        // Os ids viram nomes de pasta: só o formato exato de cada um passa.
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "assessments", assessmentId);
    }
}
