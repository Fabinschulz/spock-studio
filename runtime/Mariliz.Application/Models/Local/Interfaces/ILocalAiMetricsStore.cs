namespace Mariliz.Application.Models.Local;

// Ultimos registros de lease local (RF-009). Falha de gravacao nunca quebra o pedido.
public interface ILocalAiMetricsStore
{
    void Append(LocalAiMetricRecord record);
    IReadOnlyList<LocalAiMetricRecord> Recent(int limit = 20);
}
