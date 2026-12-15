using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Permissions;
using Mariliz.Application.Persistence;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Permissions;

// Qualquer processo do mesmo usuário escreve nesta pasta: o arquivo não é assinado. Um JSON ilegível vai para quarentena e conta como sem regra, o lado seguro.
public sealed class FilePermissionRuleStore(string dataRoot, IAuditLog? audit = null) : IPermissionRuleStore
{
    private readonly object _gate = new();

    public IReadOnlyList<PermissionRule> List(string projectId)
    {
        var path = PathOf(projectId);
        lock (_gate) return Read(projectId, path);
    }

    public (PermissionRule Rule, bool Created) Activate(PermissionRule candidate)
    {
        var path = PathOf(candidate.ProjectId);
        lock (_gate)
        {
            var current = Read(candidate.ProjectId, path);
            if (current.FirstOrDefault(rule => rule.IsActive && rule.Kind == candidate.Kind && rule.Scope == candidate.Scope && rule.PolicyVersion == candidate.PolicyVersion) is { } existing)
                return (existing, false);
            Write(path, [.. current, candidate]);
            return (candidate, true);
        }
    }

    public PermissionRule? Revoke(string projectId, string ruleId, DateTimeOffset at)
    {
        var path = PathOf(projectId);
        lock (_gate)
        {
            var current = Read(projectId, path);
            var index = current.FindIndex(rule => rule.Id == ruleId && rule.IsActive);
            if (index < 0) return null;
            var revoked = current[index] with { RevokedAt = at };
            current[index] = revoked;
            Write(path, current);
            return revoked;
        }
    }

    private List<PermissionRule> Read(string projectId, string path)
    {
        var existed = File.Exists(path);
        var rules = AtomicFile.ReadJson<List<PermissionRule>>(path, IntegrationJson.Options, list => list.All(rule => rule is not null));
        if (rules is null && existed)
            audit?.Record(AuditActions.PermissionRuleFileQuarantined, new JsonObject { ["projectId"] = projectId });
        return rules ?? [];
    }

    private static void Write(string path, List<PermissionRule> rules) =>
        AtomicFile.Write(path, JsonSerializer.Serialize(rules, IntegrationJson.Options));

    private string PathOf(string projectId) =>
        Ids.IsProjectId(projectId)
            ? Path.Combine(dataRoot, "projects", projectId, "permission-rules.json")
            : throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador fora do formato esperado.");
}
