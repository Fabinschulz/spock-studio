using System.Text.RegularExpressions;
using Mariliz.Application.Execution;

namespace Mariliz.Application.Context;

/// <summary>O que a pessoa vai trabalhar, como o pacote o descreve: o tipo e o valor já normalizado (caminho relativo ao projeto, chave do item).</summary>
public sealed record ContextFocusInfo(string Kind, string Value);

public static class ContextFocusKinds
{
    public const string Item = "item";
    public const string File = "file";
    public const string Folder = "folder";

    /// <summary>Um caminho que o motor não pôde conferir no disco (a montagem não abre o projeto) ou que não existe.</summary>
    public const string Path = "path";

    public static readonly IReadOnlyList<string> All = [Item, File, Folder, Path];
}

/// <summary>
/// Lê o argumento <c>focus</c> sem tocar em nada: uma chave de item (PROJ-123, #45, 45) ou um caminho do projeto. A recusa vem antes de qualquer
/// leitura, para que um caminho com cara de ataque nem chegue ao disco, ao índice ou ao provedor.
/// </summary>
internal static partial class ContextFocusInput
{
    public const int MaxLength = 300;

    internal sealed record Parsed(bool IsItem, string Value);

    public static Parsed Parse(string raw, string projectRoot)
    {
        var value = raw.Trim();
        if (value.Length == 0) throw Invalid("o foco está vazio. Informe um arquivo ou pasta do projeto, ou a chave de um item (PROJ-123, #45).");
        if (value.Length > MaxLength) throw Invalid($"o foco passa de {MaxLength} caracteres.");
        if (value.Any(char.IsControl)) throw Invalid("o foco tem caracteres de controle.");
        if (ItemKey().IsMatch(value)) return new Parsed(true, value.TrimStart('#'));
        return new Parsed(false, Path(value, projectRoot));
    }

    private static string Path(string value, string projectRoot)
    {
        // Um valor que começa com "-" é uma opção, não um caminho: nunca chega a quem monta um comando ou uma busca.
        if (value[0] == '-') throw Invalid("o foco parece uma opção de linha de comando, não um caminho.");
        if (value[0] == '~') throw Invalid("o foco precisa ser um caminho do projeto, sem '~'.");
        if (value.IndexOfAny(['<', '>', '|', '"', '?', '*']) >= 0) throw Invalid("o foco tem caracteres que não valem num caminho.");

        var slashed = value.Replace('\\', '/');
        if (slashed.Split('/').Any(segment => segment == "..")) throw Invalid("o foco não pode subir de pasta ('..').");

        var absolute = slashed[0] == '/' || DriveLetter().IsMatch(slashed);
        if (absolute) slashed = InsideProject(slashed, projectRoot);
        else if (slashed.Contains(':')) throw Invalid("o foco tem ':' fora de um caminho absoluto.");

        var segments = slashed.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(segment => segment != ".").ToList();
        if (segments.Count == 0) throw Invalid("o foco é o projeto inteiro: peça sem foco, ou informe um arquivo ou pasta dentro dele.");
        return string.Join('/', segments);
    }

    // Absoluto só vale se cair dentro do projeto; fora dele, é recusado sem olhar o que existe lá.
    private static string InsideProject(string absolute, string projectRoot)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        string relative;
        try
        {
            var root = System.IO.Path.GetFullPath(projectRoot);
            relative = System.IO.Path.GetRelativePath(root, System.IO.Path.GetFullPath(absolute));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            throw Invalid("o foco não é um caminho válido.");
        }
        relative = relative.Replace('\\', '/');
        if (System.IO.Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith("../", comparison))
            throw Invalid("o foco é um caminho absoluto fora do projeto.");
        return relative;
    }

    private static EngineException Invalid(string reason) => new("INVALID_ARGUMENT", $"'focus' inválido: {reason}");

    // PROJ-123 (Jira), #45 e 45 (GitHub). Um arquivo sem extensão com cara de chave se escreve com a pasta ou com "./".
    [GeneratedRegex(@"^(?:#?\d{1,9}|[A-Za-z][A-Za-z0-9_]{0,24}-\d{1,9})$")]
    private static partial Regex ItemKey();

    [GeneratedRegex("^[A-Za-z]:")]
    private static partial Regex DriveLetter();
}
