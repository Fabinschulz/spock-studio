using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Management.Impact;

/// <summary>
/// Pede ao runtime de IA o impacto de uma mudança grande e confere o ack. Só lê o índice do projeto: não grava nada, não aprova nem
/// abre execução. Sem modelo configurado o pedido vai sem modelo e o resultado volta sem narrativa, com o aviso do runtime.
/// </summary>
public sealed class ChangeImpactClient(IChangeImpactRuntime runtime, IModelAccess? models = null)
{
    // O teto do runtime com modelo mais a folga de rede; passar dele é falha dita, não espera infinita.
    private static readonly TimeSpan Deadline = TimeSpan.FromMilliseconds(ChangeImpactWire.MaxMillisecondsWithModel + 10_000);

    public async Task<ChangeImpact> AnalyzeAsync(string projectId, string knowledgeRoot, ChangeToAnalyze change, CancellationToken ct)
    {
        var impactId = Ids.New("imp-");
        var executionId = Ids.New("ex-");
        var grant = models is { Configured: true } ? models.Open(executionId, ModelPurposes.Workflow) : null;
        try
        {
            var request = ChangeImpactWire.Request(impactId, executionId, projectId, knowledgeRoot, change, grant);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(Deadline);
            try
            {
                return ChangeImpactWire.Read(await runtime.AnalyzeImpactAsync(request, _ => { }, deadline.Token), impactId);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                throw new EngineException("IMPACT_TIMEOUT", "A análise de impacto passou do prazo.");
            }
        }
        finally
        {
            if (grant is not null) models!.Close(executionId);
        }
    }
}
