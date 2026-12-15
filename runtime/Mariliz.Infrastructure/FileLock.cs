namespace Mariliz.Infrastructure;

// Trava entre processos do Spock (o motor, o MCP e o lançador abrem os mesmos arquivos): o arquivo de trava existe só enquanto
// alguém o segura. Quem não consegue pega a trava dentro do prazo recebe o erro que o chamador definiu.
internal static class FileLock
{
    private static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(15);

    public static FileStream Acquire(string path, Func<Exception> busy)
    {
        var deadline = DateTime.UtcNow + DefaultWait;
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow > deadline) throw busy();
                Thread.Sleep(25);
            }
        }
    }
}
