namespace Mariliz.Application.Tests.Support;

// Roda só onde a ferramenta existe; sem ela aparece como ignorado, nunca como aprovado: um verde que não testou nada é pior que um aviso.
[AttributeUsage(AttributeTargets.Method)]
public sealed class ToolFactAttribute : FactAttribute
{
    public ToolFactAttribute(string tool, [System.Runtime.CompilerServices.CallerFilePath] string? sourceFilePath = null, [System.Runtime.CompilerServices.CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        if (!OnPath(tool)) Skip = $"A ferramenta \"{tool}\" não está no PATH desta máquina: a execução real não foi feita.";
    }

    public static bool OnPath(string tool)
    {
        var extensions = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat" } : new[] { "" };
        foreach (var directory in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (extensions.Any(extension => File.Exists(Path.Combine(directory.Trim().Trim('"'), tool + extension)))) return true;
            }
            catch (ArgumentException) { /* entrada inválida no PATH: segue para a próxima */ }
        }
        return false;
    }
}
