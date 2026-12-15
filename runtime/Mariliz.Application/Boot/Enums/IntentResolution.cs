namespace Mariliz.Application.Boot;

public enum IntentResolution
{
    Resolved,
    NeedsClarification,
    NoMatch,
    /// <summary>Pedido fora do produto: não é sobre o projeto (bate-papo genérico, clima, etc.).</summary>
    OutOfScope
}
