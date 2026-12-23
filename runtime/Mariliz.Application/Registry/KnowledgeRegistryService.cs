using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workflows;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Registry;

/// <summary>
/// O ciclo do conhecimento aprovado (plano do Project Brain, seções 4.3 e 4.8): qualquer funcionalidade propõe um candidato, a
/// conferência é determinística e só uma pessoa o torna válido. O candidato nunca chega ao contexto; o superado e o invalidado
/// saem dele, mas ficam guardados com a nota de quem decidiu.
/// </summary>
public sealed class KnowledgeRegistryService(
    WorkspaceAuthorizer workspace,
    IKnowledgeStore store,
    IProjectFilesFactory files,
    IAuditLog audit,
    IClock clock)
{
    public const int MaxTitle = 120;
    public const int MaxText = 2000;
    public const int MaxNote = 500;
    public const int MaxAnchors = 10;
    public const int MaxPerProject = 500;

    private readonly object _gate = new();

    // Em quem a pessoa clica: só a tela chama; a IDE e as funcionalidades propõem e nunca aprovam.
    public const string PersonSource = "person";

    public KnowledgeEntry Propose(
        string projectId, string kind, string title, string text, IReadOnlyList<string> anchorPaths, KnowledgeOrigin origin)
    {
        var root = RequireRoot(projectId);
        if (!KnowledgeKinds.All.Contains(kind, StringComparer.Ordinal))
            throw new ParamException($"'kind' deve ser um de: {string.Join(", ", KnowledgeKinds.All)}.");
        var cleanTitle = Required(title, "title", MaxTitle);
        var cleanText = Required(text, "text", MaxText);
        RequireNoSecret(cleanTitle, cleanText);
        var anchors = Anchor(files.Open(root), anchorPaths);

        lock (_gate)
        {
            var all = store.List(projectId);
            if (all.Count >= MaxPerProject)
                throw new EngineException("KNOWLEDGE_LIMIT", $"Um projeto guarda até {MaxPerProject} conhecimentos.");
            var normalized = Normalize(cleanText);
            var twin = all.FirstOrDefault(item => Live(item) && Normalize(item.Text) == normalized);
            if (twin is not null)
                throw new EngineException("KNOWLEDGE_DUPLICATE", $"Este texto já está registrado ({twin.Id}).");

            var now = clock.UtcNow;
            var entry = new KnowledgeEntry(
                Ids.New("kn-"), projectId, kind, cleanTitle, cleanText, KnowledgeStates.Candidate,
                // Sem nota numérica: o que um modelo escreveu é inferência até a pessoa aprovar.
                string.IsNullOrWhiteSpace(origin.Model) ? ContextClassifications.Declared : ContextClassifications.Inferred,
                anchors, null, null, Conflicts(all, kind, anchors, normalized).Select(item => item.Id).ToList(), origin, now, now, null, null, false);
            store.Save(entry);
            // Na trilha vão identificadores e contagens, nunca o texto.
            audit.Record(AuditActions.KnowledgeProposed, new JsonObject
            {
                ["projectId"] = projectId,
                ["entryId"] = entry.Id,
                ["kind"] = kind,
                ["source"] = origin.Source,
                ["conflicts"] = entry.ConflictsWith.Count
            });
            return entry;
        }
    }

    /// <summary>
    /// A pessoa aprova, com o texto final que ela mesma pode ter editado. Um conhecimento válido com a mesma âncora, do mesmo tipo e
    /// com outro texto só deixa de ser conflito quando <paramref name="supersedes"/> o aponta.
    /// </summary>
    public KnowledgeEntry Approve(string projectId, string entryId, string? text, string? supersedes, string? note)
    {
        var root = RequireRoot(projectId);
        lock (_gate)
        {
            var entry = Find(projectId, entryId, KnowledgeStates.Candidate, "aprovar");
            var finalText = text is null ? entry.Text : Required(text, "text", MaxText);
            RequireNoSecret(entry.Title, finalText);
            var cleanNote = Note(note);
            // A pessoa aprova o que viu: a âncora precisa existir ainda, e o hash é o de agora.
            var anchors = Anchor(files.Open(root), entry.Anchors.Select(anchor => anchor.Path).ToList());

            var all = store.List(projectId);
            var normalized = Normalize(finalText);
            var twin = all.FirstOrDefault(item => item.Id != entry.Id && Live(item) && Normalize(item.Text) == normalized);
            if (twin is not null)
                throw new EngineException("KNOWLEDGE_DUPLICATE", $"Este texto já está registrado ({twin.Id}).");

            KnowledgeEntry? replaced = null;
            if (!string.IsNullOrWhiteSpace(supersedes))
            {
                replaced = all.FirstOrDefault(item => item.Id == supersedes && item.State == KnowledgeStates.Valid)
                    ?? throw new EngineException("KNOWLEDGE_NOT_FOUND", "O conhecimento a substituir não existe ou não está válido.");
            }

            var open = Conflicts(all, entry.Kind, anchors, normalized).Where(item => item.State == KnowledgeStates.Valid && item.Id != replaced?.Id).ToList();
            if (open.Count > 0)
                throw new EngineException("KNOWLEDGE_CONFLICT",
                    $"Já há conhecimento válido sobre a mesma âncora, com outro texto ({string.Join(", ", open.Select(item => item.Id))}). Escolha qual substitui qual.");

            var now = clock.UtcNow;
            var approved = entry with
            {
                Text = finalText, State = KnowledgeStates.Valid, Classification = ContextClassifications.Approved, Anchors = anchors,
                Supersedes = replaced?.Id, ConflictsWith = [], UpdatedAt = now, DecidedAt = now, DecisionNote = cleanNote
            };
            store.Save(approved);
            if (replaced is not null)
                store.Save(replaced with { State = KnowledgeStates.Superseded, SupersededBy = approved.Id, UpdatedAt = now });
            audit.Record(AuditActions.KnowledgeApproved, new JsonObject
            {
                ["projectId"] = projectId,
                ["entryId"] = approved.Id,
                ["kind"] = approved.Kind,
                ["supersedes"] = replaced?.Id,
                ["edited"] = text is not null && Normalize(text) != Normalize(entry.Text)
            });
            return approved;
        }
    }

    // Recusar um candidato.
    public KnowledgeEntry Reject(string projectId, string entryId, string? note) =>
        Close(projectId, entryId, KnowledgeStates.Candidate, note, AuditActions.KnowledgeRejected, "recusar");

    // Tirar um conhecimento válido do contexto sem apagá-lo.
    public KnowledgeEntry Invalidate(string projectId, string entryId, string? note) =>
        Close(projectId, entryId, KnowledgeStates.Valid, note, AuditActions.KnowledgeInvalidated, "invalidar");

    public IReadOnlyList<KnowledgeView> List(string projectId, string? state = null)
    {
        var root = RequireRoot(projectId);
        var open = files.Open(root);
        return [.. store.List(projectId)
            .Where(item => string.IsNullOrWhiteSpace(state) || item.State == state)
            .OrderByDescending(item => item.UpdatedAt).ThenByDescending(item => item.CreatedAt).ThenBy(item => item.Id, StringComparer.Ordinal)
            .Select(item => new KnowledgeView(item, FreshnessOf(open, item)))];
    }

    public KnowledgeView Get(string projectId, string entryId)
    {
        var root = RequireRoot(projectId);
        var entry = Read(projectId, entryId) ?? throw new EngineException("KNOWLEDGE_NOT_FOUND", "Conhecimento não encontrado.");
        return new KnowledgeView(entry, FreshnessOf(files.Open(root), entry));
    }

    // Um arquivo ancorado que mudou ou sumiu é aviso, não exclusão: nada é invalidado sem uma pessoa.
    public static string FreshnessOf(IProjectFiles project, KnowledgeEntry entry) =>
        FreshnessOf(entry.Anchors.Select(anchor => AnchorStateOf(project, anchor)));

    /// <summary>O estado do registro a partir do de cada âncora: uma que falta vence, depois uma que mudou.</summary>
    public static string FreshnessOf(IEnumerable<string> anchorStates)
    {
        var stale = false;
        foreach (var state in anchorStates)
        {
            if (state == KnowledgeFreshness.AnchorMissing) return state;
            if (state == KnowledgeFreshness.Stale) stale = true;
        }

        return stale ? KnowledgeFreshness.Stale : KnowledgeFreshness.Fresh;
    }

    /// <summary>A mesma regra, âncora a âncora: uma pasta não tem hash e só pode existir ou faltar.</summary>
    public static string AnchorStateOf(IProjectFiles project, KnowledgeAnchor anchor)
    {
        if (anchor.Hash is null) return project.DirectoryExists(anchor.Path) ? KnowledgeFreshness.Fresh : KnowledgeFreshness.AnchorMissing;
        var bytes = project.ReadBytes(anchor.Path);
        if (bytes is null) return KnowledgeFreshness.AnchorMissing;
        return Hashing.Sha256(bytes) == anchor.Hash ? KnowledgeFreshness.Fresh : KnowledgeFreshness.Stale;
    }

    private KnowledgeEntry Close(string projectId, string entryId, string from, string? note, string action, string verb)
    {
        RequireRoot(projectId);
        lock (_gate)
        {
            var entry = Find(projectId, entryId, from, verb);
            var now = clock.UtcNow;
            var closed = entry with { State = KnowledgeStates.Invalidated, UpdatedAt = now, DecidedAt = now, DecisionNote = Note(note) };
            store.Save(closed);
            audit.Record(action, new JsonObject { ["projectId"] = projectId, ["entryId"] = closed.Id, ["kind"] = closed.Kind });
            return closed;
        }
    }

    private KnowledgeEntry Find(string projectId, string entryId, string state, string verb)
    {
        var entry = Read(projectId, entryId) ?? throw new EngineException("KNOWLEDGE_NOT_FOUND", "Conhecimento não encontrado.");
        return entry.State == state
            ? entry
            : throw new EngineException("KNOWLEDGE_STATE", $"Só se pode {verb} um conhecimento em estado '{state}'; este está '{entry.State}'.");
    }

    private KnowledgeEntry? Read(string projectId, string entryId)
    {
        try
        {
            var found = store.Get(projectId, entryId);
            return found is not null && found.ProjectId == projectId ? found : null;
        }
        catch (EngineException)
        {
            // O id vem do cliente e vira nome de arquivo: formato inválido é "não existe".
            return null;
        }
    }

    private string RequireRoot(string projectId)
    {
        if (!workspace.IsAuthorized(projectId)) throw EngineErrors.ProjectNotAuthorized();
        return workspace.RequireRoot(projectId);
    }

    private static List<KnowledgeAnchor> Anchor(IProjectFiles project, IReadOnlyList<string> paths)
    {
        var distinct = paths.Select(path => path.Trim().TrimEnd('/')).Where(path => path.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (distinct.Count == 0) throw new ParamException("Informe ao menos uma âncora: o arquivo ou a pasta de que o conhecimento trata.");
        if (distinct.Count > MaxAnchors) throw new ParamException($"Um conhecimento tem até {MaxAnchors} âncoras.");

        var anchors = new List<KnowledgeAnchor>();
        foreach (var path in distinct)
        {
            if (path.StartsWith(ExternalKnowledge.Prefix, StringComparison.Ordinal))
                throw new EngineException("KNOWLEDGE_ANCHOR_EXTERNAL", "O que vem de fonte externa não vira conhecimento aprovado por esta porta.");
            if (path.Contains('\\') || path.StartsWith('/') || path.Split('/').Contains("..") || KnowledgeSources.EngineDocument(path))
                throw new EngineException("KNOWLEDGE_ANCHOR_INVALID", $"A âncora '{path}' não é um caminho do projeto.");
            var bytes = project.ReadBytes(path);
            if (bytes is not null)
            {
                anchors.Add(new KnowledgeAnchor(path, Hashing.Sha256(bytes)));
                continue;
            }

            if (!project.DirectoryExists(path))
                throw new EngineException("KNOWLEDGE_ANCHOR_MISSING", $"A âncora '{path}' não existe no projeto.");
            anchors.Add(new KnowledgeAnchor(path, null));
        }

        return anchors;
    }

    // Candidato ou válido: o que ainda disputa o lugar. O recusado e o substituído não bloqueiam um texto igual.
    private static bool Live(KnowledgeEntry entry) => entry.State is KnowledgeStates.Candidate or KnowledgeStates.Valid;

    // Mesma âncora e mesmo tipo com texto diferente: conflito candidato, sem modelo.
    private static List<KnowledgeEntry> Conflicts(IReadOnlyList<KnowledgeEntry> all, string kind, IReadOnlyList<KnowledgeAnchor> anchors, string normalized)
    {
        var paths = anchors.Select(anchor => anchor.Path).ToHashSet(StringComparer.Ordinal);
        return [.. all.Where(item => Live(item) && item.Kind == kind && Normalize(item.Text) != normalized && item.Anchors.Any(anchor => paths.Contains(anchor.Path)))];
    }

    private static void RequireNoSecret(string title, string text)
    {
        // Recusa em vez de redigir: o texto vai para o contexto de modelos, e uma versão "limpa" por máscara mudaria o que a pessoa leu.
        if (SecretScanner.ContainsSecret(title) || SecretScanner.ContainsSecret(text))
            throw new EngineException("KNOWLEDGE_SECRET", "O texto parece conter um segredo. Retire-o antes de propor.");
    }

    internal static string Normalize(string text) =>
        string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToLowerInvariant().TrimEnd('.', ';');

    private static string? Note(string? note) => string.IsNullOrWhiteSpace(note) ? null : Limited(note, "note", MaxNote);

    private static string Required(string value, string name, int max)
    {
        var text = value.Trim();
        if (text.Length == 0) throw new ParamException($"'{name}' não pode ficar em branco.");
        return Limited(text, name, max);
    }

    private static string Limited(string value, string name, int max)
    {
        var text = value.Trim();
        return text.Length <= max ? text : throw new ParamException($"'{name}' passa de {max} caracteres.");
    }
}

public sealed record KnowledgeView(KnowledgeEntry Entry, string Freshness);
