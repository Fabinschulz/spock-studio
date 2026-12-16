namespace Mariliz.Application.Ports;

/// <summary>
/// O disco por caminho absoluto, para quem gerencia pastas do próprio Spock (clones, ambientes de tarefa, estado dele) e por isso não
/// tem uma raiz de projeto autorizada. Dentro de um projeto, o caminho é relativo e o acesso passa por <see cref="IProjectFiles"/>.
/// </summary>
public interface IFileSystem
{
    bool FileExists(string path);
    bool DirectoryExists(string path);

    string ReadAllText(string path);
    IEnumerable<string> ReadLines(string path);

    /// <summary>Só os filhos diretos, no formato de <c>Directory.EnumerateDirectories</c>.</summary>
    IReadOnlyList<string> EnumerateDirectories(string path, string pattern = "*");

    void CreateDirectory(string path);
    void MoveDirectory(string source, string destination);
    void DeleteFile(string path);

    /// <summary>
    /// Apaga a pasta mesmo com arquivos somente leitura (os objetos do git, que o Windows não deixa apagar sem limpar o atributo), sem
    /// seguir atalhos e junções. Falso quando não deu para apagar; verdadeiro também quando a pasta já não existia.
    /// </summary>
    bool TryDeleteDirectory(string path);

    /// <summary>Por arquivo temporário e renomeação, como <c>AtomicFile</c>.</summary>
    void WriteTextAtomic(string path, string text);

    DateTimeOffset LastWriteUtc(string path);
    DateTimeOffset CreationUtc(string path);
}
