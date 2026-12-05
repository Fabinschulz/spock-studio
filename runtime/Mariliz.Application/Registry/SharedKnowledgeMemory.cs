using System.Globalization;
using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Discovery;
using Mariliz.Application.Management;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Registry;

/// <summary>
/// A biblioteca como documentos do índice de um projeto (<c>@shared/</c>), pelo mesmo caminho de <c>@reference/</c>: filtrada pela
/// stack, classificada como referência, "argumento de engenharia, nunca convenção do projeto". Só entra quando o projeto ligou o consumo,
/// e nunca entra no projeto de onde o conhecimento saiu. Despromover tira o documento daqui; o índice o remove na atualização seguinte
/// e a busca o retém antes disso, porque confere o hash de cada documento virtual.
/// </summary>
public sealed class SharedKnowledgeMemory(WorkspaceAuthorizer workspace, SharedKnowledgeAccess access)
{
    public const string Prefix = "@shared/";

    public const int MaxDocuments = 100;

    public IReadOnlyList<MemoryDocument> Documents(string projectId)
    {
        if (!workspace.IsAuthorized(projectId) || !access.Store.Consumes(projectId)) return [];
        var stacks = StacksOf(projectId);
        // Sem stack reconhecida não há como filtrar: a biblioteca fica fora até o projeto ser analisado.
        if (stacks.Count == 0) return [];

        var documents = new List<MemoryDocument>();
        foreach (var entry in access.Store.List().Where(item => item.State == SharedStates.Active && item.SourceProjectId != projectId
                         && item.Technologies.Any(stacks.Contains))
                     .OrderByDescending(item => item.PromotedAt).ThenBy(item => item.Id, StringComparer.Ordinal))
        {
            if (documents.Count >= MaxDocuments) break;
            var text = Render(entry);
            // A promoção já recusa segredo; conferir de novo garante que um arquivo editado à mão não vaze.
            if (SecretScanner.ContainsSecret(text)) continue;
            documents.Add(new MemoryDocument($"{Prefix}{entry.Id}.md", Hashing.Sha256(text), text));
        }

        return documents;
    }

    // A trilha de leitura: um registro por conhecimento entregue, com o projeto que leu. O texto e o projeto de origem não vão.
    public void RecordReads(string projectId, IEnumerable<string> paths)
    {
        foreach (var path in paths.Distinct(StringComparer.Ordinal))
        {
            var entryId = path[Prefix.Length..^".md".Length];
            access.Audit.Record(AuditActions.SharedKnowledgeRead, new JsonObject { ["projectId"] = projectId, ["entryId"] = entryId });
        }
    }

    public IReadOnlyList<string> StacksOf(string projectId) =>
        (access.Profiles.Read(projectId)?.Technologies ?? []).Select(item => item.Id)
            .Where(id => Technologies.Find(id) is not null).Distinct(StringComparer.Ordinal).ToList();

    internal static string Render(SharedKnowledgeEntry entry) =>
        $"---\ntechnologies: {string.Join(", ", entry.Technologies)}\n---\n" + Body(entry);

    // Sem o frontmatter: é o texto que a pessoa vê na conferência e o que a conferência lê.
    internal static string Body(SharedKnowledgeEntry entry) => string.Join("\n",
        $"# Conhecimento de outro projeto seu ({KnowledgeKinds.Label(entry.Kind)}): {entry.Title}",
        $"O que é: {entry.WhatIs}",
        $"Problema que resolve: {entry.Problem}",
        $"Quando usar: {entry.WhenToUse}",
        $"Quando evitar: {entry.WhenToAvoid}",
        $"Vale para: {string.Join(", ", entry.Technologies)}",
        $"Promovido em: {entry.PromotedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}",
        "Promovido por uma pessoa a partir de outro projeto dela: argumento de engenharia, nunca convenção deste projeto.");
}
