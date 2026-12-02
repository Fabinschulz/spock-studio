using System.Globalization;
using Mariliz.Application.Integrations;
using Mariliz.Application.Quality;

namespace Mariliz.Application.Mcp;

/// <summary>
/// O que a política do vínculo da origem de uma revisão libera à IDE: a origem (nível Items) e o texto dos critérios de aceite (nível Full).
/// Sem origem, os critérios são da própria pessoa e saem como estão. É a regra única de spock_delivery_check e da intenção delivery.
/// </summary>
/// <param name="Withheld">A revisão partiu de um item que a política não libera: o item não é entregue, nem pelo nome.</param>
internal sealed record DeliveryRelease(ReviewOrigin? Origin, bool CriteriaText, bool Withheld)
{
    public const string NotReleased = "A política deste vínculo não libera o item à IDE.";

    public string? Note => Withheld ? NotReleased : null;

    // Vínculo que sumiu, ou que deixou de ler itens, vale como fechado.
    public static DeliveryRelease Of(ReviewRecord review, IReadOnlyList<ProjectIntegration> links)
    {
        if (review.Origin is not { } origin) return new DeliveryRelease(null, true, false);
        var level = links.FirstOrDefault(link => link.Id == origin.IntegrationId && link.Scope.DataKinds.Contains(DataKinds.Issues))?.Policy.Ide ?? IdeLevel.None;
        return level < IdeLevel.Items ? new DeliveryRelease(null, false, true) : new DeliveryRelease(origin, level >= IdeLevel.Full, false);
    }
}

/// <summary>
/// O estado da entrega em palavras, decidido num lugar só. <see cref="DeliveryCheckTool"/> escreve "Estado: {Headline}." e acrescenta o
/// que a pessoa precisa fazer; o pacote do Context Engine leva a mesma frase numa linha só, com o lembrete quando há assinatura a fazer.
/// </summary>
internal static class DeliveryStateText
{
    /// <param name="Headline">A situação, sem ponto final.</param>
    /// <param name="Reminder">O que o agente não pode assumir; só quando falta a assinatura da pessoa. Começa em minúscula.</param>
    /// <param name="Guidance">O que destrava a aprovação, para quem lê a ferramenta; só nos estados bloqueados.</param>
    internal sealed record Description(string Headline, string? Reminder, string? Guidance);

    public static Description Of(ReviewView view)
    {
        var status = view.Status;
        return DeliveryStates.Of(status) switch
        {
            DeliveryStates.SignedApproved => new Description($"entrega APROVADA e assinada pela pessoa em {Stamp(status.Delivery!.DecidedAt)}", null, null),
            DeliveryStates.SignedRejected => new Description($"entrega RECUSADA pela pessoa em {Stamp(status.Delivery!.DecidedAt)}", null, null),
            DeliveryStates.PendingSignature => new Description("sem bloqueio em aberto, mas a entrega ainda não foi assinada",
                "só a pessoa a assina, na tela Qualidade; não a trate como aprovada", null),
            _ when status.OpenBlocking > 0 => new Description($"BLOQUEADA, com {status.OpenBlocking} achado(s) bloqueante(s) em aberto", null,
                "A pessoa só pode aprovar depois de corrigi-los, descartá-los ou aceitá-los com justificativa."),
            _ => new Description($"BLOQUEADA, porque a revisão não concluiu (veredito {view.Review.Verdict})", null,
                "A pessoa só pode aprovar a entrega depois de uma revisão que conclua.")
        };
    }

    /// <summary>A data e a hora como o Spock as mostra à IDE: UTC, até o minuto.</summary>
    public static string Stamp(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture);
}
