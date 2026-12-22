namespace Mariliz.Application.Planning;

/// <summary>Os sinais de um item já lidos: arquivos e módulos que ele toca, e o que o texto diz.</summary>
internal sealed record ItemFacts(
    PlanItemInput Item,
    IReadOnlyList<string> CitedFiles,
    IReadOnlyList<string> CitedDirectories,
    IReadOnlyList<string> Missing,
    IReadOnlyList<string> Probable,
    IReadOnlyList<string> Impacted,
    IReadOnlyList<string> Modules,
    IReadOnlyList<string> Components,
    KeywordHit? Migration,
    KeywordHit? Contract,
    ItemImpact? Impact = null)
{
    public string Key => Item.Key;

    public bool HasFileSignal => CitedFiles.Count > 0 || Probable.Count > 0;

    public IEnumerable<string> AllFiles => CitedFiles.Concat(Probable);
}

/// <summary>Um pré-requisito declarado de um item que está fora da seleção.</summary>
internal sealed record OutsidePrerequisite(string Key, string Status, string Category, string LinkType);

/// <summary>O grafo da seleção: arestas com a evidência de cada uma, ciclos e alcance pela ordem.</summary>
internal sealed class PlanGraph
{
    private readonly Dictionary<string, EdgeBuilder> _edges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _successors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> _predecessors = new(StringComparer.Ordinal);
    private Dictionary<string, HashSet<string>>? _reach;

    public PlanGraph(IEnumerable<string> keys)
    {
        foreach (var key in keys)
        {
            _successors[key] = new HashSet<string>(StringComparer.Ordinal);
            _predecessors[key] = new HashSet<string>(StringComparer.Ordinal);
        }
    }

    public IReadOnlyDictionary<string, List<OutsidePrerequisite>> Outside { get; } = new Dictionary<string, List<OutsidePrerequisite>>(StringComparer.Ordinal);

    public void AddOutside(string key, OutsidePrerequisite prerequisite)
    {
        var map = (Dictionary<string, List<OutsidePrerequisite>>)Outside;
        if (!map.TryGetValue(key, out var list)) map[key] = list = [];
        if (!list.Any(existing => existing.Key == prerequisite.Key)) list.Add(prerequisite);
    }

    /// <summary><paramref name="from"/> termina antes de <paramref name="to"/> começar.</summary>
    public void AddOrdered(string from, string to, string kind, PlanEvidence evidence)
    {
        if (from == to) return;
        Edge(from, to, kind, ordered: true, conflict: false).Evidence.Add(evidence);
        _successors[from].Add(to);
        _predecessors[to].Add(from);
        _reach = null;
    }

    public void AddUnordered(string a, string b, string kind, bool conflict, PlanEvidence evidence)
    {
        if (a == b) return;
        var (from, to) = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
        Edge(from, to, kind, ordered: false, conflict).Evidence.Add(evidence);
    }

    public bool HasUnordered(string a, string b, string kind)
    {
        var (from, to) = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
        return _edges.ContainsKey(Id(from, to, kind, false));
    }

    public IReadOnlyCollection<string> Predecessors(string key) => _predecessors[key];

    public IReadOnlyCollection<string> Successors(string key) => _successors[key];

    /// <summary>Um deles termina antes do outro, direta ou indiretamente: o par já está em sequência.</summary>
    public bool Ordered(string a, string b)
    {
        var reach = Reach();
        return reach[a].Contains(b) || reach[b].Contains(a);
    }

    public IReadOnlyList<PlanEdge> Edges() =>
    [
        .. _edges.Values
            .OrderBy(edge => edge.From, StringComparer.Ordinal).ThenBy(edge => edge.To, StringComparer.Ordinal).ThenBy(edge => edge.Kind, StringComparer.Ordinal)
            .Select(edge => new PlanEdge(edge.From, edge.To, edge.Kind, edge.Ordered, edge.Conflict, [.. edge.Evidence.DistinctBy(item => item.Detail, StringComparer.Ordinal)]))
    ];

    public IEnumerable<PlanEdge> EdgesBetween(string a, string b)
    {
        var (from, to) = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
        return _edges.Values.Where(edge => (edge.From == from && edge.To == to) || (edge.From == to && edge.To == from))
            .Select(edge => new PlanEdge(edge.From, edge.To, edge.Kind, edge.Ordered, edge.Conflict, [.. edge.Evidence]));
    }

    public IEnumerable<PlanEdge> EdgesOf(string key) =>
        _edges.Values.Where(edge => edge.From == key || edge.To == key)
            .OrderBy(edge => edge.From, StringComparer.Ordinal).ThenBy(edge => edge.To, StringComparer.Ordinal).ThenBy(edge => edge.Kind, StringComparer.Ordinal)
            .Select(edge => new PlanEdge(edge.From, edge.To, edge.Kind, edge.Ordered, edge.Conflict, [.. edge.Evidence.DistinctBy(item => item.Detail, StringComparer.Ordinal)]));

    /// <summary>Os ciclos pela ordem (componentes fortemente conectados de mais de um item, ou um item que depende de si mesmo).</summary>
    public IReadOnlyList<IReadOnlyList<string>> Cycles()
    {
        var index = 0;
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        var low = new Dictionary<string, int>(StringComparer.Ordinal);
        var onStack = new HashSet<string>(StringComparer.Ordinal);
        var stack = new Stack<string>();
        var cycles = new List<IReadOnlyList<string>>();

        void Visit(string node)
        {
            indices[node] = low[node] = index++;
            stack.Push(node);
            onStack.Add(node);
            foreach (var next in _successors[node].Order(StringComparer.Ordinal))
            {
                if (!indices.ContainsKey(next))
                {
                    Visit(next);
                    low[node] = Math.Min(low[node], low[next]);
                }
                else if (onStack.Contains(next)) low[node] = Math.Min(low[node], indices[next]);
            }
            if (low[node] != indices[node]) return;
            var component = new List<string>();
            string member;
            do
            {
                member = stack.Pop();
                onStack.Remove(member);
                component.Add(member);
            } while (member != node);
            if (component.Count > 1) cycles.Add([.. component.Order(StringComparer.Ordinal)]);
        }

        foreach (var key in _successors.Keys.Order(StringComparer.Ordinal))
            if (!indices.ContainsKey(key)) Visit(key);
        return [.. cycles.OrderBy(cycle => cycle[0], StringComparer.Ordinal)];
    }

    private Dictionary<string, HashSet<string>> Reach()
    {
        if (_reach is not null) return _reach;
        var reach = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var start in _successors.Keys)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var pending = new Stack<string>(_successors[start]);
            while (pending.Count > 0)
            {
                var node = pending.Pop();
                if (!seen.Add(node)) continue;
                foreach (var next in _successors[node]) pending.Push(next);
            }
            reach[start] = seen;
        }
        return _reach = reach;
    }

    private EdgeBuilder Edge(string from, string to, string kind, bool ordered, bool conflict)
    {
        var id = Id(from, to, kind, ordered);
        if (!_edges.TryGetValue(id, out var edge)) _edges[id] = edge = new EdgeBuilder(from, to, kind, ordered, conflict);
        return edge;
    }

    private static string Id(string from, string to, string kind, bool ordered) => $"{from}|{to}|{kind}|{(ordered ? 'o' : 'u')}";

    private sealed class EdgeBuilder(string from, string to, string kind, bool ordered, bool conflict)
    {
        public string From { get; } = from;
        public string To { get; } = to;
        public string Kind { get; } = kind;
        public bool Ordered { get; } = ordered;
        public bool Conflict { get; } = conflict;
        public List<PlanEvidence> Evidence { get; } = [];
    }
}
