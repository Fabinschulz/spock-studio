using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Analysis;

/// <summary>
/// O que a análise de arquitetura lê do projeto: os arquivos (sem o que o .gitignore ignora, que são as dependências copiadas para dentro do repositório, e sem pastas ocultas,
/// porque .claude/worktrees duplicaria o projeto inteiro) e um leitor de texto com cache, porque o tamanho e os imports leem o mesmo arquivo e o teto protege um monorepo enorme.
/// </summary>
internal sealed record ArchitectureInputs(IReadOnlyList<string> All, Func<string, string?> Read)
{
    private const int MaxDepth = 12;
    private const int MaxRead = 8_000;

    internal static ArchitectureInputs Collect(IProjectFiles files)
    {
        var ignored = IgnorePatterns.Parse((files.ReadText(".gitignore") ?? "").Split('\n'));
        var all = files.EnumerateFiles("", MaxDepth).Where(path => !Hidden(path) && !ignored.Matches(path)).ToList();
        return new ArchitectureInputs(all, Reader(files));
    }

    private static bool Hidden(string path) => path.Split('/').SkipLast(1).Any(folder => folder.StartsWith('.'));

    private static Func<string, string?> Reader(IProjectFiles files)
    {
        var cache = new Dictionary<string, string?>(StringComparer.Ordinal);
        return path =>
        {
            if (cache.TryGetValue(path, out var text)) return text;
            if (cache.Count >= MaxRead) return null;
            return cache[path] = files.ReadText(path);
        };
    }
}
