using System.Text.RegularExpressions;

namespace Mariliz.Application.Cloud;

/// <param name="Url">A página onde a pessoa confirma o login. Sempre https, sem usuário e sem porta.</param>
/// <param name="Code">O código que a página pede para confirmar que o login é da pessoa.</param>
public sealed record CloudLoginPrompt(string Url, string Code);

// Lê a saída do CLI e acha a página e o código do login por dispositivo. Cada CLI escreve de um jeito: o aws separa a URL e o
// código em linhas e repete a URL (a segunda "preenche o código sozinha"), o az escreve tudo numa frase. Só entrega um aviso quando
// há página e código, e de novo se um deles mudar. Uma linha que não é nenhuma das duas coisas é ignorada, e nada dela é guardado.
internal sealed partial class CloudLoginScanner
{
    private const int MaxUrlLength = 2048;

    private string? _url;
    private string? _autofillUrl;
    private string? _code;
    private bool _autofillNext;
    private CloudLoginPrompt? _last;

    public CloudLoginPrompt? Feed(string line)
    {
        var text = line.Trim();
        if (text.Length == 0) return null;

        // A dica vem na linha anterior à URL; na mesma linha, vale para a URL dela.
        if (AutofillHint().IsMatch(text)) _autofillNext = true;

        foreach (Match match in UrlPattern().Matches(text))
        {
            if (Safe(match.Value.TrimEnd('.', ',', ';', ')', ']')) is not { } url) continue;
            var carriesCode = url.Contains("user_code=", StringComparison.Ordinal);
            if (carriesCode && UserCodeParameter().Match(url) is { Success: true } inUrl) _code ??= inUrl.Groups[1].Value;
            if (_autofillNext || carriesCode) _autofillUrl ??= url;
            else _url ??= url;
            _autofillNext = false;
        }

        if (CodeOnItsOwnLine().Match(text) is { Success: true } alone) _code = alone.Groups[1].Value;
        else if (CodeInSentence().Match(text) is { Success: true } sentence) _code = sentence.Groups[1].Value;

        var page = _autofillUrl ?? _url;
        if (page is null || _code is null) return null;
        var prompt = new CloudLoginPrompt(page, _code);
        if (prompt == _last) return null;
        _last = prompt;
        return prompt;
    }

    // O endereço sai na tela e vai ao navegador: só https de verdade, sem usuário nem porta, e de tamanho razoável.
    private static string? Safe(string candidate)
    {
        if (candidate.Length > MaxUrlLength || !Uri.TryCreate(candidate, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0 || !uri.IsDefaultPort || uri.Host.Length == 0) return null;
        return candidate.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)) ? null : candidate;
    }

    [GeneratedRegex(@"https://\S+")]
    private static partial Regex UrlPattern();

    [GeneratedRegex(@"autofill", RegexOptions.IgnoreCase)]
    private static partial Regex AutofillHint();

    [GeneratedRegex(@"[?&]user_code=([A-Za-z0-9\-]{4,16})")]
    private static partial Regex UserCodeParameter();

    // O aws: o código sozinho na linha, em blocos de letras e números (ABCD-EFGH).
    [GeneratedRegex(@"^([A-Z0-9]{4}(?:-[A-Z0-9]{4})+)$")]
    private static partial Regex CodeOnItsOwnLine();

    // O az: "... and enter the code ABCD1234 to authenticate."
    [GeneratedRegex(@"(?i:enter the code)\s+([A-Z0-9\-]{6,16})\b")]
    private static partial Regex CodeInSentence();
}
