using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Engineering;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Registry;

/// <summary>
/// A biblioteca local (plano do Project Brain, seção 4.9, camada "Biblioteca local"): um conhecimento aprovado de um projeto vira
/// conhecimento geral por promoção explícita da pessoa, depois de uma conferência sem modelo. O consumo é por projeto e fechado por padrão.
/// Nenhum projeto consulta o índice de outro: o que viaja é o documento promovido, que o projeto que consome indexa por conta própria.
/// </summary>
public sealed class SharedKnowledgeService(
    WorkspaceAuthorizer workspace,
    ISharedKnowledgeStore shared,
    IKnowledgeStore registry,
    ITechnologyProfileStore profiles,
    ProjectIdentityReader identity,
    IAuditLog audit,
    IClock clock)
{
    public const int MaxEntries = 200;
    public const int MaxNote = 500;

    private readonly object _gate = new();

    /// <summary>A conferência sem gravar: a tela a roda a cada edição e mostra os achados.</summary>
    public IReadOnlyList<SharedFinding> Check(string projectId, string entryId, SharedDraft draft)
    {
        RequireProject(projectId);
        var source = PromotableSource(projectId, entryId);
        return Findings(projectId, source, draft);
    }

    /// <summary>A pessoa aprova o texto final: a conferência roda de novo e, se barrar, nada é gravado.</summary>
    public SharedKnowledgeEntry Promote(string projectId, string entryId, SharedDraft draft)
    {
        RequireProject(projectId);
        lock (_gate)
        {
            var source = PromotableSource(projectId, entryId);
            var all = shared.List();
            if (all.Any(item => item.State == SharedStates.Active && item.SourceProjectId == projectId && item.SourceEntryId == entryId))
                throw new EngineException("SHARED_ALREADY", "Este conhecimento já está na biblioteca.");
            if (all.Count >= MaxEntries)
                throw new EngineException("SHARED_LIMIT", $"A biblioteca guarda até {MaxEntries} conhecimentos.");

            var findings = Findings(projectId, source, draft);
            if (findings.Count > 0)
                throw new EngineException("SHARED_CHECK",
                    $"A conferência barrou o texto: {string.Join("; ", findings.Select(item => $"{item.Field}: {item.Message}").Distinct())}");

            var stacks = Stacks(draft);
            var entry = new SharedKnowledgeEntry(
                "sk-" + Guid.NewGuid().ToString("N")[..Ids.HexLength], source.Kind, draft.Title.Trim(), draft.WhatIs.Trim(), draft.Problem.Trim(),
                draft.WhenToUse.Trim(), draft.WhenToAvoid.Trim(), stacks, SharedStates.Active, projectId, entryId, clock.UtcNow, null, null);
            var twin = all.FirstOrDefault(item => item.State == SharedStates.Active && SameText(item, entry));
            if (twin is not null)
                throw new EngineException("SHARED_DUPLICATE", $"Este texto já está na biblioteca ({twin.Id}).");

            shared.Save(entry);
            // O registro de origem passa a dizer que tem uma versão geral.
            registry.Save(source with { Shareable = true });
            audit.Record(AuditActions.SharedKnowledgePromoted, new JsonObject
            {
                ["projectId"] = projectId,
                ["entryId"] = entry.Id,
                ["sourceEntryId"] = entryId,
                ["kind"] = entry.Kind,
                ["technologies"] = stacks.Count
            });
            return entry;
        }
    }

    /// <summary>Tira da biblioteca. O documento sai de todos os projetos na atualização seguinte do índice; nada é apagado.</summary>
    public SharedKnowledgeEntry Demote(string entryId, string? note)
    {
        lock (_gate)
        {
            var entry = Read(entryId) ?? throw new EngineException("SHARED_NOT_FOUND", "Conhecimento da biblioteca não encontrado.");
            if (entry.State != SharedStates.Active)
                throw new EngineException("SHARED_STATE", $"Só se pode despromover um conhecimento ativo; este está '{entry.State}'.");

            var demoted = entry with { State = SharedStates.Demoted, DemotedAt = clock.UtcNow, Note = Note(note) };
            shared.Save(demoted);
            if (!shared.List().Any(item => item.State == SharedStates.Active && item.SourceProjectId == entry.SourceProjectId && item.SourceEntryId == entry.SourceEntryId))
                ClearShareable(entry);
            audit.Record(AuditActions.SharedKnowledgeDemoted, new JsonObject
            {
                ["projectId"] = entry.SourceProjectId,
                ["entryId"] = entry.Id,
                ["kind"] = entry.Kind
            });
            return demoted;
        }
    }

    public IReadOnlyList<SharedView> List(string? state = null) =>
        [.. shared.List().Where(item => string.IsNullOrWhiteSpace(state) || item.State == state)
            .OrderByDescending(item => item.PromotedAt).ThenBy(item => item.Id, StringComparer.Ordinal).Select(View)];

    public SharedView Get(string entryId) =>
        View(Read(entryId) ?? throw new EngineException("SHARED_NOT_FOUND", "Conhecimento da biblioteca não encontrado."));

    public SharedConsumption Consumption(string projectId)
    {
        RequireProject(projectId);
        return ConsumptionOf(projectId);
    }

    public SharedConsumption SetConsumption(string projectId, bool enabled)
    {
        RequireProject(projectId);
        lock (_gate)
        {
            if (shared.Consumes(projectId) == enabled) return ConsumptionOf(projectId);
            shared.SetConsumption(projectId, enabled);
            audit.Record(AuditActions.SharedKnowledgeConsumption, new JsonObject { ["projectId"] = projectId, ["enabled"] = enabled });
            return ConsumptionOf(projectId);
        }
    }

    private SharedConsumption ConsumptionOf(string projectId)
    {
        var stacks = (profiles.Read(projectId)?.Technologies ?? []).Select(item => item.Id).Where(id => Discovery.Technologies.Find(id) is not null).Distinct().ToList();
        var available = shared.List().Count(item => item.State == SharedStates.Active && item.SourceProjectId != projectId && item.Technologies.Any(stacks.Contains));
        return new SharedConsumption(shared.Consumes(projectId), stacks, available);
    }

    private IReadOnlyList<SharedFinding> Findings(string projectId, KnowledgeEntry source, SharedDraft draft)
    {
        var sourceStacks = (profiles.Read(projectId)?.Technologies ?? []).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        return SharedKnowledgeCheck.Run(draft, source.Anchors, identity.Read(projectId), sourceStacks);
    }

    // Só o aprovado e que não é regra de negócio: a regra de negócio é do projeto, e sem ela o texto geral seria só a cópia dela.
    private KnowledgeEntry PromotableSource(string projectId, string entryId)
    {
        KnowledgeEntry? source = null;
        try
        {
            source = registry.Get(projectId, entryId);
        }
        catch (EngineException)
        {
            // O id vem do cliente e vira nome de arquivo: formato inválido é "não existe".
        }

        if (source is null || source.ProjectId != projectId) throw new EngineException("KNOWLEDGE_NOT_FOUND", "Conhecimento não encontrado.");
        if (source.State != KnowledgeStates.Valid)
            throw new EngineException("SHARED_SOURCE", "Só um conhecimento aprovado e válido pode ser promovido; candidato, superado e invalidado não.");
        if (source.Kind == KnowledgeKinds.BusinessRule)
            throw new EngineException("SHARED_SOURCE", "Regra de negócio é do projeto e não é promovida. Promova um padrão, um problema conhecido ou uma convenção.");
        return source;
    }

    private void ClearShareable(SharedKnowledgeEntry entry)
    {
        try
        {
            var source = registry.Get(entry.SourceProjectId, entry.SourceEntryId);
            if (source is { Shareable: true }) registry.Save(source with { Shareable = false });
        }
        catch (EngineException)
        {
            // O projeto de origem pode ter saído da máquina: despromover não depende dele.
        }
    }

    private SharedKnowledgeEntry? Read(string entryId)
    {
        try
        {
            return shared.Get(entryId);
        }
        catch (EngineException)
        {
            return null;
        }
    }

    private SharedView View(SharedKnowledgeEntry entry)
    {
        string? state = null;
        try
        {
            state = registry.Get(entry.SourceProjectId, entry.SourceEntryId)?.State;
        }
        catch (EngineException)
        {
            // Sem registro de origem legível, o estado fica desconhecido.
        }

        return new SharedView(entry, workspace.DisplayNameOf(entry.SourceProjectId), state);
    }

    private void RequireProject(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
    }

    private static List<string> Stacks(SharedDraft draft) =>
        [.. draft.Technologies.Select(id => id.Trim().ToLowerInvariant()).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal)];

    private static bool SameText(SharedKnowledgeEntry left, SharedKnowledgeEntry right) => Comparable(left) == Comparable(right);

    private static string Comparable(SharedKnowledgeEntry entry) =>
        KnowledgeRegistryService.Normalize(string.Join(' ', entry.WhatIs, entry.Problem, entry.WhenToUse, entry.WhenToAvoid));

    private static string? Note(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var text = note.Trim();
        return text.Length <= MaxNote ? text : throw new ParamException($"'note' passa de {MaxNote} caracteres.");
    }
}

/// <param name="SourceProject">O nome do projeto de origem. Só a tela da pessoa o vê; o documento que vai ao contexto não o traz.</param>
/// <param name="SourceState">O estado do registro de origem hoje (<c>valid</c>, <c>superseded</c>, <c>invalidated</c>); nulo se não puder ser lido.</param>
public sealed record SharedView(SharedKnowledgeEntry Entry, string SourceProject, string? SourceState);

/// <param name="Enabled">O projeto liga o consumo; nasce falso.</param>
/// <param name="Stacks">As stacks do perfil do projeto, que filtram a biblioteca.</param>
/// <param name="Available">Quantos conhecimentos ativos, de outros projetos, valem para essas stacks.</param>
public sealed record SharedConsumption(bool Enabled, IReadOnlyList<string> Stacks, int Available);
