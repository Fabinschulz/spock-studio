using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Repositories;

/// <summary>
/// O único lugar em que a preparação de repositórios chama o git: sem shell (executável e argumentos separados), sem pergunta no
/// terminal, sem paginador, sem monitor de arquivos e sem hooks do projeto. Segredo nunca vai por argumento: quem precisa de
/// credencial a passa em <c>environment</c>, que o processo filho lê e a lista de processos não mostra.
/// </summary>
public sealed class GitExecutor(IProcessRunner runner, string hooksOff)
{
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Um caminho que não existe: <c>core.hooksPath</c> apontando para ele desliga todos os hooks do repositório.</summary>
    public string HooksOff => hooksOff;

    public async Task<ProcessResult> RunAsync(
        IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct, TimeSpan? timeout = null,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var env = new Dictionary<string, string>(GitChangeReader.Env);
        if (environment is not null)
            foreach (var (key, value) in environment) env[key] = value;

        var result = await runner.RunAsync(
            new ProcessSpec("git", [.. GitChangeReader.Prefix, "-c", $"core.hooksPath={hooksOff}", .. arguments], workingDirectory, timeout ?? ReadTimeout, Environment: env), ct);
        return result with { StandardOutput = result.StandardOutput.Replace("\r\n", "\n"), StandardError = result.StandardError.Replace("\r\n", "\n") };
    }

    /// <summary>A saída padrão sem espaços nas pontas, ou nulo se o comando falhou ou nada imprimiu.</summary>
    public async Task<string?> TextAsync(IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
    {
        var result = await RunAsync(arguments, workingDirectory, ct);
        return result.ExitCode == 0 && result.StandardOutput.Trim() is { Length: > 0 } text ? text : null;
    }

    public async Task<bool> SucceedsAsync(IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct) =>
        (await RunAsync(arguments, workingDirectory, ct)).ExitCode == 0;
}
