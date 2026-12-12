namespace Mariliz.Application.Context;

/// <summary>
/// Os pacotes já compostos neste processo (docs/project-brain/README.md §4.7). Um pacote vale para o mesmo pedido enquanto o
/// <c>contextVersion</c> e a geração do índice forem os de quando ele foi composto; o foco faz parte do pedido. Em memória e por processo: o
/// aplicativo e o servidor MCP de cada IDE têm cada um o seu, e o hook de sessão, que nasce e morre a cada chamada, não tem nenhum.
/// </summary>
public sealed class ContextPackageCache(int capacity = ContextPackageCache.DefaultCapacity)
{
    public const int DefaultCapacity = 64;

    // O frescor das fontes, os números da gestão e o estado dos arquivos ficam fora do contextVersion de propósito (senão ele mudaria a cada
    // sincronização). Sem um teto de idade, o pacote reaproveitado diria "em dia" de um dado que já envelheceu ou já foi sincronizado de novo.
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(2);

    /// <param name="Focus">O foco já normalizado, com o tipo (caminho ou item); nulo sem foco.</param>
    /// <param name="Question">O texto da pergunta já conferido: sem foco ele é a consulta da evidência, e com ele o tipo reordena o pacote. Só em memória.</param>
    /// <param name="Role">Quem usa o pacote: dois papéis têm seções diferentes, então são dois pacotes.</param>
    internal sealed record Key(string ProjectId, string Intent, int BudgetTokens, ContextConsumer Consumer, string? Focus, string? Question = null,
        ContextRole Role = ContextRole.Implementer);

    private sealed record Entry(ContextPackage Package, string? IndexGeneration, long Order);

    private readonly object _gate = new();
    private readonly Dictionary<Key, Entry> _entries = [];
    private long _order;

    public int Count
    {
        get { lock (_gate) return _entries.Count; }
    }

    internal ContextPackage? Find(Key key, string contextVersion, string? indexGeneration, DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry)) return null;
            var age = now - entry.Package.ComposedAt;
            if (entry.Package.ContextVersion == contextVersion && entry.IndexGeneration == indexGeneration && age >= TimeSpan.Zero && age <= MaxAge)
                return entry.Package;
            _entries.Remove(key);
            return null;
        }
    }

    internal void Store(Key key, ContextPackage package, string? indexGeneration)
    {
        lock (_gate)
        {
            _entries[key] = new Entry(package, indexGeneration, ++_order);
            if (_entries.Count > capacity) _entries.Remove(_entries.MinBy(pair => pair.Value.Order).Key);
        }
    }
}
