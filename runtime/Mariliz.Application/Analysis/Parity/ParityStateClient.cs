using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// Pede ao runtime de IA os estados de paridade de um par e confere o ack. Só lê: os estados são recalculados a cada pedido, a partir do
/// casamento guardado, das declarações que valem hoje e dos cenários observados, que o motor guarda e manda aqui. Quem chama já conferiu que os dois projetos estão
/// autorizados. Runtime fora do ar ou sem resposta no prazo volta como relatório com a limitação dita, não como exceção nem como lista vazia.
/// </summary>
public sealed class ParityStateClient(IParityStateRuntime runtime, string knowledgeRoot)
{
    public const string Timeout = "PARITY_STATE_TIMEOUT";

    // Classificar é uma leitura do arquivo do par: nos pares medidos fica em milésimos de segundo. O prazo cobre a subida do runtime de IA.
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    private readonly TimeSpan _deadline = Deadline;

    internal ParityStateClient(IParityStateRuntime runtime, string knowledgeRoot, TimeSpan deadline) : this(runtime, knowledgeRoot) => _deadline = deadline;

    /// <param name="inForce">As declarações que valem hoje, uma por assunto, na ordem em que foram gravadas.</param>
    /// <param name="observed">Os cenários observados nos dois lados, por par de capacidades; nulo quando nenhum foi.</param>
    public async Task<ParityStateReport> ReadAsync(ModernizationPair pair, IReadOnlyList<ParityDeclaration> inForce, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit,
        IReadOnlyList<ParityObservedFact>? observed = null)
    {
        if (limit is < 1 or > ParityMatchWire.MaxLimit)
            throw new EngineException(ParityMatchClient.LimitInvalid, $"O limite de itens por resposta fica entre 1 e {ParityMatchWire.MaxLimit}.");
        var parityId = Ids.New("pty-");
        var request = ParityStateWire.Request(parityId, pair, knowledgeRoot, limit, inForce, observed);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_deadline);
        try
        {
            return ParityStateWire.Read(await runtime.ParityStateAsync(request, deadline.Token), parityId, pair, limit, inForce, observed);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ParityStateWire.Unknown(pair, limit, answered: false, Timeout, "O runtime de IA não respondeu no prazo: os estados de paridade do par não foram lidos.");
        }
        catch (EngineException ex) when (ex.Code == ParitySpaceClient.RuntimeUnavailable)
        {
            return ParityStateWire.Unknown(pair, limit, answered: false, ParitySpaceClient.RuntimeUnavailable, $"O runtime de IA está fora do ar: os estados de paridade do par não foram lidos. {ex.Message}");
        }
    }
}
