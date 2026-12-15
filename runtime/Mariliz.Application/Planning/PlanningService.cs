using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;

namespace Mariliz.Application.Planning;

/// <summary>
/// O planejamento de várias tarefas: calcula o plano (sem modelo), guarda cada versão e liga a aprovação ao hash do conteúdo. Só lê o projeto
/// e o índice; não executa agente, não cria worktree e não escreve em tracker nem em git. Mudar a seleção gera uma versão nova e a anterior
/// fica como estava, com o estado "superseded". Repetir a mesma entrada, sobre a mesma versão base, devolve a versão que já existe.
/// </summary>
public sealed class PlanningService(WorkspaceAuthorizer workspace, IPlanningCodeSignals signals, IPlanStore store, IClock clock)
{
    private readonly object _gate = new();

    /// <param name="planId">Nulo para um plano novo; com o id, uma nova versão do plano (a seleção mudou).</param>
    /// <param name="baseVersion">A versão que a pessoa estava vendo; nulo vale "a mais recente". Se já não for a mais recente, o pedido é recusado.</param>
    public async Task<PlanOutcome> AnalyzeAsync(string projectId, PlanInput input, string? planId, int? baseVersion, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        if (planId is not null && !PlanIds.IsValid(planId)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador de plano fora do formato esperado.");
        return await CommitAsync(projectId, input, planId, baseVersion, ct);
    }

    /// <summary>Acrescenta e tira itens da seleção de uma versão e calcula a versão seguinte; o resto da entrada (e as opções) vem da base.</summary>
    public async Task<PlanOutcome> AdjustAsync(
        string projectId, string planId, int baseVersion, IReadOnlyList<PlanItemInput> add, IReadOnlyList<string> remove, CancellationToken ct)
    {
        workspace.RequireRoot(projectId);
        if (!PlanIds.IsValid(planId)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador de plano fora do formato esperado.");
        var baseRecord = Find(projectId, planId, baseVersion);
        var items = baseRecord.Input.Items.ToDictionary(item => item.Key, StringComparer.Ordinal);
        foreach (var key in remove)
            if (!items.Remove(key)) throw new EngineException(ProtocolErrorCodes.InvalidParams, $"{key} não está na seleção da versão {baseVersion}.");
        foreach (var item in add) items[item.Key] = item;
        if (items.Count == 0) throw new EngineException(ProtocolErrorCodes.InvalidParams, "A seleção ficaria vazia; remova o plano em vez de esvaziá-lo.");
        if (items.Count > PlanLimits.MaxItems) throw new EngineException(ProtocolErrorCodes.InvalidParams, $"A seleção passaria de {PlanLimits.MaxItems} itens.");
        var input = new PlanInput([.. items.Values.OrderBy(item => item.Key, StringComparer.Ordinal)], baseRecord.Input.Options);
        return await CommitAsync(projectId, input, planId, baseVersion, ct);
    }

    public PlanVersionRecord Get(string projectId, string planId, int? version)
    {
        workspace.RequireRoot(projectId);
        if (!PlanIds.IsValid(planId)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador de plano fora do formato esperado.");
        lock (_gate)
        {
            var versions = Load(projectId, planId);
            if (versions.Count == 0) throw NotFound(planId);
            return version is null ? versions[^1] : versions.FirstOrDefault(record => record.Version == version) ?? throw NotFound(planId, version);
        }
    }

    /// <summary>Com o id, todas as versões do plano; sem ele, a versão mais recente de cada plano do projeto, a mais nova primeiro.</summary>
    public IReadOnlyList<PlanVersionSummary> Versions(string projectId, string? planId)
    {
        workspace.RequireRoot(projectId);
        lock (_gate)
        {
            if (planId is not null)
            {
                if (!PlanIds.IsValid(planId)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador de plano fora do formato esperado.");
                var versions = Load(projectId, planId);
                return versions.Count == 0 ? throw NotFound(planId) : [.. versions.Select(Summary)];
            }
            return [.. store.ListPlanIds(projectId).Select(id => Load(projectId, id)).Where(versions => versions.Count > 0).Select(versions => Summary(versions[^1]))
                .OrderByDescending(summary => summary.CreatedAt).ThenBy(summary => summary.PlanId, StringComparer.Ordinal)];
        }
    }

    /// <summary>
    /// Aprova a versão que a pessoa viu, ligada ao hash do conteúdo dela. Só a versão mais recente se aprova, e só se o hash ainda é o que ela viu;
    /// um plano com ciclo de dependências não se aprova. Aprovar de novo a mesma versão e o mesmo hash devolve o que já está aprovado.
    /// </summary>
    public PlanVersionRecord Approve(string projectId, string planId, int version, string contentHash)
    {
        workspace.RequireRoot(projectId);
        if (!PlanIds.IsValid(planId)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "Identificador de plano fora do formato esperado.");
        lock (_gate)
        {
            var versions = Load(projectId, planId);
            if (versions.Count == 0) throw NotFound(planId);
            var record = versions.FirstOrDefault(item => item.Version == version) ?? throw NotFound(planId, version);
            if (record.Status == PlanStatuses.Superseded)
                throw new EngineException(PlanErrors.Superseded, $"A versão {version} foi substituída pela {record.SupersededBy}: aprove a mais recente.");
            if (!string.Equals(record.ContentHash, contentHash, StringComparison.Ordinal))
                throw new EngineException(PlanErrors.HashMismatch, "O conteúdo do plano não é o que foi mostrado (o hash não confere): releia a versão antes de aprovar.");
            if (record.Status == PlanStatuses.Approved) return record;
            if (record.Content.Cycles.Count > 0)
                throw new EngineException(PlanErrors.HasCycle, "O plano tem um ciclo de dependências e não pode ser aprovado: ajuste a seleção ou as ligações no tracker.");

            var now = clock.UtcNow;
            var approved = record with
            {
                Status = PlanStatuses.Approved, ApprovedAt = now, ApprovedHash = contentHash,
                Events = [.. record.Events, new PlanEvent(now, PlanStatuses.Approved, $"Aprovado ligado ao hash {contentHash[..12]}.")]
            };
            store.Save(approved);
            return approved;
        }
    }

    private async Task<PlanOutcome> CommitAsync(string projectId, PlanInput input, string? planId, int? baseVersion, CancellationToken ct)
    {
        var read = await signals.ReadAsync(projectId, input.Items, ct);
        var inputHash = PlanHash.OfBasis(input, read);
        var content = PlanAnalyzer.Analyze(input, read, inputHash);
        var contentHash = PlanHash.Of(content);

        lock (_gate)
        {
            if (planId is null)
            {
                // A mesma seleção, com o mesmo código, não vira um segundo plano.
                foreach (var id in store.ListPlanIds(projectId))
                {
                    var existing = Load(projectId, id);
                    if (existing.Count > 0 && existing[^1].Content.InputHash == inputHash) return new PlanOutcome(existing[^1], false);
                }
                var first = Record(projectId, PlanIds.New(), 1, null, input, content, contentHash, "Plano criado.");
                store.Save(first);
                return new PlanOutcome(first, true);
            }

            var versions = Load(projectId, planId);
            if (versions.Count == 0) throw NotFound(planId);
            var latest = versions[^1];
            var from = baseVersion ?? latest.Version;
            // Um pedido repetido depois de a resposta se perder: a versão que ele criou já existe.
            if (versions.FirstOrDefault(record => record.ParentVersion == from && record.Content.InputHash == inputHash) is { } done) return new PlanOutcome(done, false);
            if (from != latest.Version)
                throw new EngineException(PlanErrors.VersionConflict, $"O plano está na versão {latest.Version}, e o pedido parte da {from}: releia as versões antes de mudar a seleção.");
            if (latest.Content.InputHash == inputHash) return new PlanOutcome(latest, false);

            var next = Record(projectId, planId, latest.Version + 1, latest.Version, input, content, contentHash, ChangeNote(latest, content));
            // A versão nova entra antes da troca de estado da anterior: se algo cair no meio, não se perde a versão nova (Load trata a mais antiga como substituída).
            store.Save(next);
            var now = clock.UtcNow;
            store.Save(latest with
            {
                Status = PlanStatuses.Superseded, SupersededBy = next.Version,
                Events = [.. latest.Events, new PlanEvent(now, PlanStatuses.Superseded, $"Substituída pela versão {next.Version}.")]
            });
            return new PlanOutcome(next, true);
        }
    }

    // Só a última versão pode estar proposta ou aprovada: uma anterior que ficou assim (queda entre as duas gravações) vale como substituída.
    private IReadOnlyList<PlanVersionRecord> Load(string projectId, string planId)
    {
        var versions = store.Versions(projectId, planId);
        return [.. versions.Select((record, at) => at < versions.Count - 1 && record.Status != PlanStatuses.Superseded
            ? record with { Status = PlanStatuses.Superseded, SupersededBy = versions[at + 1].Version }
            : record)];
    }

    private PlanVersionRecord Record(string projectId, string planId, int version, int? parent, PlanInput input, PlanContent content, string contentHash, string note) =>
        new(PlanContract.Version, planId, projectId, version, parent, PlanStatuses.Proposed, contentHash, clock.UtcNow, null, null, null, input, content,
            [new PlanEvent(clock.UtcNow, PlanStatuses.Proposed, note)]);

    private static string ChangeNote(PlanVersionRecord previous, PlanContent content)
    {
        var added = content.Selection.Except(previous.Content.Selection, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var removed = previous.Content.Selection.Except(content.Selection, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (added.Count == 0 && removed.Count == 0) return $"Mesma seleção da versão {previous.Version}, recalculada: os itens ou o código mudaram.";
        return $"Seleção mudou a partir da versão {previous.Version}: " + string.Join("; ", new[]
        {
            added.Count > 0 ? "entraram " + string.Join(", ", added) : null,
            removed.Count > 0 ? "saíram " + string.Join(", ", removed) : null
        }.Where(part => part is not null)) + ".";
    }

    private PlanVersionRecord Find(string projectId, string planId, int version)
    {
        lock (_gate)
            return Load(projectId, planId).FirstOrDefault(record => record.Version == version) ?? throw NotFound(planId, version);
    }

    private static PlanVersionSummary Summary(PlanVersionRecord record) =>
        new(record.PlanId, record.Version, record.ParentVersion, record.Status, record.ContentHash, record.CreatedAt, record.ApprovedAt, record.SupersededBy,
            record.Content.Selection, record.Content.Blocked.Count, record.Content.Phases.Count);

    private static EngineException NotFound(string planId, int? version = null) =>
        new(PlanErrors.NotFound, version is null ? $"O plano {planId} não existe." : $"A versão {version} do plano {planId} não existe.");
}
