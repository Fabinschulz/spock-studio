namespace Mariliz.Application.Integrations;

// Lê, na hora do uso, a credencial que uma ferramenta de linha de comando já guarda para a pessoa. O Spock nunca a grava.
public interface ICliCredentialReader
{
    bool Supports(string provider);

    Task<string> ReadAsync(string provider, CancellationToken ct);
}
