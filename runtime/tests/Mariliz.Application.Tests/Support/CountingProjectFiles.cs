using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests.Support;

// Conta o que uma operação pede aos arquivos do projeto, e quais caminhos ela abre: é o que mostra se o projeto foi relido ou não.
internal sealed class ReadCounter
{
    private readonly List<string> _texts = [];
    private int _bytes;
    private int _lists;
    private int _exists;

    public sealed record Snapshot(int Text, int Bytes, int Lists, int Exists)
    {
        public override string ToString() => $"{Text} leituras de texto, {Bytes} de bytes, {Lists} listagens, {Exists} consultas de existência";
    }

    public IReadOnlyList<string> Texts
    {
        get
        {
            lock (_texts) return [.. _texts];
        }
    }

    public int TextsOf(string path) => Texts.Count(read => read == path);

    public void Text(string path)
    {
        lock (_texts) _texts.Add(path);
    }

    public void Bytes() => Interlocked.Increment(ref _bytes);
    public void List() => Interlocked.Increment(ref _lists);
    public void Exists() => Interlocked.Increment(ref _exists);

    public void Reset()
    {
        lock (_texts) _texts.Clear();
        (_bytes, _lists, _exists) = (0, 0, 0);
    }

    public Snapshot Read() => new(Texts.Count, _bytes, _lists, _exists);

    public Snapshot Count(Action work)
    {
        Reset();
        work();
        return Read();
    }
}

internal sealed class CountingFilesFactory(IProjectFilesFactory inner, ReadCounter counter) : IProjectFilesFactory
{
    public IProjectFiles Open(string authorizedRoot) => new CountingFiles(inner.Open(authorizedRoot), counter);

    private sealed class CountingFiles(IProjectFiles inner, ReadCounter counter) : IProjectFiles
    {
        public string RootName => inner.RootName;

        public bool FileExists(string path)
        {
            counter.Exists();
            return inner.FileExists(path);
        }

        public bool DirectoryExists(string path)
        {
            counter.Exists();
            return inner.DirectoryExists(path);
        }

        public string? NearestAncestorFolderWith(string fileName) => inner.NearestAncestorFolderWith(fileName);

        public byte[]? ReadBytes(string path)
        {
            counter.Bytes();
            return inner.ReadBytes(path);
        }

        public string? ReadText(string path)
        {
            counter.Text(path);
            return inner.ReadText(path);
        }

        public IReadOnlyList<string> EnumerateFiles(string directory, int maxDepth = 8)
        {
            counter.List();
            return inner.EnumerateFiles(directory, maxDepth);
        }

        public void WriteAtomic(string path, byte[] content, WriteScope scope = WriteScope.Managed) => inner.WriteAtomic(path, content, scope);
        public void Delete(string path, WriteScope scope = WriteScope.Managed) => inner.Delete(path, scope);
        public void PruneEmptyDirectories(string directory) => inner.PruneEmptyDirectories(directory);
    }
}
