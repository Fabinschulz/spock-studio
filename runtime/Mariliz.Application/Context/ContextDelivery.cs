using System.Globalization;
using System.Text.RegularExpressions;
using Mariliz.Core.Text;

namespace Mariliz.Application.Context;

public static class ContextChannels
{
    /// <summary>A ferramenta spock_context_bootstrap do servidor MCP.</summary>
    public const string McpTool = "ide.mcp";

    /// <summary>O resource spock://project/&lt;id&gt;/context do servidor MCP.</summary>
    public const string McpResource = "ide.resource";

    /// <summary>O hook de começo de sessão da IDE.</summary>
    public const string SessionHook = "ide.hook";

    public const string Cli = "cli";

    /// <summary>O pedido que a pessoa leva ao agente de código (a entrega da tarefa): o recorte sai do motor e chega ao agente pelo texto.</summary>
    public const string Handoff = "handoff";

    /// <summary>Um fluxo do próprio motor (o Boot, por exemplo): o pacote não sai para uma IDE nem para a pessoa.</summary>
    public const string Internal = "internal";

    /// <summary>Quem pediu não disse para quem era. Fica no registro assim, para a falta aparecer.</summary>
    public const string Unspecified = "unspecified";

    public const string None = "none";
}

/// <summary>
/// Para quem o pacote vai. Não decide o que entra nele (isso é do <see cref="ContextConsumer"/>): só fica no registro da entrega.
/// </summary>
/// <param name="Channel">Um dos <see cref="ContextChannels"/>.</param>
/// <param name="Client">Quem pediu dentro do canal: o nome que a IDE disse ter na conversa MCP (não conferido) ou o fluxo do motor.</param>
public sealed record ContextDestination(string Channel, string? Client = null)
{
    // Composição que não sai do motor (os sinais do hook por prompt, a validação): não é entrega e não vai para o registro.
    public static readonly ContextDestination None = new(ContextChannels.None);

    public static readonly ContextDestination Unspecified = new(ContextChannels.Unspecified);
}

/// <summary>Uma fonte que entrou no pacote, sem o texto: de onde veio e o bastante para dizer se o mesmo conteúdo foi entregue de novo.</summary>
/// <param name="Hash">Os 16 primeiros hex do SHA-256 do texto do item como saiu, já sem segredo.</param>
public sealed record ContextDeliverySource(
    string Section,
    string Source,
    string Ref,
    string Hash,
    string Classification,
    string Freshness,
    DateTimeOffset? ObservedAt);

/// <summary>Um item que ficou de fora, sem o texto: de onde seria, por que não entrou e o código estável do motivo (<see cref="OmissionCodes"/>).</summary>
public sealed record ContextDeliveryOmission(string Section, string Ref, string Code, string Reason);

/// <summary>
/// O que foi entregue num pacote de contexto (docs/project-brain/README.md §4.7): responde "com base em quê" sem guardar o texto.
/// O foco e as referências podem trazer caminhos do projeto e chaves de item; por isso o registro fica na pasta de dados, nunca no repositório.
/// </summary>
/// <param name="ComposedAt">Quando o pacote foi composto; antes de <paramref name="DeliveredAt"/> quando ele foi reaproveitado.</param>
/// <param name="IndexGeneration">A geração do índice de busca na entrega; nulo sem índice.</param>
/// <param name="PackageHash">Os 16 primeiros hex do SHA-256 do texto entregue: dois registros com o mesmo valor entregaram o mesmo pacote.</param>
/// <param name="Sources">Os itens que entraram, na ordem do pacote.</param>
/// <param name="Omitted">Quantos itens ficaram de fora pelo orçamento.</param>
/// <param name="RunId">A execução do Spock a que a entrega serve; nulo quando não houve (a IDE pediu por conta própria). Registros antigos não têm.</param>
/// <param name="TaskKey">A chave da tarefa (ABC-123) que a entrega atende; nulo sem tarefa.</param>
/// <param name="Role">O papel de quem recebeu (<see cref="ContextRoles"/>); nulo nos registros anteriores ao papel, que valem como implementer.</param>
/// <param name="OmittedItems">Cada item que ficou de fora, com o código e o motivo: o orçamento e também o limite do foco, o duplicado, a fonte fechada à IDE
/// e a seção que o papel não leva. Nulo nos registros anteriores, que só sabem a contagem de <paramref name="Omitted"/>.</param>
/// <param name="Selection">Peças used/skipped/empty (Fase 2 v1); nulo em registros anteriores.</param>
public sealed record ContextDeliveryRecord(
    string Id,
    DateTimeOffset DeliveredAt,
    string ProjectId,
    string Intent,
    ContextFocusInfo? Focus,
    ContextDestination Destination,
    ContextConsumer Consumer,
    string ContextVersion,
    string? IndexGeneration,
    int BudgetTokens,
    int UsedTokens,
    string TokenMethod,
    DateTimeOffset ComposedAt,
    bool Reused,
    string PackageHash,
    IReadOnlyList<ContextDeliverySource> Sources,
    int Omitted,
    string? RunId = null,
    string? TaskKey = null,
    string? Role = null,
    IReadOnlyList<ContextDeliveryOmission>? OmittedItems = null,
    IReadOnlyList<ContextSelectionEntry>? Selection = null)
{
    public static ContextDeliveryRecord Of(ContextPackage package, ContextDestination destination, ContextConsumer consumer, string? indexGeneration,
        DateTimeOffset deliveredAt, bool reused, ContextRole role = ContextRole.Implementer, ContextTaskRef? task = null) => new(
        ContextDeliveryIds.New(deliveredAt), deliveredAt, package.ProjectId, package.Intent, package.Focus, destination, consumer, package.ContextVersion,
        indexGeneration, package.BudgetTokens, package.UsedTokens, package.TokenMethod, package.ComposedAt, reused, Fingerprint(package.Text),
        [.. package.Items.Select(item => new ContextDeliverySource(item.Section, item.Source, item.Ref, Fingerprint(item.Text), item.Classification,
            item.Freshness, item.ObservedAt))],
        package.Omitted.Count, task?.RunId, task?.TaskKey, ContextRoles.NameOf(role),
        [.. package.Omitted.Concat(package.Skipped ?? []).Select(omission => new ContextDeliveryOmission(omission.Section, omission.Ref, omission.Code, omission.Reason))],
        ContextSelection.Of(package));

    private static string Fingerprint(string text) => Hashing.Sha256(text)[..16];
}

public static partial class ContextDeliveryIds
{
    public const string Prefix = "ctxd-";

    // O instante vem primeiro: a ordem dos nomes é a ordem das entregas, e a poda escolhe os mais antigos sem abrir arquivo.
    public static string New(DateTimeOffset at) =>
        $"{Prefix}{at.UtcDateTime.ToString("yyyyMMdd'T'HHmmssfff'Z'", CultureInfo.InvariantCulture)}-{Guid.NewGuid().ToString("N")[..8]}";

    // O id vira nome de arquivo: só o formato exato passa.
    public static bool IsValid(string? value) => value is not null && IdPattern().IsMatch(value);

    [GeneratedRegex(@"^ctxd-\d{8}T\d{9}Z-[0-9a-f]{8}$")]
    private static partial Regex IdPattern();
}

public interface IContextDeliveryStore
{
    void Append(ContextDeliveryRecord record);

    // Da mais nova para a mais antiga.
    IReadOnlyList<ContextDeliveryRecord> List(string projectId, int? limit = null);

    ContextDeliveryRecord? Find(string projectId, string deliveryId);

    // Da mais nova para a mais antiga, sem abrir arquivo: é o que decide se vale podar e o que sai.
    IReadOnlyList<string> ListIds(string projectId);

    IReadOnlyList<string> Projects();

    // Falso quando não havia o que apagar.
    bool Delete(string projectId, string deliveryId);
}

/// <summary>
/// Quantas entregas ficam por projeto, no mesmo desenho da retenção do Boot: passando do limite com folga, saem as mais antigas.
/// </summary>
public static class ContextDeliveryRetention
{
    public const int Keep = 300;

    // Poda em lote: listar a pasta é barato, e apagar um arquivo a cada entrega não é.
    public const int Slack = 30;

    public static void PruneIfNeeded(IContextDeliveryStore store, string projectId)
    {
        try
        {
            var ids = store.ListIds(projectId);
            if (ids.Count <= Keep + Slack) return;
            foreach (var id in ids.Skip(Keep)) store.Delete(projectId, id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Arquivo travado agora: a poda é um favor e o pacote já foi entregue. A próxima tentativa recolhe o que sobrou.
        }
    }

    // Ao subir o motor: todos os projetos, até o limite exato. Devolve quantos registros saíram.
    public static int Apply(IContextDeliveryStore store)
    {
        var removed = 0;
        try
        {
            foreach (var projectId in store.Projects())
                foreach (var id in store.ListIds(projectId).Skip(Keep))
                    if (store.Delete(projectId, id)) removed++;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Idem: fica para a próxima subida.
        }
        return removed;
    }
}
