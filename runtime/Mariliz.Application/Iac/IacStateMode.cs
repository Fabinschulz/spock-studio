namespace Mariliz.Application.Iac;

// Onde vive o state de uma raiz: remoto (S3, azurerm, gcs...), local num caminho absoluto fora da cópia, ou local dentro
// da pasta da configuração (o Spock aplica na cópia e devolve o state ao projeto, conferindo conflito).
public enum IacStateMode
{
    Remote,
    LocalAbsolute,
    LocalInProject
}
