using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;

namespace Mariliz.Application.PullRequestOps;

/// <summary>O que a pessoa viu e vai ser enviado, já normalizado. É a única fonte do envio: a confirmação não aceita conteúdo novo.</summary>
/// <param name="Body">Corpo do pull request, texto do comentário ou motivo do pedido de alterações, conforme a ação.</param>
public sealed record PrOperation(
    string Action, int? Number, string? Head, string? Base, string? Title, string? Body, bool Draft, string? MergeMethod, string? TaskId);

/// <summary>
/// O pedido de confirmação: um token de uso único, ligado à ação, ao pull request (ou à branch, ao criar), ao projeto, à fonte e ao ator, ao conteúdo
/// exato por hash e, em aprovar e mesclar, ao commit que a pessoa viu. Vive só na memória do motor: reiniciar o motor o cancela.
/// </summary>
public sealed record PrConfirmation(
    string Id, string ProjectId, string IntegrationId, string Repository, string Actor, PrOperation Operation, string ContentHash, string? HeadSha,
    DateTimeOffset IssuedAt, DateTimeOffset ExpiresAt);

/// <summary>O hash do que será enviado. Qualquer mudança de campo muda o hash, e o hash velho não confirma mais nada.</summary>
public static class PrContentHash
{
    public static string Of(string projectId, string integrationId, string repository, PrOperation operation, string? headSha, string actor)
    {
        var canonical = new JsonObject
        {
            ["v"] = 1,
            ["projectId"] = projectId,
            ["integrationId"] = integrationId,
            ["repository"] = repository,
            ["actor"] = actor,
            ["action"] = operation.Action,
            ["number"] = operation.Number,
            ["head"] = operation.Head,
            ["base"] = operation.Base,
            ["title"] = operation.Title,
            ["body"] = operation.Body,
            ["draft"] = operation.Draft,
            ["mergeMethod"] = operation.MergeMethod,
            ["taskId"] = operation.TaskId,
            ["headSha"] = headSha
        };
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))));
    }
}

/// <summary>Os tokens de confirmação em memória. Uso único: o primeiro <see cref="Take"/> válido consome; um segundo, ou um token vencido ou substituído, é recusado.</summary>
public sealed class PrConfirmationStore(Ports.IClock clock)
{
    private enum State { Live, Used, Replaced }

    private sealed class Entry(PrConfirmation confirmation)
    {
        public PrConfirmation Confirmation { get; } = confirmation;
        public State State { get; set; } = State.Live;
    }

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public PrConfirmation Issue(string projectId, string integrationId, string repository, string actor, PrOperation operation, string contentHash, string? headSha, TimeSpan ttl)
    {
        var now = clock.UtcNow;
        var confirmation = new PrConfirmation(NewId(), projectId, integrationId, repository, actor, operation, contentHash, headSha, now, now + ttl);
        lock (_gate)
        {
            Purge(now);
            // Um pedido novo para a mesma ação e o mesmo alvo substitui o anterior: editar o texto invalida o token do texto velho.
            foreach (var entry in _entries.Values.Where(entry => entry.State == State.Live && SameTarget(entry.Confirmation, confirmation)))
                entry.State = State.Replaced;
            if (_entries.Values.Count(entry => entry.State == State.Live) >= PrLimits.MaxOpenConfirmations)
                throw new EngineException(PrErrors.InvalidInput, "Há confirmações demais abertas. Conclua ou cancele algumas antes de pedir outra.");
            _entries[confirmation.Id] = new Entry(confirmation);
        }
        return confirmation;
    }

    /// <summary>Consome o token. Recusa o que não existe (ou é de outro projeto), o já usado, o vencido e o substituído.</summary>
    public PrConfirmation Take(string projectId, string id)
    {
        lock (_gate)
        {
            var now = clock.UtcNow;
            if (!_entries.TryGetValue(id, out var entry) || entry.Confirmation.ProjectId != projectId)
                throw new EngineException(PrErrors.ConfirmationNotFound, "Esta confirmação não existe. Peça a revisão da ação de novo.");
            if (entry.State == State.Used)
                throw new EngineException(PrErrors.ConfirmationUsed, "Esta confirmação já foi usada: cada confirmação vale uma única vez. Se precisa repetir, peça a revisão de novo.");
            if (entry.State == State.Replaced || entry.Confirmation.ExpiresAt <= now)
                throw new EngineException(PrErrors.ConfirmationExpired, "Esta confirmação venceu ou foi substituída por uma revisão mais nova. Peça a revisão de novo.");
            entry.State = State.Used;
            return entry.Confirmation;
        }
    }

    public bool Revoke(string projectId, string id)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(id, out var entry) || entry.Confirmation.ProjectId != projectId || entry.State != State.Live) return false;
            entry.State = State.Replaced;
            return true;
        }
    }

    public int Open
    {
        get
        {
            lock (_gate) return _entries.Values.Count(entry => entry.State == State.Live && entry.Confirmation.ExpiresAt > clock.UtcNow);
        }
    }

    private static bool SameTarget(PrConfirmation a, PrConfirmation b) =>
        a.ProjectId == b.ProjectId && a.IntegrationId == b.IntegrationId && a.Operation.Action == b.Operation.Action
        && (a.Operation.Number is not null ? a.Operation.Number == b.Operation.Number : a.Operation.Head == b.Operation.Head);

    // Fica o que venceu há pouco, para a recusa dizer "venceu" e não "não existe"; some depois de uma hora.
    private void Purge(DateTimeOffset now)
    {
        foreach (var id in _entries.Where(pair => pair.Value.Confirmation.ExpiresAt + TimeSpan.FromHours(1) < now).Select(pair => pair.Key).ToList())
            _entries.Remove(id);
    }

    private static string NewId() => "prc-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
}

/// <summary>
/// Quanto o Spock confirma por ação. O valor padrão é <see cref="PrConfirmationLevels.Always"/> para todas, e é o único que existe: um valor
/// desconhecido (<c>none</c>, <c>auto</c>, qualquer outro) volta para <c>always</c> em vez de afrouxar. O merge nunca depende desta tabela: ele é
/// sempre uma confirmação separada.
/// </summary>
public sealed class PrConfirmationPolicy
{
    public static readonly PrConfirmationPolicy Default = new(new Dictionary<string, string>());

    private readonly IReadOnlyDictionary<string, string> _levels;

    public PrConfirmationPolicy(IReadOnlyDictionary<string, string> levels) => _levels = levels;

    public string LevelOf(string action) =>
        _levels.TryGetValue(action, out var level) && PrConfirmationLevels.All.Contains(level, StringComparer.Ordinal) ? level : PrConfirmationLevels.Always;

    /// <summary>Lê <c>{"actions":{"merge":"always"}}</c>; texto ilegível ou valor fora do vocabulário dá a política padrão.</summary>
    public static PrConfirmationPolicy Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Default;
        try
        {
            if (JsonNode.Parse(json) is not JsonObject { } root || root["actions"] is not JsonObject actions) return Default;
            var levels = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (action, node) in actions)
            {
                if (PrActions.All.Contains(action, StringComparer.Ordinal) && node is JsonValue value && value.TryGetValue<string>(out var level)
                    && PrConfirmationLevels.All.Contains(level, StringComparer.Ordinal))
                    levels[action] = level;
            }
            return new PrConfirmationPolicy(levels);
        }
        catch (JsonException)
        {
            return Default;
        }
    }
}
