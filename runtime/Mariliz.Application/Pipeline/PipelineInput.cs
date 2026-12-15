using System.Text.RegularExpressions;
using Mariliz.Application.Execution;
using Mariliz.Application.Protocol;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Pipeline;

/// <summary>
/// Valida o que chega para a tarefa do ciclo. Recusa (com <c>INVALID_PARAMS</c>) o que não faz sentido em vez de cortar em silêncio, e recusa
/// segredo em qualquer campo de texto: referência, fato e motivo vão para o disco e para a trilha da tarefa.
/// </summary>
public static partial class PipelineInput
{
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._#-]{0,63}\z")]
    private static partial Regex KeyPattern();

    [GeneratedRegex(@"\A[0-9a-f]{16,64}\z")]
    private static partial Regex HashPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._/-]{0,127}\z")]
    private static partial Regex BranchPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9._:/#@+=%?&~-]{0,199}\z")]
    private static partial Regex RefPattern();

    [GeneratedRegex(@"\A[a-z][a-z0-9_]{0,31}\z")]
    private static partial Regex FactKeyPattern();

    [GeneratedRegex(@"\A[A-Za-z0-9._:/#@+-]{1,80}\z")]
    private static partial Regex FactValuePattern();

    private static EngineException Invalid(string message) => new(ProtocolErrorCodes.InvalidParams, message);

    public static string Key(string? value, string field)
    {
        var key = value?.Trim() ?? "";
        return KeyPattern().IsMatch(key) ? key : throw Invalid($"'{field}' precisa ser uma chave de item (letras, números, '.', '_', '#' e '-', até 64 caracteres).");
    }

    public static string Hash(string? value, string field)
    {
        var hash = value?.Trim().ToLowerInvariant() ?? "";
        return HashPattern().IsMatch(hash) ? hash : throw Invalid($"'{field}' precisa ser um hash em hexadecimal (16 a 64 caracteres), calculado sobre o conteúdo que o artefato representa.");
    }

    public static string Branch(string? value, string field)
    {
        var branch = value?.Trim() ?? "";
        var ok = BranchPattern().IsMatch(branch) && !branch.Contains("..", StringComparison.Ordinal) && !branch.Contains("//", StringComparison.Ordinal)
            && !branch.EndsWith('/') && !branch.EndsWith('.') && !branch.EndsWith(".lock", StringComparison.Ordinal);
        return ok ? branch : throw Invalid($"'{field}' precisa ser o nome de uma branch (letras, números, '.', '_', '-' e '/', até 128 caracteres).");
    }

    public static string Ref(string? value, string field)
    {
        var text = value?.Trim() ?? "";
        if (!RefPattern().IsMatch(text) || text.Contains("..", StringComparison.Ordinal))
            throw Invalid($"'{field}' precisa ser uma referência curta (id, branch ou URL, sem espaço, até {PipelineLimits.MaxRefChars} caracteres): o conteúdo não entra aqui.");
        return NoSecret(text, field);
    }

    public static string Reason(string? value, string field)
    {
        var text = Regex.Replace(value ?? "", @"\s+", " ", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(250)).Trim();
        if (text.Length is 0 or > PipelineLimits.MaxReasonChars || text.Any(char.IsControl))
            throw Invalid($"'{field}' precisa ser um texto de 1 a {PipelineLimits.MaxReasonChars} caracteres.");
        return NoSecret(text, field);
    }

    public static string? OptionalReason(string? value, string field) => string.IsNullOrWhiteSpace(value) ? null : Reason(value, field);

    public static IReadOnlyDictionary<string, string> Facts(IReadOnlyDictionary<string, string> facts)
    {
        if (facts.Count > PipelineLimits.MaxFacts) throw Invalid($"'facts' passa de {PipelineLimits.MaxFacts} fatos.");
        var clean = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in facts)
        {
            if (!FactKeyPattern().IsMatch(key)) throw Invalid("Cada chave de 'facts' precisa ter de 1 a 32 caracteres: letra minúscula, número ou '_'.");
            if (!FactValuePattern().IsMatch(value)) throw Invalid($"O fato '{key}' precisa ser um valor curto (até {PipelineLimits.MaxFactValueChars} caracteres, sem espaço).");
            clean[key] = NoSecret(value, $"facts.{key}");
        }
        return clean;
    }

    public static string PullRequestUrl(string? value, string field)
    {
        var text = value?.Trim() ?? "";
        if (text.Length is 0 or > PipelineLimits.MaxRefChars || !Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0 || text.Any(char.IsWhiteSpace) || text.Any(char.IsControl))
            throw Invalid($"'{field}' precisa ser um endereço https sem credenciais, de até {PipelineLimits.MaxRefChars} caracteres.");
        return NoSecret(text, field);
    }

    public static string Actor(string? value) =>
        string.IsNullOrWhiteSpace(value) ? PipelineActors.Person
            : PipelineActors.All.Contains(value, StringComparer.Ordinal) ? value
            : throw Invalid($"'actor' precisa ser um destes: {string.Join(", ", PipelineActors.All)}.");

    private static string NoSecret(string text, string field) =>
        SecretScanner.ContainsSecret(text) ? throw Invalid($"'{field}' parece conter um segredo: referências, fatos e motivos não levam credencial.") : text;
}
