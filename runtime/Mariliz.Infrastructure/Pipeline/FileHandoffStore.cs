using System.Text.Json;
using Mariliz.Application.Integrations;
using Mariliz.Application.Persistence;
using Mariliz.Application.Quality.Handoff;
using Mariliz.Core.Text;
using Mariliz.Infrastructure.Integrations;

namespace Mariliz.Infrastructure.Pipeline;

/// <summary>
/// Um arquivo por branch de tarefa em <c>projects/&lt;id&gt;/qa-handoff/&lt;hash-da-branch&gt;.json</c>, gravado por arquivo temporário e troca. O que
/// está aqui é o handoff (nomes de variável, caminhos de arquivo e rotas, textos de critério): nunca um valor de variável nem credencial. Um registro
/// ilegível, de outra versão ou que não é do projeto e da branch em que está vai para <c>.corrupt-*</c> e é tratado como inexistente.
/// </summary>
public sealed class FileHandoffStore(string dataRoot) : IHandoffStore
{
    public QaHandoff? Find(string projectId, string branch) =>
        AtomicFile.ReadJson<QaHandoff>(FileOf(projectId, branch), IntegrationJson.Options, item => IsValid(item, projectId, branch));

    public void Save(string projectId, string branch, QaHandoff handoff)
    {
        if (!IsValid(handoff, projectId, branch)) throw new InvalidOperationException("O handoff não é do projeto e da branch em que seria gravado.");
        var path = FileOf(projectId, branch);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        AtomicFile.Write(path, JsonSerializer.Serialize(handoff, IntegrationJson.Options));
    }

    private static bool IsValid(QaHandoff handoff, string projectId, string branch) =>
        handoff.Contract == HandoffContract.Version && handoff.ProjectId == projectId && handoff.Change?.Branch == branch && handoff.Hash is { Length: 64 };

    private string FileOf(string projectId, string branch)
    {
        if (!Ids.IsProjectId(projectId)) throw new InvalidOperationException("Id de projeto inválido.");
        return Path.Combine(dataRoot, "projects", projectId, "qa-handoff", Hashing.Sha256(branch)[..24] + ".json");
    }
}
