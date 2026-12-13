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

/// <param name="Label">Como a pessoa chama este tipo de token.</param>
/// <param name="Hint">O que o token alcança e o que o Spock faz com ele.</param>
/// <param name="Scopes">Os escopos que a pessoa precisa marcar ao criar o token.</param>
/// <param name="PublishScopes">Os escopos a mais, só para quem quer que o Spock publique no provedor (comentar, criar defeito). Vazio quando o conector não escreve.</param>
public sealed record ConnectorScopedToken(string Label, string Hint, IReadOnlyList<string> Scopes, IReadOnlyList<string>? PublishScopes = null);

/// <param name="Label">Como a pessoa chama o login com a conta do provedor.</param>
/// <param name="Hint">O que o login faz e o que o Spock guarda.</param>
/// <param name="Settings">Os campos do formulário que este acesso pede: não há credencial a colar.</param>
/// <param name="Scopes">Os escopos que o Spock pede ao entrar.</param>
/// <param name="Limits">O que este acesso não entrega, dito na tela antes de a pessoa escolher.</param>
public sealed record ConnectorOAuth(string Label, string Hint, IReadOnlyList<ConnectorField> Settings, IReadOnlyList<string> Scopes, IReadOnlyList<string> Limits);

/// <param name="Cli">Nulo quando o conector só se conecta com uma credencial colada.</param>
/// <param name="ScopedToken">Nulo quando o provedor só tem um tipo de token; senão, o token com escopos, que a pessoa escolhe ao lado do clássico.</param>
/// <param name="OAuth">Nulo quando o conector não entra pela conta do provedor.</param>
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
    ConnectorCli? Cli = null,
    ConnectorScopedToken? ScopedToken = null,
    // A política de nomes tiraria o «A» maiúsculo do meio («oAuth»); o contrato diz `oauth`, como `credentialSource: "oauth"`.
    [property: System.Text.Json.Serialization.JsonPropertyName("oauth")] ConnectorOAuth? OAuth = null);
