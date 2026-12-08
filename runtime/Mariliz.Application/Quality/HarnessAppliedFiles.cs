using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality;

/// <summary>
/// Quais arquivos do Harness estão como o Spock os gravou: o conteúdo de hoje bate com o que o <c>spock.lock</c> registrou. Mudar
/// um deles pelo plano não é edição à mão, então a revisão não o aponta; só o que diverge do registro, ou que o lock não cobre, é
/// apontado. Lê a pasta de trabalho, por isso só vale na revisão das alterações locais.
/// </summary>
internal sealed class HarnessAppliedFiles
{
    private readonly Dictionary<string, List<HarnessFileStatus>> byPath;
    private readonly bool lockReadable;

    private HarnessAppliedFiles(Dictionary<string, List<HarnessFileStatus>> byPath, bool lockReadable)
    {
        this.byPath = byPath;
        this.lockReadable = lockReadable;
    }

    public static HarnessAppliedFiles Read(IProjectFiles project)
    {
        if (ManagedLockFile.Read(project) is not { } lockFile) return new([], false);
        var byPath = lockFile.ManagedFiles
            .Select(entry => (entry.Path, Status: HarnessStatusService.FileStatus(project, entry)))
            .GroupBy(item => item.Path, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Status).ToList(), StringComparer.Ordinal);
        return new(byPath, true);
    }

    /// <summary>
    /// O arquivo está como o Spock o gravou. Falso quando o conteúdo diverge do lock, quando o arquivo sumiu e quando o lock não o
    /// registra (não há com o que comparar). O próprio lock não guarda o seu hash: vale como gravado pelo Spock enquanto for legível,
    /// e um hash trocado nele aparece no arquivo que ele descreve.
    /// </summary>
    public bool IsIntact(string path)
    {
        if (HarnessNaming.IsLock(path)) return lockReadable;
        return byPath.TryGetValue(path, out var statuses) && statuses.All(IsApplied);
    }

    // "kept": a pessoa decidiu manter a própria versão num conflito; o arquivo diverge do que o Spock gravaria e a revisão o mostra.
    private static bool IsApplied(HarnessFileStatus status) => status.State == "intact";
}
