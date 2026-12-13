using System.Security.Cryptography;
using System.Text;
using Mariliz.Application.Pipeline;

namespace Mariliz.Application.Protocol;

public static class ChannelRoles
{
    public const string Person = "person";
    public const string Agent = "agent";
    public const string System = "system";

    public static readonly IReadOnlyList<string> All = [Person, Agent, System];
}

/// <summary>
/// Quem está do outro lado de um pedido, decidido pelo motor e nunca por um campo do pedido. <paramref name="Channel"/> diz por onde veio
/// (<c>ui</c>, <c>unattested</c>, <c>boot</c>, <c>routine</c>, <c>in-process</c>) e <paramref name="Why"/>, quando o canal não é o da pessoa, por que não
/// foi reconhecido (<c>no_credential</c>, <c>credential_invalid</c>, <c>not_bound</c>): entra na trilha, nunca a credencial.
/// </summary>
public sealed record ChannelIdentity(string Role, string Channel, string? Why = null)
{
    public static readonly ChannelIdentity Ui = new(ChannelRoles.Person, "ui");

    // Quem monta a sessão dentro do próprio processo (testes, ferramentas internas) a vê como a pessoa: é código de confiança, não um canal de fora.
    public static readonly ChannelIdentity InProcess = new(ChannelRoles.Person, "in-process");

    // O Boot executa o que um modelo planejou: nunca fala como a pessoa.
    public static readonly ChannelIdentity Boot = new(ChannelRoles.Agent, "boot");

    public static readonly ChannelIdentity Routine = new(ChannelRoles.System, "routine");

    public static ChannelIdentity Unattested(string why) => new(ChannelRoles.Agent, "unattested", why);

    public bool IsPerson => Role == ChannelRoles.Person;

    /// <summary>O ator que vai para a trilha e para os artefatos: o vocabulário do ciclo (<c>engine</c> é o papel <c>system</c>).</summary>
    public string Actor => Role switch
    {
        ChannelRoles.Person => PipelineActors.Person,
        ChannelRoles.Agent => PipelineActors.Agent,
        _ => PipelineActors.Engine
    };
}

/// <summary>
/// Como a sessão reconhece o canal da pessoa. <see cref="InProcess"/> (padrão de quem monta a sessão em código) trata todo pedido como da pessoa.
/// <see cref="RequireCredential"/> (o motor que o host sobe) só reconhece a pessoa em quem apresenta a credencial que o host entregou no primeiro
/// <c>engine.hello</c>: ela vive só na memória do host e na do motor, nunca em argumento, ambiente, disco, log, trilha ou erro, e só o resumo dela fica no motor.
/// Sem credencial o canal é <c>agent</c>; credencial errada nunca vira "pessoa" por padrão.
/// </summary>
public sealed class ChannelAuthenticator
{
    public const int MinCredentialChars = 32;
    public const int MaxCredentialChars = 128;

    private readonly bool _requireCredential;
    private readonly object _gate = new();
    private byte[]? _reference;

    private ChannelAuthenticator(bool requireCredential) => _requireCredential = requireCredential;

    public static ChannelAuthenticator InProcess() => new(requireCredential: false);

    public static ChannelAuthenticator RequireCredential() => new(requireCredential: true);

    public bool RequiresCredential => _requireCredential;

    /// <summary>Quem apresentou <paramref name="presented"/> neste pedido.</summary>
    public ChannelIdentity Identify(string? presented)
    {
        if (!_requireCredential) return ChannelIdentity.InProcess;
        lock (_gate)
        {
            if (_reference is null) return ChannelIdentity.Unattested("not_bound");
            if (string.IsNullOrEmpty(presented)) return ChannelIdentity.Unattested("no_credential");
            return Matches(_reference, presented) ? ChannelIdentity.Ui : ChannelIdentity.Unattested("credential_invalid");
        }
    }

    /// <summary>
    /// O <c>engine.hello</c>: a primeira credencial válida vira a referência desta sessão (a sessão tem um só canal de pessoa e ele é do dono do pipe).
    /// Outra credencial depois dela não troca a referência.
    /// </summary>
    public ChannelIdentity Bind(string? presented)
    {
        if (!_requireCredential) return ChannelIdentity.InProcess;
        if (string.IsNullOrEmpty(presented)) return ChannelIdentity.Unattested("no_credential");
        if (!WellFormed(presented)) return ChannelIdentity.Unattested("credential_invalid");
        lock (_gate)
        {
            _reference ??= Hash(presented);
            return Matches(_reference, presented) ? ChannelIdentity.Ui : ChannelIdentity.Unattested("credential_invalid");
        }
    }

    private static bool WellFormed(string value) =>
        value.Length is >= MinCredentialChars and <= MaxCredentialChars && value.All(ch => ch is > ' ' and < (char)0x7f);

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));

    private static bool Matches(byte[] reference, string presented) =>
        presented.Length <= MaxCredentialChars && CryptographicOperations.FixedTimeEquals(reference, Hash(presented));
}
