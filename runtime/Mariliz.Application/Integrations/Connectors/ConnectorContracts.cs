namespace Mariliz.Application.Integrations;

public sealed record ConnectorRequest(Uri Url, IReadOnlyDictionary<string, string> Headers);

/// <param name="Headers">Nomes em minúsculas.</param>
public sealed record ConnectorResponse(int Status, IReadOnlyDictionary<string, string> Headers, string Body);

public sealed class ConnectorTransportException(string message) : Exception(message);

// Existe só durante a chamada.
public sealed record ConnectorAccess(IReadOnlyDictionary<string, string> Settings, string Secret);

public sealed record ConnectionProbe(string Account, IReadOnlyList<string> Scopes);

public sealed record ResourceProbe(string Resource, string Name);

/// <param name="Page">Válida só dentro da mesma execução.</param>
public sealed record SyncCursor(DateTimeOffset? UpdatedSince, string? Page);

public sealed record SyncPage(IReadOnlyList<WorkItem> Items, string? Next);

public sealed record ConnectorField(string Name, string Label, string Hint);

public sealed record ConnectorDataKind(string Id, string Label);

/// <param name="Label">Como a pessoa chama a ferramenta de linha de comando cujo login o conector pode usar.</param>
/// <param name="Hint">O que a pessoa precisa ter feito antes e o que o Spock faz com o login.</param>
public sealed record ConnectorCli(string Label, string Hint);

/// <param name="Cli">Nulo quando o conector só se conecta com uma credencial colada.</param>
public sealed record ConnectorDescriptor(
    string Provider,
    string Name,
    string Version,
    IReadOnlyList<ConnectorField> Settings,
    ConnectorField Secret,
    ConnectorField Resource,
    IReadOnlyList<ConnectorDataKind> DataKinds,
    string ScopesNote,
    string Impact = ImpactKinds.Read,
    ConnectorCli? Cli = null);
