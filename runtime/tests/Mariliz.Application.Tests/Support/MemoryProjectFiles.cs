using System.Text;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// Arquivos em memória: os testes de projeto grande precisam de milhares deles, e gravar tudo no disco custava meio minuto por teste.
internal sealed class MemoryProjectFiles : IProjectFiles
{
    private readonly SortedDictionary<string, string> _files = new(StringComparer.Ordinal);

    // Roda antes de cada listagem: o teste usa para segurar a leitura do projeto no meio.
    public Action? BeforeEnumerate { get; set; }

    public string RootName => "memoria";

    public void Write(string path, string text)
    {
        lock (_files) _files[path] = text;
    }

    public void Remove(string path)
    {
        lock (_files) _files.Remove(path);
    }

    public bool FileExists(string path)
    {
        lock (_files) return _files.ContainsKey(path);
    }

    public bool DirectoryExists(string path)
    {
        var prefix = path.TrimEnd('/') + "/";
        lock (_files) return _files.Keys.Any(file => file.StartsWith(prefix, StringComparison.Ordinal));
    }

    public string? NearestAncestorFolderWith(string fileName) => null;

    public byte[]? ReadBytes(string path) => ReadText(path) is { } text ? Encoding.UTF8.GetBytes(text) : null;

    public string? ReadText(string path)
    {
        lock (_files) return _files.GetValueOrDefault(path);
    }

    public IReadOnlyList<string> EnumerateFiles(string directory, int maxDepth = 8)
    {
        BeforeEnumerate?.Invoke();
        var prefix = directory.Length == 0 ? "" : directory.TrimEnd('/') + "/";
        lock (_files) return [.. _files.Keys.Where(file => file.StartsWith(prefix, StringComparison.Ordinal))];
    }

    public void WriteAtomic(string path, byte[] content, WriteScope scope = WriteScope.Managed) => Write(path, Encoding.UTF8.GetString(content));

    public void Delete(string path, WriteScope scope = WriteScope.Managed) => Remove(path);

    public void PruneEmptyDirectories(string directory)
    {
    }
}

internal sealed class MemoryFilesFactory(MemoryProjectFiles files) : IProjectFilesFactory
{
    public IProjectFiles Open(string authorizedRoot) => files;
}
