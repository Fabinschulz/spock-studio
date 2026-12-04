namespace Mariliz.Application.Execution;

// O provedor fica gravado ao lado do modelo para o histórico não depender da lista de provedores de hoje. Nulo quando o modelo não pertencia a nenhum.
public sealed class JournalModelLine
{
    public string Purpose { get; set; } = "";
    public string? Provider { get; set; }
    public string Model { get; set; } = "";
    public int Calls { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }

    // Soma dos DurationMs das chamadas desta linha; 0 em diários de antes da telemetria.
    public long DurationMs { get; set; }
}
