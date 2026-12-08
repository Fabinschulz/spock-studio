namespace Mariliz.Application.Iac;

public interface IIacStateReader
{
    // Lê o bloco backend dos .tf/.tofu da pasta, como texto: só tipo e configurações seguras.
    IacBackend? Backend(string projectRoot, string folder);

    // Se a pasta tem bloco provider ou backend: é uma raiz, não um módulo.
    bool IsRoot(string projectRoot, string folder);

    // Arquivos de state local que existem na pasta (relativos a ela).
    IReadOnlyList<string> LocalStateFiles(string projectRoot, string folder);

    // Os providers declarados com bloco provider na pasta (aws, azurerm, google...).
    IReadOnlyList<string> Providers(string projectRoot, string folder);
}
