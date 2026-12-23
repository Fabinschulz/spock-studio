using System.Security.Cryptography;
using System.Text;

namespace Mariliz.Application.Quality.Checks;

/// <summary>
/// Os tipos de verificação que o agente pode pedir ao Spock. <c>test</c> fecha o gate DG-004 (testes observados) e <c>visual</c> o DG-007 (telas conferidas); as demais entram como
/// evidência informativa, sem gate novo (DD-TO-5). O lint do harness e a validação de especificação não entram: não são verificação do código do produto.
/// </summary>
public static class CheckKinds
{
    public static readonly IReadOnlyList<string> All = [GateKinds.Test, GateKinds.Lint, GateKinds.Build, GateKinds.Typecheck, GateKinds.Visual];

    public static bool IsKnown(string? kind) => kind is not null && All.Contains(kind);
}

/// <summary>
/// A autorização permanente da pessoa para que o agente peça ao Spock para rodar uma verificação do projeto. Mora na pasta de dados do Spock, nunca no projeto
/// (o agente edita o projeto). A <paramref name="Fingerprint"/> é a impressão do comando e do que o manifesto diz que ele faz no momento em que a pessoa autorizou.
/// </summary>
public sealed record CheckAuthorization(string GateId, string Kind, string Command, string Fingerprint, string AuthorizedBy, DateTimeOffset AuthorizedAt);

/// <summary>
/// Uma execução que o Spock fez e observou. Nada aqui vem do agente: o estado e o código de saída são os do processo que o Spock iniciou.
/// <paramref name="ContentId"/> e <paramref name="HeadCommit"/> dizem que versão do código foi executada (ver <see cref="CheckEvidenceReader"/>).
/// </summary>
/// <param name="RunId">Uma chamada do <c>spock_run_checks</c> pode rodar mais de uma verificação do mesmo tipo (uma por pasta do projeto): todas levam o mesmo RunId, e o limite por tarefa conta chamadas.</param>
public sealed record CheckEvidence(
    string Id,
    string RunId,
    string GateId,
    string Kind,
    string Command,
    string Directory,
    string Origin,
    string State,
    int? ExitCode,
    long DurationMs,
    string Summary,
    string? LogTail,
    string? LogHash,
    string Folder,
    string? HeadCommit,
    string ContentId,
    DateTimeOffset RanAt,
    string? Client);

public interface ICheckStore
{
    IReadOnlyList<CheckAuthorization> Authorizations(string projectId);

    void SaveAuthorizations(string projectId, IReadOnlyList<CheckAuthorization> authorizations);

    /// <summary>As execuções, da mais recente para a mais antiga.</summary>
    IReadOnlyList<CheckEvidence> Evidence(string projectId);

    void Append(string projectId, CheckEvidence evidence);
}

public static class CheckFingerprint
{
    /// <summary>
    /// Do id, do comando, da pasta e do que o manifesto diz que o comando faz. Não entra o caminho do executável: ele muda de uma worktree para a outra.
    /// </summary>
    public static string Of(GateCandidate gate) =>
        "chk-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{gate.Id}\n{gate.Command}\n{gate.Directory}\n{gate.Definition}")))[..32].ToLowerInvariant();
}

public static class CheckAuthorizationStates
{
    public const string Authorized = "authorized";

    /// <summary>A pessoa autorizou, mas o comando ou o script dele mudou depois: vale só quando ela confirmar de novo.</summary>
    public const string Changed = "changed";

    public const string None = "none";
}
