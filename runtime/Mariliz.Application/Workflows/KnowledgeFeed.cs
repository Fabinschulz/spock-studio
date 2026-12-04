using Mariliz.Application.Analysis;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Workflows;

// A lista inteira do que o índice de um projeto recebe: arquivos, fontes externas autorizadas, decisões, referências da Organização e
// a análise de arquitetura. Quem sincroniza apaga do índice o que não veio na lista, então fluxo e atualização própria montam a lista
// aqui: duas listas diferentes fariam um apagar o que o outro gravou.
public sealed class KnowledgeFeed(IProjectFilesFactory files, ExternalKnowledge? external = null, DecisionMemory? memory = null)
{
    internal IReadOnlyList<KnowledgeSources.Source> Select(string projectId, string root, IReadOnlyDictionary<string, string> indexed)
    {
        var project = files.Open(root);
        var documents = (memory?.Documents(projectId) ?? []).Concat(OrganizationReferences.Documents).Concat(ArchitectureAnalysisDocuments.For(project));
        return KnowledgeSources.Select(project, indexed, external?.Documents(projectId), documents);
    }
}
