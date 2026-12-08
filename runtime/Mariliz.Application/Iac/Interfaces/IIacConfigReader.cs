namespace Mariliz.Application.Iac;

// O que os arquivos .tf e .tofu do projeto exigem em required_version. Só lê; nunca executa nada do projeto.
public interface IIacConfigReader
{
    IReadOnlyList<IacRequirement> Requirements(string projectRoot);

    // As pastas (relativas, com "/") que têm .tf ou .tofu, ignorando .terraform/, node_modules/ e afins.
    IReadOnlyList<string> Folders(string projectRoot);
}
