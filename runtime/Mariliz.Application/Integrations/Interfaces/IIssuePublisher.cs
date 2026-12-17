namespace Mariliz.Application.Integrations;

/// <summary>Uma escrita num provedor. Fica à parte de <see cref="IConnectorTransport"/> de propósito: quem só lê nunca recebe um transporte que escreve.</summary>
/// <param name="Method">POST.</param>
/// <param name="JsonBody">O corpo em JSON; nulo quando a escrita é um envio de arquivo.</param>
public sealed record ConnectorWriteRequest(string Method, Uri Url, IReadOnlyDictionary<string, string> Headers, string? JsonBody = null, ConnectorUpload? Upload = null);

public sealed record ConnectorUpload(string FileName, string ContentType, byte[] Content);

// Sem repetição automática: uma escrita que a rede cortou pode ter chegado, e repeti-la duplicaria o comentário ou o defeito.
public interface IConnectorWriteTransport
{
    Task<ConnectorResponse> SendAsync(ConnectorWriteRequest request, CancellationToken ct);
}

/// <param name="Kind">heading, paragraph ou list.</param>
/// <param name="Text">O texto do título ou do parágrafo.</param>
/// <param name="Items">Os itens, só na lista.</param>
public sealed record RichBlock(string Kind, string? Text = null, IReadOnlyList<string>? Items = null)
{
    public const string Heading = "heading";
    public const string Paragraph = "paragraph";
    public const string List = "list";

    public static RichBlock Title(string text) => new(Heading, text);

    public static RichBlock Para(string text) => new(Paragraph, text);

    public static RichBlock Bullets(IEnumerable<string> items) => new(List, null, [.. items]);
}

/// <param name="Allowed">Falso quando este acesso não escreve; <paramref name="Reason"/> diz por quê e o que fazer.</param>
public sealed record PublishAbility(bool Allowed, string? Reason);

/// <param name="Key">A chave da tarefa ou do defeito (APP-12).</param>
/// <param name="Url">O endereço para abrir no provedor.</param>
public sealed record PublishedIssue(string Key, string Url);

/// <summary>
/// Capacidade opcional de um conector: escrever uma issue (comentar, criar, anexar). Só o motor do aplicativo recebe um conector com
/// transporte de escrita; os MCPs que as IDEs usam montam o conector sem ele e nunca escrevem.
/// </summary>
public interface IIssuePublisher
{
    /// <summary>Decidida só pelas configurações da conexão: não consulta o provedor nem lê o segredo.</summary>
    PublishAbility Ability(IReadOnlyDictionary<string, string> settings);

    Task<PublishedIssue> AddCommentAsync(ConnectorAccess access, string issueKey, IReadOnlyList<RichBlock> body, CancellationToken ct);

    Task<PublishedIssue> CreateIssueAsync(
        ConnectorAccess access, string projectKey, string issueType, string summary, IReadOnlyList<RichBlock> body, IReadOnlyList<string> labels, CancellationToken ct);

    Task AttachFileAsync(ConnectorAccess access, string issueKey, string fileName, byte[] content, CancellationToken ct);

    /// <summary>
    /// Move a tarefa de "a fazer" para um status "em andamento" do fluxo do projeto. Devolve o nome do novo status, ou nulo quando nada foi
    /// movido: a tarefa já andou (em andamento ou concluída) ou o fluxo não tem transição direta para andamento. Nunca desfaz progresso.
    /// </summary>
    Task<string?> StartWorkAsync(ConnectorAccess access, string issueKey, CancellationToken ct);
}
