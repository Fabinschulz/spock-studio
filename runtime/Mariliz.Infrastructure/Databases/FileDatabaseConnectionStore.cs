using System.Text.Json;
using Mariliz.Application.Databases;
using Mariliz.Application.Persistence;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Databases;

// Um arquivo por projeto, na pasta de dados do Spock (nunca no projeto): o endereço, o banco e o usuário de cada conexão. A senha não
// passa por aqui; está no cofre do sistema.
public sealed class FileDatabaseConnectionStore(string dataRoot) : IDatabaseConnectionStore
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();

    public IReadOnlyList<DatabaseConnection> Read(string projectKey)
    {
        lock (_gate) return ReadFile(PathOf(projectKey));
    }

    public void Save(string projectKey, DatabaseConnection connection)
    {
        var path = PathOf(projectKey);
        lock (_gate)
        {
            var all = ReadFile(path).Where(item => item.Id != connection.Id).Append(connection).OrderBy(item => item.Id, StringComparer.Ordinal).ToList();
            AtomicFile.Write(path, JsonSerializer.Serialize(new Stored(all), Options));
        }
    }

    public void Remove(string projectKey, string id)
    {
        var path = PathOf(projectKey);
        lock (_gate)
        {
            var remaining = ReadFile(path).Where(item => item.Id != id).ToList();
            if (remaining.Count == 0)
            {
                if (File.Exists(path)) File.Delete(path);
                return;
            }
            AtomicFile.Write(path, JsonSerializer.Serialize(new Stored(remaining), Options));
        }
    }

    private static List<DatabaseConnection> ReadFile(string path) =>
        AtomicFile.ReadJson<Stored>(path, Options, stored => stored is { Connections: not null })?.Connections.ToList() ?? [];

    // O id estável é a única chave aceita: nada de caminho vindo de fora.
    private string PathOf(string projectKey) => StableProjectId.IsValid(projectKey)
        ? Path.Combine(dataRoot, "databases", projectKey + ".json")
        : throw new ArgumentException("O banco é guardado pelo id estável do projeto.", nameof(projectKey));

    private sealed record Stored(IReadOnlyList<DatabaseConnection> Connections);
}
