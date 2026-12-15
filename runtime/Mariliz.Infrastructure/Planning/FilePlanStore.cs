using System.Text.Json;
using System.Text.RegularExpressions;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Planning;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Planning;

/// <summary>
/// Uma pasta por plano em <c>projects/&lt;id&gt;/planning/&lt;pln-id&gt;/</c> e um arquivo por versão (<c>v0001.json</c>): o histórico fica no disco,
/// versão por versão. A gravação é por arquivo temporário e troca, sob trava; uma versão ilegível, de outro formato ou cujo hash não confere
/// com o conteúdo (arquivo mexido à mão) vai para <c>.corrupt-*</c> e some da lista, sem derrubar as outras.
/// </summary>
public sealed partial class FilePlanStore(string dataRoot) : IPlanStore
{
    private readonly object _gate = new();

    [GeneratedRegex(@"\Av(\d{4})\.json\z")]
    private static partial Regex VersionFile();

    public IReadOnlyList<string> ListPlanIds(string projectId)
    {
        lock (_gate)
        {
            var root = RootOf(projectId);
            return !Directory.Exists(root)
                ? []
                : [.. Directory.EnumerateDirectories(root).Select(folder => Path.GetFileName(folder)).Where(PlanIds.IsValid).Order(StringComparer.Ordinal)];
        }
    }

    public IReadOnlyList<PlanVersionRecord> Versions(string projectId, string planId)
    {
        lock (_gate)
        {
            var folder = FolderOf(projectId, planId);
            if (!Directory.Exists(folder)) return [];
            var records = new List<PlanVersionRecord>();
            foreach (var file in Directory.EnumerateFiles(folder, "v*.json"))
            {
                if (VersionFile().Match(Path.GetFileName(file)) is not { Success: true } name) continue;
                var number = int.Parse(name.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                var record = AtomicFile.ReadJson<PlanVersionRecord>(file, IntegrationJson.Options, item => IsValid(item, projectId, planId, number));
                if (record is not null) records.Add(record);
            }
            return [.. records.OrderBy(record => record.Version)];
        }
    }

    public void Save(PlanVersionRecord record)
    {
        if (!PlanIds.IsValid(record.PlanId) || record.Version is < 1 or > 9999) throw new InvalidOperationException("Plano ou versão inválidos.");
        lock (_gate)
            AtomicFile.Write(Path.Combine(FolderOf(record.ProjectId, record.PlanId), $"v{record.Version:D4}.json"), JsonSerializer.Serialize(record, IntegrationJson.Options));
    }

    // O registro só vale se disser o projeto, o plano e a versão do lugar em que está, e se o conteúdo ainda tiver o hash gravado.
    private static bool IsValid(PlanVersionRecord record, string projectId, string planId, int number) =>
        record.Contract == PlanContract.Version && record.ProjectId == projectId && record.PlanId == planId && record.Version == number
        && record.Input is { Items: not null, Options: not null } && record.Content is { Items: not null, Selection: not null, Cycles: not null, Phases: not null }
        && record.Events is not null && PlanHash.Of(record.Content) == record.ContentHash;

    private string RootOf(string projectId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(dataRoot, "projects", projectId, "planning")
            : throw new InvalidOperationException("Id de projeto inválido.");

    private string FolderOf(string projectId, string planId) =>
        PlanIds.IsValid(planId) ? Path.Combine(RootOf(projectId), planId) : throw new InvalidOperationException("Id de plano inválido.");
}
