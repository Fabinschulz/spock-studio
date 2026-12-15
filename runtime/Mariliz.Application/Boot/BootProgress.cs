using System.Text.Json.Nodes;

namespace Mariliz.Application.Boot;

/// <summary>
/// Onde o Boot publica o andamento de um pedido enquanto ele roda: o tipo do evento e os dados. Só o que de fato aconteceu
/// sai por aqui (uma transição gravada, um passo que começou ou terminou); a interface não precisa adivinhar o que falta.
/// </summary>
public delegate void BootProgressSink(string type, JsonObject data);

/// <summary>Os tipos de evento de andamento do Boot, no mesmo canal de eventos do motor.</summary>
public static class BootProgressEvents
{
    /// <summary>Cada transição gravada no registro: <c>bootId</c>, <c>state</c>, <c>stepId</c>, <c>note</c>.</summary>
    public const string State = "boot.state";
    /// <summary>O plano, assim que existe: <c>bootId</c> e <c>steps</c> (id, título, tipo, situação).</summary>
    public const string Plan = "boot.plan";
    /// <summary>Um passo que começou ou terminou: <c>bootId</c>, <c>id</c>, <c>title</c>, <c>status</c>, <c>summary</c>.</summary>
    public const string Step = "boot.step";
}
