namespace Mariliz.Application.Quality.Assessment;

// O que trafega, em linhas JSON, entre o motor e o processo do navegador. Um pedido por linha de entrada, uma resposta por linha
// de saída, na mesma ordem. O passo sensível leva o valor da credencial: o canal é o cano do processo filho, e nada daqui é gravado.
public static class BrowserCommands
{
    public const string Open = "open";
    public const string Begin = "begin";
    public const string Step = "step";
    public const string Snapshot = "snapshot";
    public const string Observe = "observe";
    public const string Violations = "violations";
    public const string Frame = "frame";
    public const string Evidence = "evidence";
    public const string End = "end";
    public const string Close = "close";
}

public sealed record WireLaunch(string BaseUrl, IReadOnlyList<string> Origins, IReadOnlyList<string> ReadOnlyOrigins, IReadOnlyList<BrowserHostRule> HostRules, int StepTimeoutMs, int? ViewportWidth = null, int? ViewportHeight = null);

public sealed record WireStep(string Kind, StepLocator? Target, string? Text, string? Url, string? Path, string? Method, int? Status, bool Sensitive, int TimeoutMs);

public sealed record WireRequest(int Id, string Cmd, WireLaunch? Launch = null, IReadOnlyList<DeclaredWrite>? Writes = null, WireStep? Step = null, int? MaxChars = null, int? MaxLinks = null);

/// <param name="Error">Só um código fechado; o texto de uma falha do navegador pode trazer o que estava na tela.</param>
/// <param name="Image">Na resposta de <see cref="BrowserCommands.Frame"/>: JPEG em base64, com os campos de texto cobertos; o endereço da página volta em <c>Url</c>, já sem consulta nem fragmento. Na de <see cref="BrowserCommands.Evidence"/>: PNG em base64, só com a senha e o usuário de teste cobertos; sem imagem, <c>Code</c> diz por que foi recusada.</param>
public sealed record WireResponse(
    int Id, bool Ok, string? State = null, string? Code = null, string? Detail = null, string? Text = null,
    IReadOnlyList<RequestViolation>? Violations = null, string? Error = null, string? Url = null, string? Title = null, IReadOnlyList<string>? Links = null,
    string? Image = null);
