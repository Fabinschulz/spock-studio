using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

// Classe, e não record: um record imprime todos os campos no ToString, e um objeto destes pode parar numa mensagem de erro.
public sealed class AssessmentCredentials(string username, string password)
{
    public string Username { get; } = username;

    public string Password { get; } = password;

    public override string ToString() => "[credenciais]";
}

public sealed record CredentialStatus(bool Provided, DateTimeOffset? ExpiresAt);

/// <summary>
/// As credenciais de teste de cada avaliação, só na memória deste processo. Não há gravação em disco nem cofre: depois de
/// descartadas, vencidas ou com o motor encerrado, não há de onde recuperá-las. O que o .NET não permite é apagar o conteúdo de
/// uma string da memória; o descarte solta a referência, e a memória é liberada pelo coletor.
/// </summary>
public sealed class AssessmentSecrets
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(4);

    private readonly IClock _clock;
    private readonly object _gate = new();
    private readonly Dictionary<string, (AssessmentCredentials Credentials, DateTimeOffset ExpiresAt)> _entries = new(StringComparer.Ordinal);
    // Sem o alarme, uma credencial vencida só sairia da memória na consulta seguinte, que pode nunca vir.
    private readonly Timer _expiry;

    public AssessmentSecrets(IClock clock)
    {
        _clock = clock;
        _expiry = new Timer(_ => { lock (_gate) Sweep(); }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    public DateTimeOffset Set(string assessmentId, AssessmentCredentials credentials)
    {
        lock (_gate)
        {
            var expiresAt = _clock.UtcNow + Lifetime;
            _entries[assessmentId] = (credentials, expiresAt);
            Sweep();
            return expiresAt;
        }
    }

    public AssessmentCredentials? Find(string assessmentId)
    {
        lock (_gate)
        {
            Sweep();
            return _entries.TryGetValue(assessmentId, out var entry) ? entry.Credentials : null;
        }
    }

    public CredentialStatus Status(string assessmentId)
    {
        lock (_gate)
        {
            Sweep();
            return _entries.TryGetValue(assessmentId, out var entry) ? new CredentialStatus(true, entry.ExpiresAt) : new CredentialStatus(false, null);
        }
    }

    public bool Discard(string assessmentId)
    {
        lock (_gate) return _entries.Remove(assessmentId);
    }

    // Para tudo o que a avaliação gravar ou mostrar. A senha é trocada onde aparecer, e também o par "usuário:senha", que é como
    // ela viaja na autenticação básica. O usuário sozinho não: costuma ser uma palavra comum ("admin"), e trocá-lo destruiria a
    // evidência; ele fica só na memória e o motor não o escreve em lugar nenhum.
    public ValueRedactor RedactorFor(string assessmentId) =>
        new(Find(assessmentId) is { } credentials ? [credentials.Password, $"{credentials.Username}:{credentials.Password}"] : []);

    private void Sweep()
    {
        var now = _clock.UtcNow;
        foreach (var id in _entries.Where(entry => entry.Value.ExpiresAt <= now).Select(entry => entry.Key).ToList()) _entries.Remove(id);
        var wait = _entries.Count == 0 ? Timeout.InfiniteTimeSpan : _entries.Values.Min(entry => entry.ExpiresAt) - now + TimeSpan.FromSeconds(1);
        _expiry.Change(wait, Timeout.InfiniteTimeSpan);
    }
}
