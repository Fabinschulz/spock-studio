using System.Security.Cryptography;
using System.Text;

namespace Mariliz.Application.Analysis;

// O que mais entra na análise além do grafo do índice: a lista de arquivos (um arquivo de código novo muda os achados de tamanho, de teste e de feature) e o texto dos manifestos
// e das regras de lint. O conteúdo do código em si vem pela revisão do grafo, que muda a cada atualização do índice.
internal static class ArchitectureFingerprint
{
    private static readonly string[] ManifestNames = ["package.json", "Directory.Packages.props", "Directory.Build.props", ".gitignore"];
    private static readonly string[] ManifestSuffixes = [".csproj", ".sln", ".slnx"];

    internal static string Of(ArchitectureInputs inputs)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Add(hash, $"format={ArchitectureReportFormat.Version}");
        foreach (var path in inputs.All.Order(StringComparer.Ordinal)) Add(hash, path);
        foreach (var path in inputs.All.Where(IsManifest).Order(StringComparer.Ordinal)) Add(hash, $"{path}\n{inputs.Read(path)}");
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static bool IsManifest(string path)
    {
        var name = Path.GetFileName(path);
        return ManifestNames.Contains(name, StringComparer.Ordinal) || ManifestSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            || name.StartsWith("eslint.config.", StringComparison.Ordinal) || name.StartsWith(".eslintrc", StringComparison.Ordinal);
    }

    private static void Add(IncrementalHash hash, string text)
    {
        hash.AppendData(Encoding.UTF8.GetBytes(text));
        hash.AppendData("\0"u8);
    }
}
