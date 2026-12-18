using Mariliz.Application.Execution;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Quality.Checks;

/// <param name="Authorization">Ver <see cref="CheckAuthorizationStates"/>.</param>
/// <param name="LastRun">A execução mais recente desta verificação, de qualquer pasta do projeto.</param>
public sealed record CheckStatus(GateCandidate Gate, string Authorization, DateTimeOffset? AuthorizedAt, CheckEvidence? LastRun);

/// <summary>
/// A pessoa decide, por projeto e por verificação, quais delas o agente pode pedir ao Spock para rodar (DD-TO-1). A autorização guarda a impressão do comando e do
/// script dele no manifesto; mudou qualquer um, ela deixa de valer até a pessoa confirmar de novo. Só a tela chama isto: nenhuma ferramenta do MCP autoriza.
/// </summary>
public sealed class CheckAuthorizationService(WorkspaceAuthorizer workspace, ICheckStore store, QualityGateCatalog catalog, IClock clock, IAuditLog audit)
{
    public const string Person = "person";

    public IReadOnlyList<CheckStatus> List(string projectId)
    {
        var root = workspace.RequireRoot(projectId);
        return StatusesOf(projectId, Offered(catalog.Discover(root)));
    }

    public IReadOnlyList<CheckStatus> Authorize(string projectId, string gateId)
    {
        var root = workspace.RequireRoot(projectId);
        var offered = Offered(catalog.Discover(root));
        var gate = offered.FirstOrDefault(candidate => candidate.Id == gateId)
            ?? throw new EngineException("CHECK_UNKNOWN", "Esta verificação não existe neste projeto ou não é do tipo que o agente pode pedir (teste, lint, build ou typecheck).");
        var kept = store.Authorizations(projectId).Where(item => item.GateId != gateId).ToList();
        kept.Add(new CheckAuthorization(gate.Id, gate.Kind, gate.Command, CheckFingerprint.Of(gate), Person, clock.UtcNow));
        store.SaveAuthorizations(projectId, kept);
        audit.Record(AuditActions.QualityCheckAuthorized, new JsonObject { ["projectId"] = projectId, ["gateId"] = gate.Id, ["kind"] = gate.Kind, ["command"] = gate.Command });
        return StatusesOf(projectId, offered);
    }

    public IReadOnlyList<CheckStatus> Revoke(string projectId, string gateId)
    {
        var root = workspace.RequireRoot(projectId);
        var existing = store.Authorizations(projectId);
        var removed = existing.FirstOrDefault(item => item.GateId == gateId);
        if (removed is not null)
        {
            store.SaveAuthorizations(projectId, [.. existing.Where(item => item.GateId != gateId)]);
            audit.Record(AuditActions.QualityCheckRevoked, new JsonObject { ["projectId"] = projectId, ["gateId"] = gateId, ["kind"] = removed.Kind, ["command"] = removed.Command });
        }
        return StatusesOf(projectId, Offered(catalog.Discover(root)));
    }

    public static IReadOnlyList<GateCandidate> Offered(IReadOnlyList<GateCandidate> all) => [.. all.Where(gate => CheckKinds.IsKnown(gate.Kind))];

    /// <summary>Como está a autorização desta verificação, tal como ela é lida agora na pasta que vai executá-la.</summary>
    public static string StateOf(GateCandidate gate, IReadOnlyList<CheckAuthorization> authorizations)
    {
        var found = authorizations.FirstOrDefault(item => item.GateId == gate.Id);
        if (found is null) return CheckAuthorizationStates.None;
        return found.Fingerprint == CheckFingerprint.Of(gate) ? CheckAuthorizationStates.Authorized : CheckAuthorizationStates.Changed;
    }

    private IReadOnlyList<CheckStatus> StatusesOf(string projectId, IReadOnlyList<GateCandidate> offered)
    {
        var authorizations = store.Authorizations(projectId);
        var evidence = store.Evidence(projectId);
        return [.. offered.Select(gate => new CheckStatus(gate, StateOf(gate, authorizations),
            authorizations.FirstOrDefault(item => item.GateId == gate.Id)?.AuthorizedAt, evidence.FirstOrDefault(item => item.GateId == gate.Id)))];
    }
}
