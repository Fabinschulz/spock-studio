using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

// O lado "parcial" do clone gerenciado: saber se o clone é parcial e trazer, antes da worktree, os arquivos que faltam.
public sealed partial class ManagedCloneService
{
    // Quantos arquivos por chamada: o nome de cada um tem 40 (ou 64) caracteres e o Windows limita a linha de comando a ~32 mil.
    private const int BlobsPerFetch = 400;
    private static readonly TimeSpan ListTimeout = TimeSpan.FromMinutes(5);

    [GeneratedRegex("^[0-9a-f]{40}([0-9a-f]{24})?$")]
    private static partial Regex ObjectId();

    private async Task<bool> IsPartialAsync(string root, CancellationToken ct) =>
        await git.TextAsync(["config", "--get", "remote.origin.promisor"], root, ct) == "true";

    /// <summary>
    /// Garante que os arquivos do <paramref name="commit"/> estão no clone, buscando no servidor só os que faltam. Num clone completo,
    /// ou quando nada falta, não toca na rede. Serve para a worktree sair do disco sem depender de rede no meio da criação (onde
    /// uma falha deixaria a branch da tarefa criada sem pasta) e para usar a credencial do <c>gh</c> também aqui: o git que cria a
    /// worktree não a recebe. Só lê e baixa objetos: nenhuma branch nem pasta de trabalho muda.
    /// </summary>
    public async Task HydrateAsync(RepositoryRemote remote, string root, string commit, CancellationToken ct)
    {
        if (!ObjectId().IsMatch(commit) || !await IsPartialAsync(root, ct)) return;

        var listed = await git.RunAsync(["rev-list", "--objects", "--missing=print", "--max-count=1", commit], root, ct, ListTimeout);
        if (listed.ExitCode != 0) return; // o commit não existe aqui: quem cria a worktree explica
        var missing = listed.StandardOutput.Split('\n')
            .Where(line => line.StartsWith('?'))
            .Select(line => line[1..].Trim())
            .Where(id => ObjectId().IsMatch(id))
            .ToList();
        if (missing.Count == 0) return;

        IReadOnlyDictionary<string, string>? credentials = null;
        foreach (var chunk in missing.Chunk(BlobsPerFetch))
        {
            var result = await FetchBlobsAsync(chunk, root, credentials, ct);
            if (result.ExitCode != 0 && credentials is null && IsAccessDenied(result.StandardError)
                && await auth.EnvironmentAsync(remote.Host, ct) is { } granted)
            {
                credentials = granted;
                result = await FetchBlobsAsync(chunk, root, credentials, ct);
            }
            if (result.ExitCode == 0) continue;

            if (result.NotFound) throw new EngineException(RepositoryErrorCodes.GitUnavailable, "O git não está instalado neste computador.");
            if (result.TimedOut) throw new EngineException(RepositoryErrorCodes.Timeout, "Baixar os arquivos do repositório demorou demais e foi interrompido. Nada foi criado; tente de novo.");
            if (IsAccessDenied(result.StandardError)) throw GitFailure.ToException(result.StandardError, RepositoryErrorCodes.CloneFailed, "");
            throw new EngineException(RepositoryErrorCodes.Unreachable,
                "A cópia do repositório no Spock é parcial: ela busca no servidor os arquivos que ainda não baixou, e não consegui falar com o servidor. " +
                "Confira a conexão com a internet e tente de novo. A cópia continua íntegra e nenhuma tarefa foi criada.");
        }
    }

    // Os mesmos protocolos do clone. É o que o próprio git faz para buscar um arquivo sob demanda (--filter=blob:none, só os pedidos).
    private Task<ProcessResult> FetchBlobsAsync(IEnumerable<string> ids, string root, IReadOnlyDictionary<string, string>? credentials, CancellationToken ct) =>
        git.RunAsync(
            [
                "-c", "protocol.ext.allow=never", "-c", $"protocol.file.allow={(allowLocalSources ? "always" : "never")}",
                "fetch", "--no-tags", "--no-write-fetch-head", "--recurse-submodules=no", "--filter=blob:none", "origin", .. ids
            ],
            root, ct, CloneTimeout, credentials);
}
