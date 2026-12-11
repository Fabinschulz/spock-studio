using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Mariliz.Application.Execution;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Repositories;

/// <param name="Created">Verdadeiro só na chamada que clonou; repetir devolve o mesmo clone com falso.</param>
/// <param name="HasSubmodules">O repositório declara submódulos; o Spock não os baixa (ver <see cref="ManagedCloneService"/>).</param>
/// <param name="CredentialSource">De onde veio a credencial que fez o clone funcionar (<c>connection</c> ou <c>cli</c>); nulo sem credencial, e nulo ao reabrir um clone já feito.</param>
/// <param name="UsesLfs">O repositório usa Git LFS; o Spock não baixa os arquivos grandes, só os ponteiros.</param>
/// <param name="Partial">
/// O clone é parcial (<c>--filter=blob:none</c>): tem todo o histórico e as árvores, mas só os arquivos da versão aberta. O resto vem do
/// servidor quando alguém precisa (<see cref="ManagedCloneService.HydrateAsync"/>). Falso num clone completo, inclusive nos feitos
/// antes de existir o modo parcial.
/// </param>
public sealed record ManagedClone(string Id, string Url, string Root, bool Created, bool HasSubmodules, bool UsesLfs, bool Authenticated, bool Partial = false, string? CredentialSource = null);

/// <summary>
/// O clone que o Spock mantém, na pasta de dados dele, para os repositórios que a pessoa não tem no computador: um por repositório
/// (reaproveitado por todas as tarefas dele), nunca dentro da pasta pessoal da pessoa. As tarefas trabalham em worktrees desse
/// clone, então o clone em si nunca é editado.
///
/// <para>O que o clone faz e não faz, por decisão: só HTTPS; hooks desligados; <c>--no-recurse-submodules</c> (submódulos não são
/// baixados: são código de outro repositório que ninguém pediu, e podem apontar para qualquer host); LFS sem baixar os arquivos
/// (<c>GIT_LFS_SKIP_SMUDGE</c>), só os ponteiros; protocolos <c>ext</c> e <c>file</c> recusados. O clone é feito numa pasta
/// <c>.partial</c> e só ganha o nome final quando termina: uma interrupção nunca deixa um clone pela metade com cara de pronto.</para>
///
/// <para>Clone parcial (<c>--filter=blob:none</c>, ligado por padrão): repositórios grandes baixam o histórico sem o conteúdo de cada
/// arquivo antigo. Em troca, criar a worktree de uma base cujos arquivos ainda não vieram precisa de rede; por isso quem prepara a
/// tarefa chama <see cref="HydrateAsync"/> antes, com as credenciais certas, e uma falha aparece ali, antes de qualquer branch ou
/// pasta ser criada. Um clone completo antigo segue valendo como está.</para>
/// </summary>
public sealed partial class ManagedCloneService(GitExecutor git, GitHubGitAuth auth, string dataRoot, bool allowLocalSources = false, bool partialClone = true)
{
    public const string Folder = "repos";
    public const string RepositoryFolder = "repo";
    private const string RecordFile = "clone.json";
    private const string PartialPrefix = RepositoryFolder + ".partial-";
    private static readonly TimeSpan CloneTimeout = TimeSpan.FromMinutes(20);
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates = new(StringComparer.Ordinal);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Record(string Url, DateTimeOffset ClonedAt, bool HasSubmodules, bool UsesLfs, bool Authenticated, bool Partial = false);

    public static string IdOf(RepositoryRemote remote) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(remote.Key)))[..12].ToLowerInvariant();

    public string FolderOf(RepositoryRemote remote) => Path.Combine(dataRoot, Folder, IdOf(remote));

    /// <summary>O clone gerenciado de um repositório, se já existir e for mesmo daquele repositório. Nunca clona.</summary>
    public async Task<ManagedClone?> FindAsync(RepositoryRemote remote, CancellationToken ct)
    {
        var root = Path.Combine(FolderOf(remote), RepositoryFolder);
        return Directory.Exists(root) && await IsCloneOfAsync(root, remote, ct) ? Describe(remote, root, created: false) : null;
    }

    public async Task<ManagedClone> EnsureAsync(RepositoryRemote remote, CancellationToken ct)
    {
        RequireClonable(remote);
        var id = IdOf(remote);
        var folder = FolderOf(remote);
        var final = Path.Combine(folder, RepositoryFolder);

        var gate = Gates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(ct);
        try
        {
            if (Directory.Exists(final))
            {
                if (await IsCloneOfAsync(final, remote, ct)) return Describe(remote, final, created: false);
                throw new EngineException(RepositoryErrorCodes.ClonePathTaken,
                    "Já existe uma pasta onde o Spock guardaria o clone deste repositório e ela não é um clone dele. O Spock não a apaga: remova-a ou use outro repositório.");
            }

            Directory.CreateDirectory(folder);
            // Sobras de uma interrupção anterior: só as pastas com o nome que o próprio Spock dá aos parciais, dentro da pasta deste repositório.
            foreach (var stale in Directory.EnumerateDirectories(folder, PartialPrefix + "*")) DirectoryCleaner.TryDelete(stale);

            var partial = Path.Combine(folder, PartialPrefix + Guid.NewGuid().ToString("N")[..8]);
            try
            {
                var result = await CloneAsync(remote, partial, folder, null, ct);
                var credentialed = await auth.RetryDeniedAsync(remote.Host, result, credentials =>
                {
                    DirectoryCleaner.TryDelete(partial);
                    return CloneAsync(remote, partial, folder, credentials, ct);
                }, ct);
                result = credentialed.Result;
                var authenticated = credentialed.Source is not null;
                var credentialSource = credentialed.Source;

                if (result.NotFound) throw new EngineException(RepositoryErrorCodes.GitUnavailable, "O git não está instalado neste computador.");
                if (result.TimedOut) throw new EngineException(RepositoryErrorCodes.Timeout, "O clone demorou demais e foi interrompido. Nada ficou pela metade; tente de novo.");
                if (result.ExitCode != 0)
                    throw GitFailure.ToException(result.StandardError, RepositoryErrorCodes.CloneFailed, "O git não conseguiu clonar o repositório.");

                var hasSubmodules = File.Exists(Path.Combine(partial, ".gitmodules"));
                var usesLfs = UsesLfs(partial);
                // O que vale é o que o git gravou no clone (promisor), não o que o Spock pediu.
                var isPartial = await IsPartialAsync(partial, ct);
                WriteRecord(folder, new Record(remote.CloneUrl, DateTimeOffset.UtcNow, hasSubmodules, usesLfs, authenticated, isPartial));
                Directory.Move(partial, final);
                return new ManagedClone(id, remote.CloneUrl, final, true, hasSubmodules, usesLfs, authenticated, isPartial, credentialSource);
            }
            finally
            {
                // Falha ou cancelamento: o parcial não fica. Depois de um sucesso ele já virou o clone final e não existe mais.
                if (Directory.Exists(partial)) DirectoryCleaner.TryDelete(partial);
            }
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<ProcessResult> CloneAsync(RepositoryRemote remote, string target, string workingDirectory, IReadOnlyDictionary<string, string>? credentials, CancellationToken ct)
    {
        var env = new Dictionary<string, string>(credentials ?? new Dictionary<string, string>()) { ["GIT_LFS_SKIP_SMUDGE"] = "1" };
        List<string> options = ["--no-recurse-submodules", "--origin", "origin"];
        if (partialClone) options.Add("--filter=blob:none");
        return await git.RunAsync(
            [
                "-c", "protocol.ext.allow=never", "-c", $"protocol.file.allow={(allowLocalSources ? "always" : "never")}",
                "-c", "core.longpaths=true", "-c", "filter.lfs.smudge=", "-c", "filter.lfs.process=", "-c", "filter.lfs.required=false",
                "clone", .. options, "--", remote.CloneUrl, target
            ],
            workingDirectory, ct, CloneTimeout, env);
    }

    // O endereço é revalidado aqui (defesa em profundidade): o clone nunca confia que quem chamou já conferiu.
    private void RequireClonable(RepositoryRemote remote)
    {
        if (remote.CloneUrl.StartsWith("https://", StringComparison.Ordinal) && !remote.CloneUrl.Contains('@', StringComparison.Ordinal)) return;
        if (allowLocalSources && Path.IsPathRooted(remote.CloneUrl) && Directory.Exists(remote.CloneUrl)) return;
        throw new EngineException(RepositoryRemoteParser.InvalidCode, "Só repositórios com endereço HTTPS, sem credencial no endereço, podem ser clonados.");
    }

    private async Task<bool> IsCloneOfAsync(string root, RepositoryRemote remote, CancellationToken ct)
    {
        if (!await git.SucceedsAsync(["rev-parse", "--is-inside-work-tree"], root, ct)) return false;
        var origin = await git.TextAsync(["remote", "get-url", "origin"], root, ct);
        return origin is not null && (RepositoryRemoteParser.KeyOf(origin) == remote.Key || string.Equals(origin, remote.CloneUrl, StringComparison.OrdinalIgnoreCase));
    }

    private ManagedClone Describe(RepositoryRemote remote, string root, bool created)
    {
        Record? record = null;
        try
        {
            var path = Path.Combine(FolderOf(remote), RecordFile);
            record = File.Exists(path) ? JsonSerializer.Deserialize<Record>(File.ReadAllText(path), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new ManagedClone(IdOf(remote), remote.CloneUrl, root, created, record?.HasSubmodules ?? false, record?.UsesLfs ?? false, record?.Authenticated ?? false, record?.Partial ?? false);
    }

    private static bool UsesLfs(string root)
    {
        var attributes = Path.Combine(root, ".gitattributes");
        return File.Exists(attributes) && File.ReadLines(attributes).Any(line => line.Contains("filter=lfs", StringComparison.Ordinal));
    }

    private static void WriteRecord(string folder, Record record)
    {
        var temp = Path.Combine(folder, RecordFile + ".tmp");
        File.WriteAllText(temp, JsonSerializer.Serialize(record, Json), new UTF8Encoding(false));
        File.Move(temp, Path.Combine(folder, RecordFile), overwrite: true);
    }
}

/// <summary>Apaga pastas que o git deixa com arquivos somente leitura (objetos), que o Windows não deixa apagar sem limpar o atributo.</summary>
internal static class DirectoryCleaner
{
    public static bool TryDelete(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return true;
            // Atalhos e junções não são seguidos: um repositório hostil não faz o Spock mexer em arquivos fora da pasta.
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            foreach (var file in Directory.EnumerateFiles(path, "*", options))
                File.SetAttributes(file, FileAttributes.Normal);
            Directory.Delete(path, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
