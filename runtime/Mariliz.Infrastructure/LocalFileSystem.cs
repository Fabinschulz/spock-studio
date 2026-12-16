using Mariliz.Application.Persistence;
using Mariliz.Application.Ports;

namespace Mariliz.Infrastructure;

public sealed class LocalFileSystem : IFileSystem
{
    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public string ReadAllText(string path) => File.ReadAllText(path);

    public IEnumerable<string> ReadLines(string path) => File.ReadLines(path);

    public IReadOnlyList<string> EnumerateDirectories(string path, string pattern = "*") => Directory.EnumerateDirectories(path, pattern).ToList();

    public void CreateDirectory(string path) => Directory.CreateDirectory(path);

    public void MoveDirectory(string source, string destination) => Directory.Move(source, destination);

    public void DeleteFile(string path) => File.Delete(path);

    public bool TryDeleteDirectory(string path)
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

    public void WriteTextAtomic(string path, string text) => AtomicFile.Write(path, text);

    public DateTimeOffset LastWriteUtc(string path) => new(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);

    public DateTimeOffset CreationUtc(string path) => new(Directory.GetCreationTimeUtc(path), TimeSpan.Zero);
}
