using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// Uma pasta por avaliação, em projects/<id>/assessments/<asm-id>/: o registro e, nas fases seguintes, as evidências dela. Apagar a
// avaliação apaga a pasta inteira. Um registro ilegível vai para .corrupt-* e some da lista, sem derrubar os outros.
public sealed partial class FileAssessmentStore(string dataRoot) : IAssessmentStore, IAssessmentArtifacts
{
    private const string RecordFile = "assessment.json";
    private const string PlanFile = "plan.json";
    private const string PlanVersionsFile = "plan-versions.json";
    private const string ExecutionFile = "execution.json";
    private const string SurfaceFile = "surface.json";
    private const string ReportFile = "report.md";
    private const string EvidenceFolder = "evidence";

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

    public void SavePlan(string projectId, string assessmentId, StoredPlan plan)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), PlanFile), JsonSerializer.Serialize(plan, IntegrationJson.Options));
    }

    // Um plano mexido à mão não confere com o hash gravado e não é devolvido: o que se executa é o que foi aprovado.
    public StoredPlan? FindPlan(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<StoredPlan>(Path.Combine(FolderOf(projectId, assessmentId), PlanFile), IntegrationJson.Options,
                stored => stored.Plan is { Scenarios: not null } && PlanHash.Of(stored.Plan) == stored.Hash);
    }

    public IReadOnlyList<PlanVersion> FindPlanVersions(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return [];
        lock (_gate)
            return AtomicFile.ReadJson<List<PlanVersion>>(Path.Combine(FolderOf(projectId, assessmentId), PlanVersionsFile), IntegrationJson.Options,
                versions => versions.All(version => version.Scenarios is not null)) ?? [];
    }

    public void SavePlanVersions(string projectId, string assessmentId, IReadOnlyList<PlanVersion> versions)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), PlanVersionsFile), JsonSerializer.Serialize(versions, IntegrationJson.Options));
    }

    public void SaveExecution(string projectId, string assessmentId, ExecutionRecord execution)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), ExecutionFile), JsonSerializer.Serialize(execution, IntegrationJson.Options));
    }

    public ExecutionRecord? FindExecution(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<ExecutionRecord>(Path.Combine(FolderOf(projectId, assessmentId), ExecutionFile), IntegrationJson.Options,
                record => record.Contract == ExecutionContract.Version && record.AssessmentId == assessmentId && record.Scenarios is not null
                    && record.Totals is not null && record.Limitations is not null);
    }

    public void SaveReport(string projectId, string assessmentId, string markdown)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), ReportFile), new UTF8Encoding(false).GetBytes(markdown));
    }

    public string? FindReport(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
        {
            var path = Path.Combine(FolderOf(projectId, assessmentId), ReportFile);
            return File.Exists(path) ? File.ReadAllText(path, new UTF8Encoding(false)) : null;
        }
    }

    public void SaveSurface(string projectId, string assessmentId, StoredSurface surface)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), SurfaceFile), JsonSerializer.Serialize(surface, IntegrationJson.Options));
    }

    public StoredSurface? FindSurface(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return null;
        lock (_gate)
            return AtomicFile.ReadJson<StoredSurface>(Path.Combine(FolderOf(projectId, assessmentId), SurfaceFile), IntegrationJson.Options,
                surface => surface.Contract == SurfaceContract.Version && surface.AssessmentId == assessmentId && surface.Items is not null
                    && surface.Counts is not null && surface.Limitations is not null);
    }

    public void ClearExecution(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return;
        lock (_gate)
        {
            var folder = FolderOf(projectId, assessmentId);
            File.Delete(Path.Combine(folder, ExecutionFile));
            File.Delete(Path.Combine(folder, ReportFile));
            var evidence = Path.Combine(folder, EvidenceFolder);
            if (Directory.Exists(evidence)) Directory.Delete(evidence, recursive: true);
        }
    }

    public StoredEvidence WriteEvidence(string projectId, string assessmentId, string scenarioId, string name, string text)
    {
        // Os dois viram nome de arquivo: só o formato exato de cada um passa.
        if (!ScenarioFolder().IsMatch(scenarioId) || !EvidenceName().IsMatch(name)) throw new InvalidOperationException("Nome de evidência inválido.");
        var bytes = new UTF8Encoding(false).GetBytes(text);
        var relative = $"{EvidenceFolder}/{scenarioId}/{name}";
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), EvidenceFolder, scenarioId, name), bytes);
        return new StoredEvidence(relative, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), bytes.Length);
    }

    public StoredEvidence WriteEvidenceImage(string projectId, string assessmentId, string scenarioId, string name, byte[] png)
    {
        if (!ScenarioFolder().IsMatch(scenarioId) || !EvidenceName().IsMatch(name) || !name.EndsWith(".png", StringComparison.Ordinal))
            throw new InvalidOperationException("Nome de evidência inválido.");
        var relative = $"{EvidenceFolder}/{scenarioId}/{name}";
        lock (_gate) AtomicFile.Write(Path.Combine(ExistingFolder(projectId, assessmentId), EvidenceFolder, scenarioId, name), png);
        return new StoredEvidence(relative, Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant(), png.Length);
    }

    public byte[]? ReadEvidence(string projectId, string assessmentId, EvidenceRef evidence)
    {
        if (!AssessmentIds.IsValid(assessmentId) || !EvidencePath().IsMatch(evidence.File)) return null;
        lock (_gate)
        {
            var path = Path.Combine(FolderOf(projectId, assessmentId), evidence.File.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            return Convert.ToHexString(SHA256.HashData(bytes)).Equals(evidence.Sha256, StringComparison.OrdinalIgnoreCase) ? bytes : null;
        }
    }

    public bool VerifyEvidence(string projectId, string assessmentId, EvidenceRef evidence)
    {
        if (!AssessmentIds.IsValid(assessmentId) || !EvidencePath().IsMatch(evidence.File)) return false;
        lock (_gate)
        {
            var path = Path.Combine(FolderOf(projectId, assessmentId), evidence.File.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) return false;
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).Equals(evidence.Sha256, StringComparison.OrdinalIgnoreCase);
        }
    }

    public long EvidenceSize(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) return 0;
        lock (_gate)
        {
            var folder = Path.Combine(FolderOf(projectId, assessmentId), EvidenceFolder);
            return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length) : 0;
        }
    }

    // O plano e o resultado só se gravam numa avaliação que existe: apagá-la no meio não pode deixar a pasta renascer.
    private string ExistingFolder(string projectId, string assessmentId)
    {
        if (!AssessmentIds.IsValid(assessmentId)) throw new InvalidOperationException("Id de avaliação inválido.");
        var folder = FolderOf(projectId, assessmentId);
        return File.Exists(Path.Combine(folder, RecordFile)) ? folder : throw new InvalidOperationException("Avaliação inexistente.");
    }

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,39}\z")]
    private static partial Regex ScenarioFolder();

    [GeneratedRegex(@"\A[0-9]{2}-[a-z]{1,20}\.(txt|png)\z")]
    private static partial Regex EvidenceName();

    [GeneratedRegex(@"\Aevidence/[a-z0-9][a-z0-9-]{0,39}/[0-9]{2}-[a-z]{1,20}\.(txt|png)\z")]
    private static partial Regex EvidencePath();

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
