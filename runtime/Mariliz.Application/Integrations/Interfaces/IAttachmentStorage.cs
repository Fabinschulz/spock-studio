namespace Mariliz.Application.Integrations;

// Onde ficam os anexos baixados: na pasta de dados do Spock, por projeto e por ticket, nunca dentro do repositório do usuário.
public interface IAttachmentStorage
{
    /// <summary>Grava o arquivo e devolve o caminho completo. O nome já vem sanitizado; o armazenamento confere de novo que o destino fica dentro da pasta do ticket.</summary>
    string Save(string projectId, string key, string storedName, byte[] content);

    /// <summary>O registro do que foi baixado ou recusado; um arquivo que sumiu do disco volta como não baixado.</summary>
    IReadOnlyList<AttachmentRecord> Read(string projectId, string key);

    void Write(string projectId, string key, IReadOnlyList<AttachmentRecord> records);

    /// <summary>A pasta do ticket (que pode não existir ainda).</summary>
    string Folder(string projectId, string key);
}
