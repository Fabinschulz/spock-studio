namespace Mariliz.Application.Ports;

// Conjunto fechado: o que não for um destes é resposta fora do contrato.
public enum AckStatus
{
    Completed,
    Interrupted,
    Failed
}
