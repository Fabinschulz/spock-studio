namespace Mariliz.Application.Cloud;

// Nunca dentro de um projeto.
public interface ICloudStore
{
    IReadOnlyList<CloudConnection> Connections();

    void SaveConnection(CloudConnection connection);

    void RemoveConnection(string connectionId);

    IReadOnlyList<CloudProjectLink> Links();

    void SaveLink(CloudProjectLink link);

    void RemoveLink(string linkId);
}
