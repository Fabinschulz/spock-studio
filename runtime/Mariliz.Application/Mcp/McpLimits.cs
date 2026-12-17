namespace Mariliz.Application.Mcp;

/// <param name="CallsPerWindow">Quantas chamadas da mesma ferramenta, numa mesma conexão, cabem em uma janela.</param>
/// <param name="Window">A janela do limite de taxa.</param>
/// <param name="CallTimeout">O prazo global de uma chamada de ferramenta; passado dele, a chamada volta como TIMEOUT em vez de pendurar.</param>
public sealed record McpLimits(int CallsPerWindow, TimeSpan Window, TimeSpan CallTimeout)
{
    public const string CallsVariable = "SPOCK_MCP_RATE_CALLS";
    public const string WindowVariable = "SPOCK_MCP_RATE_WINDOW_SECONDS";
    public const string TimeoutVariable = "SPOCK_MCP_CALL_TIMEOUT_SECONDS";

    // Conservador: um agente que lê de verdade raramente passa de uma chamada por segundo na mesma ferramenta; mais que isso é laço.
    public static McpLimits Default { get; } = new(60, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(180));

    // Valor ausente ou fora do intervalo cai no padrão: uma variável errada nunca desliga o limite nem derruba o servidor.
    public static McpLimits FromEnvironment(Func<string, string?> read) => new(
        Read(read, CallsVariable, 1, 10_000, Default.CallsPerWindow),
        TimeSpan.FromSeconds(Read(read, WindowVariable, 1, 3_600, (int)Default.Window.TotalSeconds)),
        TimeSpan.FromSeconds(Read(read, TimeoutVariable, 5, 3_600, (int)Default.CallTimeout.TotalSeconds)));

    private static int Read(Func<string, string?> read, string name, int min, int max, int fallback) =>
        int.TryParse(read(name), out var value) && value >= min && value <= max ? value : fallback;
}

// Janela deslizante por ferramenta: a conexão é um processo só (uma sessão de IDE), então o contador vive no dispatcher.
internal sealed class McpRateLimiter(McpLimits limits, TimeProvider time)
{
    private readonly Dictionary<string, Queue<long>> calls = new(StringComparer.Ordinal);
    private readonly object gate = new();

    // Zero quando a chamada cabe (e já a conta); senão, quantos segundos faltam para a mais antiga sair da janela.
    public int TryAcquire(string tool)
    {
        var now = time.GetTimestamp();
        var window = (long)(limits.Window.TotalSeconds * time.TimestampFrequency);
        lock (gate)
        {
            if (!calls.TryGetValue(tool, out var queue)) calls[tool] = queue = new Queue<long>();
            while (queue.Count > 0 && now - queue.Peek() >= window) queue.Dequeue();
            if (queue.Count >= limits.CallsPerWindow)
            {
                var wait = (queue.Peek() + window - now) / (double)time.TimestampFrequency;
                return Math.Max(1, (int)Math.Ceiling(wait));
            }
            queue.Enqueue(now);
            return 0;
        }
    }
}
