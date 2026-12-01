using System.Text.RegularExpressions;
using Mariliz.Core.Policy;

namespace Mariliz.Core.Reporting;

// A regra de limpeza de tudo que sai do computador num relatório de erro (ADR-0012). É a mesma da interface
// (`desktop/ui/src/features/error-reporting/domain/scrub.ts`), com os mesmos marcadores: mudar uma exige mudar a outra.
// Pura e sem conhecer o SDK de envio, para o teste cobrir exatamente o que seria enviado.
public static class ReportScrubber
{
    public const string Secret = "[segredo]";
    public const string Path = "[caminho]";
    public const string Email = "[email]";

    // Formas de chave que o SecretScanner não cobre por serem curtas demais para o arquivo de um projeto, mas que num erro valem a limpeza.
    private static readonly Regex[] TokenShapes =
    [
        Shape(@"\b(?:sk|pk|rk)-[A-Za-z0-9_-]{8,}\b"),
        Shape(@"\b(?:ghp|gho|ghu|ghs|github_pat)_[A-Za-z0-9_]{8,}\b"),
        Shape(@"\bxox[abprs]-[A-Za-z0-9-]{8,}\b"),
        Shape(@"\beyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]*\b"),
        Shape(@"\b[A-Fa-f0-9]{32,}\b"),
        // Sem a barra: ela deixaria um caminho de arquivo comprido parecer um segredo.
        Shape(@"\b[A-Za-z0-9+_-]{40,}={0,2}(?![A-Za-z0-9])")
    ];

    // "Bearer abc", "api_key=valor", "Password: valor": o valor some, o nome da chave fica para o erro continuar legível.
    private static readonly Regex Bearer = new(@"\b(Bearer|Basic)\s+[^\s'"",;]+", Options | RegexOptions.IgnoreCase);

    private static readonly Regex CredentialPair = new(
        @"\b(api[_-]?key|apikey|token|secret|passwd|password|pwd|credential|authorization|access[_-]?key)(\s*[=:]\s*)(""[^""]*""|'[^']*'|[^\s'"",;&]+)",
        Options | RegexOptions.IgnoreCase);

    // C:\Users\ana\loja, \\servidor\pasta, /home/ana/loja, /Users/ana/loja e as raízes comuns de um sistema Unix.
    private static readonly Regex WindowsPath = new(@"\b[A-Za-z]:\\[^\s'""<>|?*]+", Options);
    private static readonly Regex UncPath = new(@"\\\\[^\s\\'""]+\\[^\s'""<>|?*]+", Options);
    private static readonly Regex UnixPath = new(@"(?<![\w:/])/(?:home|Users|root|mnt|opt|var|tmp|etc|srv|private)/[^\s'""<>]+", Options);
    private static readonly Regex EmailAddress = new(@"\b[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}\b", Options);

    private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant;

    // Só o que identifica a máquina ou a pessoa: é o que cabe num nome de arquivo ou de módulo do rastro da pilha, que não tem segredo.
    public static string Location(string text) =>
        EmailAddress.Replace(UnixPath.Replace(UncPath.Replace(WindowsPath.Replace(text, Path), Path), Path), Email);

    public static string Text(string text)
    {
        // O `Bearer` vem primeiro: "Authorization: Bearer abc" casaria como par e deixaria o `abc` para trás.
        var result = Bearer.Replace(text, match => $"{match.Groups[1].Value} {Secret}");
        result = CredentialPair.Replace(result, match => $"{match.Groups[1].Value}{match.Groups[2].Value}{Secret}");
        result = SecretScanner.Redact(result, Secret);
        foreach (var shape in TokenShapes) result = shape.Replace(result, Secret);
        return Location(result);
    }

    private static Regex Shape(string pattern) => new(pattern, Options);
}
