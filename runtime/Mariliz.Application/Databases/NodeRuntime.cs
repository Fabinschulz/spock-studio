using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Databases;

public enum NodeState
{
    Ok,
    Missing,
    TooOld,
    Unreadable
}

/// <param name="Version">A versão que o Node disse ter (x.y.z); nula quando ele não existe ou a saída não se leu.</param>
/// <param name="Required">A versão mínima que o DBHub exige.</param>
/// <param name="Message">Frase pronta para a tela e para o stderr do <c>spock db</c>.</param>
public sealed record NodeRuntimeStatus(NodeState State, string? Version, string Required, string Message)
{
    [JsonIgnore]
    public bool Usable => State == NodeState.Ok;
}

/// <summary>
/// O DBHub 2.x exige Node.js 22.5 ou mais novo (<c>engines</c> do pacote, por causa do <c>node:sqlite</c>). Sem a conferência, um Node
/// ausente ou antigo faz o DBHub falhar com um erro obscuro e derruba todos os bancos da IDE de uma vez.
/// </summary>
public static partial class NodeRuntime
{
    public static readonly Version Minimum = new(22, 5, 0);

    // Um Node que trava não pode travar a tela nem o início do servidor da IDE.
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Lê a versão do <c>node</c> do PATH do processo, sem herdar segredos (o executor do motor os tira do ambiente do filho).</summary>
    public static async Task<NodeRuntimeStatus> CheckAsync(IProcessRunner runner, string workingDirectory, CancellationToken ct)
    {
        var result = await runner.RunAsync(new ProcessSpec("node", ["--version"], workingDirectory, ProbeTimeout), ct);
        if (result.NotFound) return Evaluate(null, found: false);
        if (result.TimedOut || result.ExitCode != 0) return Evaluate(null, found: true);
        return Evaluate(Parse(result.StandardOutput) ?? Parse(result.StandardError), found: true);
    }

    /// <summary>
    /// Aceita <c>v22.5.0</c>, <c>22.5.0</c> e versões com sufixo (<c>v24.0.0-nightly</c>), mesmo com linhas de aviso antes ou depois.
    /// Lixo devolve nulo: a versão que não se lê não é tratada como boa.
    /// </summary>
    public static Version? Parse(string? output)
    {
        foreach (var line in (output ?? "").ReplaceLineEndings("\n").Split('\n'))
        {
            var match = VersionLine().Match(line);
            if (match.Success && int.TryParse(match.Groups[1].Value, out var major) && int.TryParse(match.Groups[2].Value, out var minor)
                && int.TryParse(match.Groups[3].Value, out var patch))
                return new Version(major, minor, patch);
        }
        return null;
    }

    public static NodeRuntimeStatus Evaluate(Version? version, bool found)
    {
        var required = Minimum.ToString();
        if (!found)
            return new(NodeState.Missing, null, required,
                $"Node ausente: o DBHub exige Node.js {required} ou mais novo e o comando node não foi encontrado no PATH");
        if (version is null)
            return new(NodeState.Unreadable, null, required,
                $"Não consegui ler a versão do Node: o DBHub exige Node.js {required} ou mais novo");
        var text = version.ToString();
        return version >= Minimum
            ? new(NodeState.Ok, text, required, $"Node {text}, ok")
            : new(NodeState.TooOld, text, required, $"Node {text}: o DBHub exige {required} ou mais novo");
    }

    /// <summary>
    /// A porta de entrada do <c>spock db</c>: se o Node não serve, escreve o motivo e devolve o código de saída (3, o mesmo das outras
    /// falhas de configuração do comando) sem que o DBHub seja iniciado. Nulo quando pode seguir.
    /// </summary>
    public static async Task<int?> RefuseUnlessUsableAsync(IProcessRunner runner, string workingDirectory, Action<string> stderr, CancellationToken ct)
    {
        var status = await CheckAsync(runner, workingDirectory, ct);
        if (status.Usable) return null;
        stderr(status.State switch
        {
            NodeState.TooOld => $"O DBHub não foi iniciado: encontrei o Node {status.Version} e ele exige {status.Required} ou mais novo. Atualize o Node.js e reinicie a conexão.",
            NodeState.Missing => $"O DBHub não foi iniciado: {status.Message}. Instale o Node.js {status.Required} ou mais novo e reinicie a conexão.",
            _ => $"O DBHub não foi iniciado: {status.Message}. Confira a instalação do Node.js e reinicie a conexão."
        });
        return 3;
    }

    [GeneratedRegex(@"^\s*v?(\d+)\.(\d+)\.(\d+)(?![\d.])", RegexOptions.CultureInvariant)]
    private static partial Regex VersionLine();
}
