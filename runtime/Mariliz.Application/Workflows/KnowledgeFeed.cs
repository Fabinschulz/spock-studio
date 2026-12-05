using Mariliz.Application.Analysis;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;

namespace Mariliz.Application.Workflows;

/// <param name="Sources">A lista inteira que o índice recebe nesta rodada.</param>
/// <param name="Files">O que a leitura viu nos arquivos do projeto: serve de ponto de partida para a próxima.</param>
/// <param name="Analysis">Os documentos da análise de arquitetura desta rodada (com texto, quando foram montados agora).</param>
internal sealed record KnowledgeSelection(
    IReadOnlyList<KnowledgeSources.Source> Sources,
    KnowledgeSources.FileScan Files,
    IReadOnlyList<KnowledgeSources.Source> Analysis);

// A lista inteira do que o índice de um projeto recebe: arquivos, fontes externas autorizadas, decisões, referências da Organização e
// a análise de arquitetura. Quem sincroniza apaga do índice o que não veio na lista, então fluxo e atualização própria montam a lista
// aqui: duas listas diferentes fariam um apagar o que o outro gravou.
public sealed class KnowledgeFeed(
    IProjectFilesFactory files, ExternalKnowledge? external = null, DecisionMemory? memory = null, ApprovedKnowledgeMemory? registry = null,
    SharedKnowledgeMemory? shared = null, SpockWorkMemory? work = null, ReleaseDocuments? releases = null)
{
    internal IReadOnlyList<KnowledgeSources.Source> Select(string projectId, string root, IReadOnlyDictionary<string, string> indexed) =>
        Scan(projectId, root, indexed).Sources;

    /// <summary>
    /// A mesma lista, sem reler o que <paramref name="known"/> garante que não mudou. A ordem e o que entra são os mesmos da leitura
    /// completa: só muda quanto do projeto é aberto para chegar lá.
    /// </summary>
    internal KnowledgeSelection Scan(string projectId, string root, IReadOnlyDictionary<string, string> indexed, KnowledgeSources.Known? known = null)
    {
        var project = files.Open(root);
        var batch = new KnowledgeSources.Batch(indexed);
        var scanned = KnowledgeSources.AddFiles(batch, project, known);
        foreach (var document in external?.Documents(projectId) ?? []) batch.Add(document.Path, document.Hash, document.Text, KnowledgeSources.Link("changes", document.Files));
        foreach (var document in (memory?.Documents(projectId) ?? []).Concat(registry?.Documents(projectId) ?? []).Concat(shared?.Documents(projectId) ?? [])
                     .Concat(OrganizationReferences.Documents))
            batch.Add(document.Path, document.Hash, document.Text);
        foreach (var document in work?.Documents(projectId) ?? []) batch.Add(document.Path, document.Hash, document.Text, KnowledgeSources.Link("anchors", document.Files));
        foreach (var document in releases?.Documents(root) ?? []) batch.Add(document.Path, document.Hash, document.Text, KnowledgeSources.Link("includes", document.Files));

        // A análise relê o projeto por conta própria. Fica a anterior quando nenhum arquivo mudou e o índice já tem o texto dela (ou o
        // texto está na mão, de uma rodada desta mesma atualização).
        var analysis = known?.Analysis is { } kept && scanned.SameAs(known) && kept.All(document => document.Text is not null || !batch.Missing(document.Path, document.Hash))
            ? kept
            : ArchitectureAnalysisDocuments.WithViolations(project)
                .Select(item => new KnowledgeSources.Source(item.Document.Path, item.Document.Hash, item.Document.Text, KnowledgeSources.Link("violates", item.Violates))).ToList();
        foreach (var document in analysis) batch.Add(document.Path, document.Hash, document.Text, document.Links);
        return new KnowledgeSelection(batch.Sources, scanned, analysis);
    }
}
