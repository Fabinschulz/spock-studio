namespace Mariliz.Application.Execution;

// Ao lado do diário e fora dele: ligar não reescreve o diário.
public interface IRunLinkStore
{
    IReadOnlyList<RunLink> LoadLinks(string projectId, string runId);

    IReadOnlyList<(string RunId, IReadOnlyList<RunLink> Links)> ListLinked(string projectId);
    void SaveLinks(string projectId, string runId, IReadOnlyList<RunLink> links);
}
