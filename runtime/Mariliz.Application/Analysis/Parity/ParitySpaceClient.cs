using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// Pede ao runtime de IA o espaço de comparação de um par e confere o ack. Quem chama já conferiu que os dois projetos estão autorizados:
/// aqui só vão os dois ids e a raiz dos índices, nunca pasta de projeto. Runtime fora do ar ou sem resposta no prazo volta como relatório com
/// a limitação dita, não como exceção nem como estado vazio.
/// </summary>
public sealed class ParitySpaceClient(IParitySpaceRuntime runtime, string knowledgeRoot)
{
    public const string RuntimeUnavailable = "AI_RUNTIME_UNAVAILABLE";
    public const string Timeout = "PARITY_TIMEOUT";

    // Abrir dois índices e ler a revisão de cada um leva milissegundos; o prazo cobre a subida do runtime de IA.
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private readonly TimeSpan _deadline = Deadline;

    internal ParitySpaceClient(IParitySpaceRuntime runtime, string knowledgeRoot, TimeSpan deadline) : this(runtime, knowledgeRoot) => _deadline = deadline;

    public Task<ParitySpaceReport> StatusAsync(ModernizationPair pair, CancellationToken ct) => AskAsync(pair, ParityActions.Status, ct);

    /// <summary>Cria o espaço com a revisão do grafo de cada lado, ou o refaz se ficou desatualizado. Só grava no arquivo do par.</summary>
    public Task<ParitySpaceReport> OpenAsync(ModernizationPair pair, CancellationToken ct) => AskAsync(pair, ParityActions.Open, ct);

    /// <summary>Apaga o espaço do par. Não abre índice nenhum.</summary>
    public Task<ParitySpaceReport> DropAsync(ModernizationPair pair, CancellationToken ct) => AskAsync(pair, ParityActions.Drop, ct);

    private async Task<ParitySpaceReport> AskAsync(ModernizationPair pair, string action, CancellationToken ct)
    {
        var parityId = Ids.New("pty-");
        var request = ParitySpaceWire.Request(parityId, pair, action, knowledgeRoot);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_deadline);
        try
        {
            return ParitySpaceWire.Read(await runtime.ParitySpaceAsync(request, deadline.Token), parityId, pair, action);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ParitySpaceWire.Unknown(pair, action, answered: false, Timeout, "O runtime de IA não respondeu no prazo: o espaço de comparação não foi lido.");
        }
        catch (EngineException ex) when (ex.Code == RuntimeUnavailable)
        {
            return ParitySpaceWire.Unknown(pair, action, answered: false, RuntimeUnavailable, $"O runtime de IA está fora do ar: o espaço de comparação não foi lido. {ex.Message}");
        }
    }
}
