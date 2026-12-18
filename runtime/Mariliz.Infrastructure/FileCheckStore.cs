using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Quality.Checks;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure;

// As autorizações permanentes e as execuções observadas das verificações do projeto, em projects/<id>/checks/. Dois arquivos pequenos, gravados
// inteiros e de uma vez; um arquivo ilegível vai para .corrupt-* e a lista volta vazia, o que nunca libera nada (sem autorização e sem execução).
public sealed class FileCheckStore(string dataRoot) : ICheckStore
{
    // As execuções mais antigas saem; o que importa para a entrega é a mais recente de cada verificação.
    public const int MaxEvidence = 60;

    private readonly object _gate = new();

    private sealed record AuthorizationFile(IReadOnlyList<CheckAuthorization> Items);

    private sealed record EvidenceFile(IReadOnlyList<CheckEvidence> Items);

    public IReadOnlyList<CheckAuthorization> Authorizations(string projectId)
    {
        lock (_gate) return ReadAuthorizations(projectId);
    }

    public void SaveAuthorizations(string projectId, IReadOnlyList<CheckAuthorization> authorizations)
    {
        lock (_gate) AtomicFile.Write(Path.Combine(FolderOf(projectId), "authorizations.json"), JsonSerializer.Serialize(new AuthorizationFile(authorizations), IntegrationJson.Options));
    }

    public IReadOnlyList<CheckEvidence> Evidence(string projectId)
    {
        lock (_gate) return ReadEvidence(projectId);
    }

    public void Append(string projectId, CheckEvidence evidence)
    {
        lock (_gate)
        {
            var items = new List<CheckEvidence>(ReadEvidence(projectId)) { evidence };
            var kept = items.OrderByDescending(item => item.RanAt).ThenByDescending(item => item.Id, StringComparer.Ordinal).Take(MaxEvidence).ToList();
            AtomicFile.Write(Path.Combine(FolderOf(projectId), "evidence.json"), JsonSerializer.Serialize(new EvidenceFile(kept), IntegrationJson.Options));
        }
    }

    private IReadOnlyList<CheckAuthorization> ReadAuthorizations(string projectId) =>
        AtomicFile.ReadJson<AuthorizationFile>(Path.Combine(FolderOf(projectId), "authorizations.json"), IntegrationJson.Options, file => file.Items is not null)?.Items ?? [];

    private IReadOnlyList<CheckEvidence> ReadEvidence(string projectId) =>
        [.. (AtomicFile.ReadJson<EvidenceFile>(Path.Combine(FolderOf(projectId), "evidence.json"), IntegrationJson.Options, file => file.Items is not null)?.Items ?? [])
            .OrderByDescending(item => item.RanAt).ThenByDescending(item => item.Id, StringComparer.Ordinal)];

    private string FolderOf(string projectId)
    {
        // O id vira nome de pasta: só o formato exato de um id de projeto passa.
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "checks");
    }
}
