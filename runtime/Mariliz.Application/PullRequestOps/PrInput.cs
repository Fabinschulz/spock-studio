using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Core.Policy;

namespace Mariliz.Application.PullRequestOps;

/// <summary>Entrada de uma operação de pull request: branch e texto validados, sem segredo e sem caractere de controle, e nomes vindos do provedor limpos antes de aparecer.</summary>
internal static class PrInput
{
    internal static string? Branch(string? value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var branch = value.Trim();
        // O git não aceita nome de branch que comece com «-» (viraria opção de comando em quem o repassa).
        return branch.Length <= PrLimits.MaxBranchChars && TaskDeliveryMatcher.IsBranch(branch) && !branch.StartsWith('-') && !branch.EndsWith('/')
            && !branch.EndsWith(".lock", StringComparison.Ordinal)
            ? branch
            : throw PrErrors.Invalid($"'{field}' precisa ser o nome de uma branch.");
    }

    // Texto a enviar: sem caracteres de controle (só quebra de linha e tabulação) e dentro do limite. Nada é cortado em silêncio.
    internal static string? Text(string? value, string field, int max, bool singleLine = false)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (value.Length > max) throw PrErrors.Invalid($"'{field}' passa de {max} caracteres.");
        if (value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')) || (singleLine && value.Any(c => c is '\n' or '\r')))
            throw PrErrors.Invalid($"'{field}' tem caracteres de controle" + (singleLine ? " ou quebra de linha." : "."));
        return singleLine ? value.Trim() : value.Trim('\r', '\n').TrimEnd();
    }

    // O corpo de um pull request fica público para quem lê o repositório: nada que pareça segredo, nem a credencial desta conexão, sai daqui.
    internal static void RejectSecrets(PrOperation operation, ConnectorAccess access)
    {
        foreach (var text in new[] { operation.Title, operation.Body })
        {
            if (string.IsNullOrEmpty(text)) continue;
            if (SecretScanner.ContainsSecret(text) || (access.Secret.Length >= 8 && text.Contains(access.Secret, StringComparison.Ordinal)))
                throw new EngineException(PrErrors.ContentSecret, "O texto parece conter um segredo (token, chave ou senha). Tire-o antes de enviar: o corpo de um pull request é visível a quem lê o repositório.");
        }
    }

    internal static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    // Nome de check, de revisor e de branch vêm do provedor: sem caracteres de controle e com tamanho limitado.
    internal static string Clean(string text)
    {
        var cleaned = new string(text.Where(c => !char.IsControl(c)).ToArray());
        return cleaned.Length <= 80 ? cleaned : cleaned[..79] + "…";
    }
}
