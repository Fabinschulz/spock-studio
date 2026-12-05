using Mariliz.Application.Engineering;
using Mariliz.Application.Integrations;

namespace Mariliz.Application.Registry;

public static class SharedStates
{
    public const string Active = "active";
    public const string Demoted = "demoted";
}

/// <summary>
/// Um conhecimento promovido: a versão geral de um registro aprovado de um projeto, na biblioteca da pessoa (fora de qualquer projeto).
/// O registro guarda de qual projeto veio; quem consome vê só "de outro projeto seu".
/// </summary>
public sealed record SharedKnowledgeEntry(
    string Id,
    string Kind,
    string Title,
    string WhatIs,
    string Problem,
    string WhenToUse,
    string WhenToAvoid,
    IReadOnlyList<string> Technologies,
    string State,
    string SourceProjectId,
    string SourceEntryId,
    DateTimeOffset PromotedAt,
    DateTimeOffset? DemotedAt,
    string? Note);

public interface ISharedKnowledgeStore
{
    IReadOnlyList<SharedKnowledgeEntry> List();
    SharedKnowledgeEntry? Get(string entryId);
    void Save(SharedKnowledgeEntry entry);

    // Fechado por padrão: sem registro, o projeto não consome nada da biblioteca.
    bool Consumes(string projectId);
    void SetConsumption(string projectId, bool enabled);
}

/// <summary>
/// O que a busca, a lista de fontes e o registro de leituras precisam para tratar a biblioteca. Agrupado porque os três andam juntos
/// em cada lugar que monta uma busca no índice.
/// </summary>
public sealed record SharedKnowledgeAccess(ISharedKnowledgeStore Store, ITechnologyProfileStore Profiles, IAuditLog Audit);
