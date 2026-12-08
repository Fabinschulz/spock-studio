namespace Mariliz.Application.Iac;

// Qual projeto do Spock usa cada state remoto: dois projetos nunca dividem o mesmo.
public interface IIacStateRegistry
{
    IReadOnlyList<string> Owners(string identity);

    void Claim(string identity, string projectId);
}
