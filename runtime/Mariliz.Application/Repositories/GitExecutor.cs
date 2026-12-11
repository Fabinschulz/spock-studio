using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

/// <summary>
/// O único lugar em que o motor chama o git: sem shell (executável e argumentos separados), sem pergunta no terminal, sem
/// paginador e sem monitor de arquivos. Quem escreve no repositório (clone, worktree, fetch) usa o construtor público, que também
/// desliga os hooks do projeto; os leitores de histórico e de alterações usam <see cref="ForReading"/>. Segredo nunca vai por
/// argumento: quem precisa de credencial a passa em <c>environment</c>, que o processo filho lê e a lista de processos não mostra.
/// </summary>
public sealed class GitExecutor
{
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    // O que o motor define para o filho: nada de pergunta no terminal, de paginador nem de bloqueio do índice.
    internal static readonly IReadOnlyDictionary<string, string> Env = new Dictionary<string, string>
    {
        ["GIT_OPTIONAL_LOCKS"] = "0",
        ["GIT_TERMINAL_PROMPT"] = "0",
        ["GIT_PAGER"] = "cat"
    };

    internal static readonly string[] Prefix = ["--no-pager", "-c", "core.fsmonitor=false", "-c", "core.quotepath=false"];

    private readonly IProcessRunner _runner;
    private readonly string? _hooksOff;

    public GitExecutor(IProcessRunner runner, string hooksOff)
    {
        _runner = runner;
        _hooksOff = hooksOff;
    }

    private GitExecutor(IProcessRunner runner) => _runner = runner;

    /// <summary>
    /// Para comandos só de leitura (log, diff, status, rev-parse...), que não disparam hook algum: a linha de comando fica como era
    /// antes de existir o executor único, sem o <c>core.hooksPath</c>. Nunca serve para clonar, buscar nem mexer na pasta de trabalho.
    /// </summary>
    public static GitExecutor ForReading(IProcessRunner runner) => new(runner);

    /// <summary>Um caminho que não existe: <c>core.hooksPath</c> apontando para ele desliga todos os hooks do repositório. Nulo no executor de leitura.</summary>
    public string? HooksOff => _hooksOff;

    public async Task<ProcessResult> RunAsync(
        IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct, TimeSpan? timeout = null,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var env = new Dictionary<string, string>(Env);
        if (environment is not null)
            foreach (var (key, value) in environment) env[key] = value;

        string[] guard = _hooksOff is null ? [] : ["-c", $"core.hooksPath={_hooksOff}"];
        var result = await _runner.RunAsync(
            new ProcessSpec("git", [.. Prefix, .. guard, .. arguments], workingDirectory, timeout ?? ReadTimeout, Environment: env), ct);
        // O executor de processos devolve a saída linha a linha com o fim de linha do sistema (CRLF no Windows), inclusive depois de
        // listas separadas por NUL: aqui tudo volta a ser LF, que é o que o git escreve.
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
