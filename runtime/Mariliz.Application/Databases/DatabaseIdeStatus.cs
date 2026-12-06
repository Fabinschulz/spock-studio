using Mariliz.Application.Discovery;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Databases;

/// <summary>Como um arquivo do projeto que liga o banco à IDE está em relação ao que o Spock geraria da declaração.</summary>
public enum IdeLinkState
{
    /// <summary>O arquivo ou o trecho não existe: o plano do Harness ainda não o gravou.</summary>
    Absent,
    InSync,
    /// <summary>Existe e é diferente do que o Spock geraria (edição à mão ou declaração que mudou depois do plano).</summary>
    Differs,
    /// <summary>Não deu para ler: o formato não se edita com segurança ou o arquivo está bloqueado.</summary>
    Unreadable
}

/// <param name="Environment">O ambiente de IA (claude-code, cursor, codex).</param>
/// <param name="Path">O arquivo da IDE em que a chave <c>spock-db</c> deveria estar.</param>
public sealed record DatabaseIdeEntry(string Environment, string Path, IdeLinkState State);

/// <param name="ConfigPath">O arquivo do DBHub que o projeto versiona.</param>
/// <param name="Entries">A chave <c>spock-db</c> nas IDEs do projeto, ou onde ela já foi gravada.</param>
public sealed record DatabaseIdeStatus(string ConfigPath, IdeLinkState Config, IReadOnlyList<DatabaseIdeEntry> Entries);

/// <summary>
/// O que o plano do Harness gravou para a IDE alcançar os bancos declarados. Só lê: quem grava, com diff e aprovação, é o plano.
/// Compara com o que o Spock geraria da declaração, com as mesmas regras do plano, e nunca devolve o conteúdo dos arquivos.
/// </summary>
public static class DatabaseIdeStatusReader
{
    private sealed record IdeKey(string Environment, string Path, string Mode, string Region, string Expected);

    private static readonly IdeKey[] Keys =
    [
        new(AiEnvironments.ClaudeCode, Catalog.PathMcpJson, ManagedRegion.JsonKey, DatabaseMcp.ClaudeRegion, DatabaseMcp.ClaudeServer()),
        new(AiEnvironments.Cursor, Catalog.PathCursorMcp, ManagedRegion.JsonKey, DatabaseMcp.CursorRegion, DatabaseMcp.CursorServer()),
        new(AiEnvironments.Codex, Catalog.PathCodexConfig, ManagedRegion.TomlTable, DatabaseMcp.CodexRegion, DatabaseMcp.CodexServer())
    ];

    /// <returns>Nulo quando o projeto não declara bancos: não há o que ligar à IDE.</returns>
    public static DatabaseIdeStatus? Read(IProjectFiles files, DeclaredConfig? declared)
    {
        if (declared?.Databases is not { Count: > 0 } databases) return null;

        var configPath = files.Naming().DatabaseConfig;
        var entries = new List<DatabaseIdeEntry>();
        foreach (var key in Keys)
        {
            var state = KeyState(files, key);
            if (state != IdeLinkState.Absent || declared.Environments.Contains(key.Environment))
                entries.Add(new DatabaseIdeEntry(key.Environment, key.Path, state));
        }
        return new DatabaseIdeStatus(configPath, ConfigState(files, configPath, databases), entries);
    }

    private static IdeLinkState ConfigState(IProjectFiles files, string path, IReadOnlyList<DatabaseDeclaration> databases)
    {
        if (!TryRead(files, path, out var text)) return IdeLinkState.Unreadable;
        if (text is null) return IdeLinkState.Absent;
        return DatabaseLaunchPlan.ProjectFileDiffers(databases, text) ? IdeLinkState.Differs : IdeLinkState.InSync;
    }

    private static IdeLinkState KeyState(IProjectFiles files, IdeKey key)
    {
        if (!TryRead(files, key.Path, out var text)) return IdeLinkState.Unreadable;
        if (text is null) return IdeLinkState.Absent;
        try
        {
            return ManagedRegion.Extract(key.Mode, key.Region, text) is not { } found
                ? IdeLinkState.Absent
                : ManagedRegion.Hash(found) == ManagedRegion.Hash(key.Expected) ? IdeLinkState.InSync : IdeLinkState.Differs;
        }
        catch (FormatException)
        {
            return IdeLinkState.Unreadable;
        }
    }

    private static bool TryRead(IProjectFiles files, string path, out string? text)
    {
        try
        {
            text = files.ReadText(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            text = null;
            return false;
        }
    }
}
