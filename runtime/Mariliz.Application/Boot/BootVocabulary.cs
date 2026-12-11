namespace Mariliz.Application.Boot;

public static class BootDomains
{
    public const string Engineering = "engineering";
    public const string Standards = "standards";
    public const string Management = "management";
    public const string Infrastructure = "infrastructure";
    public const string Ideas = "ideas";
    public const string Ai = "ai";
    public const string Connections = "connections";
    public const string Platform = "platform";

    public static readonly IReadOnlyList<string> All =
        [Engineering, Standards, Management, Infrastructure, Ideas, Ai, Connections, Platform];
}

public static class BootStates
{
    public const string Created = "created";
    public const string Interpreting = "interpreting";
    public const string AwaitingClarification = "awaitingClarification";
    public const string Preparing = "preparing";
    public const string Planned = "planned";
    public const string Executing = "executing";
    public const string Completed = "completed";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
    public const string Interrupted = "interrupted";

    public static bool IsTerminal(string state) => state is Completed or Failed or Cancelled or Interrupted or AwaitingClarification;

    // Um Boot que o motor deixou nestes estados não vai terminar sozinho.
    public static bool IsLive(string state) => state is Created or Interpreting or Preparing or Planned or Executing;
}

// O que aconteceu com o segundo estágio do reconhecimento (o modelo). O estado fica no registro de todo pedido em texto livre.
public static class ModelStages
{
    // Não era caso de chamar o modelo: o léxico resolveu, ou a pessoa escolheu a capacidade, ou não havia texto.
    public const string Skipped = "skipped";
    // Era caso, mas não há provedor de modelo configurado (ou esta sessão do motor não tem o estágio).
    public const string Unavailable = "unavailable";
    // O modelo foi chamado e a resposta não serviu (erro, prazo, formato fora do contrato). O resultado é o do léxico.
    public const string Failed = "failed";
    // O modelo respondeu dentro do contrato. Se ele propôs algo, a origem da intenção é "model".
    public const string Used = "used";
}

public static class BootOutcomes
{
    public const string Answered = "answered";
    public const string Prepared = "prepared";
    public const string Handoff = "handoff";
    public const string NeedsClarification = "needsClarification";
    public const string NeedsInput = "needsInput";
    public const string Unsupported = "unsupported";
    public const string Failed = "failed";
}

public static class StepStatuses
{
    public const string Pending = "pending";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Skipped = "skipped";
    public const string Failed = "failed";
    public const string Blocked = "blocked";
}

public static class StepKinds
{
    public const string Check = "check";
    public const string Context = "context";
    public const string Index = "index";
    public const string Capability = "capability";
    public const string Handoff = "handoff";
}
