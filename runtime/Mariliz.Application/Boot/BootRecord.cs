using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Mariliz.Application.Context;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Core.Text;

namespace Mariliz.Application.Boot;

public sealed class BootStep
{
    public string Id { get; set; } = "";
    public string Kind { get; set; } = StepKinds.Check;
    public string Title { get; set; } = "";
    public string? CapabilityId { get; set; }
    public string? Method { get; set; }
    public List<string> DependsOn { get; set; } = [];
    public OperationClass Operation { get; set; } = OperationClass.Read;
    public string Status { get; set; } = StepStatuses.Pending;
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string Summary { get; set; } = "";
    // O que o Boot tirou do pedido para a capacidade (período, quantidade). Só nomes que a ficha declara; ao executar, de novo dentro da faixa.
    public Dictionary<string, int> Arguments { get; set; } = [];
    // Filtros de texto fechado (estado, tipo, categoria). O valor que a ficha não declara não sai do registro.
    // Vazio não entra no JSON: o registro antigo continua igual, e a interface não ganha um campo novo sem uso.
    [JsonIgnore]
    public Dictionary<string, List<string>> Filters { get; set; } = [];

    [JsonPropertyName("filters")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, List<string>>? StoredFilters
    {
        get => Filters.Count == 0 ? null : Filters;
        set => Filters = value ?? [];
    }
    public List<string> ArgumentNotes { get; set; } = [];
    // Linhas que o motor leu do resultado da capacidade; o texto nunca é escrito por modelo.
    public List<string> Evidence { get; set; } = [];
    // O parecer de cada juiz, só em passo de revisão; ausente nos demais e nos registros antigos.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<JudgeVerdictLine>? Judges { get; set; }
    public string? ErrorCode { get; set; }
}

public sealed class BootPlan
{
    public string Objective { get; set; } = "";
    public string? Domain { get; set; }
    public List<string> Capabilities { get; set; } = [];
    public OperationClass Operation { get; set; } = OperationClass.Read;
    public AutonomyLevel RequiredLevel { get; set; } = AutonomyLevel.Observation;
    public List<string> Approvals { get; set; } = [];
    public List<string> Risks { get; set; } = [];
    public List<string> SuccessCriteria { get; set; } = [];
    public string ExpectedResult { get; set; } = "";
}

public sealed class BootAlternative
{
    public string CapabilityId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Reason { get; set; } = "";
}

public sealed class BootResult
{
    public string Outcome { get; set; } = BootOutcomes.Prepared;
    public string Headline { get; set; } = "";
    public List<string> Done { get; set; } = [];
    public List<string> Consulted { get; set; } = [];
    public List<string> Changes { get; set; } = [];
    public List<string> Validations { get; set; } = [];
    public List<string> Problems { get; set; } = [];
    public List<string> Pending { get; set; } = [];
    public string? NextStep { get; set; }
    public string? Route { get; set; }
    public string? RouteLabel { get; set; }
    public List<BootAlternative> Alternatives { get; set; } = [];
    /// <summary>Peças used/skipped/empty do passo de contexto; omitido em Boots antigos.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ContextSelectionEntry>? Selection { get; set; }
    /// <summary>Métodos/passos que o Boot consultou de fato. Ausente em Boots anteriores à observabilidade.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? ToolsConsulted { get; set; }
    /// <summary>Sinal honesto do modelo no reconhecimento do Boot. Ausente em Boots anteriores à observabilidade.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BootModelObservability? Model { get; set; }
    /// <summary>Sinal honesto dos juízes: só se este Boot concluiu quality.review_*. Ausente em Boots anteriores.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BootJudgesObservability? Judges { get; set; }
    /// <summary>Refs de anexos do pedido (sem bytes). Ausente em Boots anteriores.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<BootRequestAttachmentRef>? AttachmentRefs { get; set; }
    /// <summary>Estado honesto do Harness no projeto. Ausente em Boots anteriores.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BootHarnessObservability? Harness { get; set; }
}

/// <summary>
/// Observabilidade do modelo no Boot: estágio do reconhecimento, provedor configurado se conhecido, e id do modelo só quando
/// a chamada gravou. Nunca inventa o modelo da sessão IDE.
/// </summary>
public sealed class BootModelObservability
{
    /// <summary>skipped, unavailable, failed ou used; nulo quando o Boot não tem intenção (Project Boot puro).</summary>
    public string? Stage { get; set; }
    /// <summary>Provedor padrão configurado no momento do Boot; nulo se desconhecido nesta sessão.</summary>
    public string? Provider { get; set; }
    /// <summary>Id do modelo que atendeu o reconhecimento; nulo = sem dado (nunca fabricado).</summary>
    public string? ModelId { get; set; }
}

/// <summary>
/// Observabilidade dos juízes no Boot: só o que um passo quality.review_* já gravou (resumo e notas do motor).
/// Sem revisão neste Boot, capabilityId e summary ficam nulos - nunca inventa veredito.
/// </summary>
/// <summary>Harness no momento do Boot: ausente, aplicado, drift (arquivos alterados/ausentes) ou desconhecido.</summary>
public sealed class BootHarnessObservability
{
    public string State { get; set; } = BootHarnessStates.Unknown;
    public int Modified { get; set; }
    public int Missing { get; set; }
    /// <summary>Resumo para a UI; nulo quando sem dado.</summary>
    public string? Summary { get; set; }
}

public sealed class BootJudgesObservability
{
    /// <summary>Capacidade quality.review_* concluída neste Boot; nulo = sem dado.</summary>
    public string? CapabilityId { get; set; }
    /// <summary>Resumo do motor da revisão (já inclui o parecer dos juízes); nulo = sem dado.</summary>
    public string? Summary { get; set; }
    /// <summary>Linhas de evidência do passo sobre juízes (ex. "Não rodaram: …"); vazio sem revisão.</summary>
    public List<string> Notes { get; set; } = [];
    /// <summary>O veredito de cada juiz que a revisão consultou; ausente sem revisão e nos registros antigos.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<JudgeVerdictLine>? Verdicts { get; set; }
}

// O gasto de modelo do reconhecimento de intenção (segundo estágio); o Boot não é uma execução, então o consumo fica no registro dele.
/// <param name="Model">Id que o provedor devolveu na chamada; nulo quando o estágio falhou antes ou em registros antigos.</param>
public sealed record BootModelUsage(
    int Calls,
    int InputTokens,
    int OutputTokens,
    string? Model = null);

public sealed class BootCheckpoint
{
    public DateTimeOffset At { get; set; }
    public string State { get; set; } = "";
    public string? StepId { get; set; }
    public string Note { get; set; } = "";
}

// Gravado a cada transição e a cada passo concluído, então sobrevive a uma queda; é o que o Boot de recuperação lê.
public sealed class BootRecord
{
    /// <summary>Quem acompanha este pedido enquanto roda. Fica só em memória: nunca entra no registro gravado.</summary>
    [JsonIgnore]
    internal BootProgressSink? Progress { get; set; }

    public string Id { get; set; } = "";
    // Sobe a cada gravação: quem lê sabe se o que tem é o mais novo.
    public int Version { get; set; }
    public BootMode Mode { get; set; } = BootMode.Request;
    // Quem iniciou: "ui", "mcp", "trigger"... Só o tipo, nunca a pessoa (o produto não tem identidade).
    public string Origin { get; set; } = "ui";
    public string? Source { get; set; }
    public string? ProjectId { get; set; }
    public string? StableProjectId { get; set; }
    public string State { get; set; } = BootStates.Created;
    public AutonomyLevel Autonomy { get; set; } = AutonomyLevel.Observation;
    public string? Request { get; set; }
    /// <summary>Metadados de anexos enviados com o pedido; ausente em Boots antigos.</summary>
    public List<BootRequestAttachmentRef> RequestAttachments { get; set; } = [];
    // O pedido tinha uma linha com cara de segredo: ela foi omitida antes de reconhecer a intenção e de gravar o registro.
    public bool RequestRedacted { get; set; }
    public string? Hint { get; set; }
    public IntentResult? Intent { get; set; }
    // Só no Boot que chamou o modelo; a recuperação não copia, para o mesmo gasto não contar duas vezes.
    public BootModelUsage? ModelUsage { get; set; }
    public BootPlan? Plan { get; set; }
    public List<BootStep> Steps { get; set; } = [];
    public List<BootCheckpoint> Checkpoints { get; set; } = [];
    public BootResult? Result { get; set; }
    // O contexto do projeto no começo: o Boot de recuperação compara com o de agora para dizer o que mudou.
    public string? ContextVersion { get; set; }
    /// <summary>Staging do passo de contexto até <see cref="BootResults.Build"/> copiar para <see cref="BootResult.Selection"/>.</summary>
    [JsonIgnore]
    public IReadOnlyList<ContextSelectionEntry>? ContextPieceSelection { get; set; }
    public string? RecoversBootId { get; set; }
    public string? RecoveredByBootId { get; set; }
    /// <summary>A conversa (ADR-0019) em que o motor grava o turno quando este Boot termina; ausente nos Boots que não vieram de uma conversa (IDE, rotina) e nos antigos.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SessionId { get; set; }
    /// <summary>O pedido retoma um que já está na conversa (a conexão que faltava voltou): só a resposta nova entra.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ContinuesTurn { get; set; }
    // As execuções (runId) que nasceram do handoff deste Boot, na ordem em que começaram; ausente quando nenhuma. Só referência, até o teto.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? RunIds { get; set; }
    public const int MaxRunIds = 20;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public string? ErrorCode { get; set; }
}

// O id e o projeto, sem o conteúdo: a pasta de dados sem projeto usa projectId nulo.
public readonly record struct BootRef(string? ProjectId, string Id);

public interface IBootStore
{
    void Save(BootRecord record);

    // projectId nulo é o Boot sem projeto (portfólio, conexões, modelos).
    BootRecord? Find(string? projectId, string bootId);

    // Do mais novo para o mais antigo.
    IReadOnlyList<BootRecord> List(string? projectId);

    // Todos os projetos, para achar o que a queda anterior deixou em andamento.
    IReadOnlyList<BootRecord> ListAll();

    // Ids sem abrir o arquivo. Quem varre na partida lê um a um: um arquivo travado não esconde os outros.
    IReadOnlyList<BootRef> ListIds();

    // Sem ler nenhum arquivo: é o que decide se vale podar.
    int Count(string? projectId);

    // Falso quando não havia o que apagar.
    bool Delete(string? projectId, string bootId);
}

public static partial class BootIds
{
    public const string Prefix = "boot-";

    public static string New() => Ids.New(Prefix);

    // O id vira nome de arquivo: só o formato exato passa.
    public static bool IsValid(string? value) => value is not null && IdPattern().IsMatch(value);

    // O Boot que originou uma execução ou tarefa: o id é só referência. Um Boot que não existe mais aparece no rastro como não encontrado,
    // em vez de impedir o pedido, que já está em curso.
    public static string? Optional(string? value)
    {
        if (value is null) return null;
        if (!IsValid(value)) throw new EngineException(ProtocolErrorCodes.InvalidParams, "'bootId' precisa ser o id de um Boot (boot-...).");
        return value;
    }

    [GeneratedRegex("^boot-[0-9a-f]{12}$")]
    private static partial Regex IdPattern();
}
