using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Context;

/// <summary>As pendências de fim de turno que o hook já lembrou, por identidade da árvore (TreeIdentity): nunca o texto da alteração.</summary>
public interface IEndOfTurnStore
{
    bool WasReminded(string projectId, string treeId);

    void MarkReminded(string projectId, string treeId);
}
