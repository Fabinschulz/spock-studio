using Mariliz.Application.Execution;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Analysis.Parity;

/// <summary>
/// Pede ao runtime de IA o casamento determinístico de um par e confere o ack. Quem chama já conferiu que os dois projetos estão autorizados:
/// aqui só vão os dois ids e a raiz dos índices, nunca pasta de projeto. Runtime fora do ar ou sem resposta no prazo volta como relatório com a
/// limitação dita, não como exceção nem como lista vazia.
/// </summary>
public sealed class ParityMatchClient(IParityMatchRuntime runtime, string knowledgeRoot)
{
    public const string Timeout = "PARITY_MATCH_TIMEOUT";
    public const string LimitInvalid = "PARITY_MATCH_LIMIT_INVALID";

    // Calcular lê o levantamento inteiro dos dois índices; nos pares medidos fica abaixo de um segundo. O prazo cobre a subida do runtime de IA.
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(120);

    private readonly TimeSpan _deadline = Deadline;

    internal ParityMatchClient(IParityMatchRuntime runtime, string knowledgeRoot, TimeSpan deadline) : this(runtime, knowledgeRoot) => _deadline = deadline;

    /// <summary>O casamento guardado, se vale para as revisões de hoje dos dois índices. Só lê.</summary>
    public Task<ParityMatchReport> ReadAsync(ModernizationPair pair, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit) => AskAsync(pair, ParityMatchActions.Read, limit, ct);

    /// <summary>Abre o espaço se preciso e calcula o casamento, ou devolve o guardado quando ele ainda vale. Grava só no arquivo do par.</summary>
    public Task<ParityMatchReport> RunAsync(ModernizationPair pair, CancellationToken ct, int limit = ParityMatchWire.DefaultLimit) => AskAsync(pair, ParityMatchActions.Run, limit, ct);

    private async Task<ParityMatchReport> AskAsync(ModernizationPair pair, string action, int limit, CancellationToken ct)
    {
        if (limit is < 1 or > ParityMatchWire.MaxLimit)
            throw new EngineException(LimitInvalid, $"O limite de correspondências por resposta fica entre 1 e {ParityMatchWire.MaxLimit}.");
        var parityId = Ids.New("pty-");
        var request = ParityMatchWire.Request(parityId, pair, action, knowledgeRoot, limit);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(_deadline);
        try
        {
            return ParityMatchWire.Read(await runtime.ParityMatchAsync(request, deadline.Token), parityId, pair, action, limit);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ParityMatchWire.Unknown(pair, action, limit, answered: false, Timeout, "O runtime de IA não respondeu no prazo: o casamento do par não foi lido.");
        }
        catch (EngineException ex) when (ex.Code == ParitySpaceClient.RuntimeUnavailable)
        {
            return ParityMatchWire.Unknown(pair, action, limit, answered: false, ParitySpaceClient.RuntimeUnavailable, $"O runtime de IA está fora do ar: o casamento do par não foi lido. {ex.Message}");
        }
    }
}
