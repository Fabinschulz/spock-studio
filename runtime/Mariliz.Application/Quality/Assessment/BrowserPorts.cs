using Mariliz.Application.Network;

namespace Mariliz.Application.Quality.Assessment;

/// <param name="Address">O IP que o motor conferiu para o nome: o navegador resolve o nome para este endereço e para nenhum outro.</param>
public sealed record BrowserHostRule(string Host, string Address);

/// <summary>O tamanho da janela do navegador, em pixels do CSS. Só os tamanhos de <see cref="BrowserViewports"/> são aceitos.</summary>
public sealed record BrowserViewport(string Id, int Width, int Height);

public static class BrowserViewports
{
    public const string Laptop = "laptop";

    // Um conjunto fechado, e não largura e altura livres: um tamanho absurdo pesaria na memória do navegador e no quadro que sobe para a tela.
    public static readonly IReadOnlyList<BrowserViewport> All =
    [
        new("desktop", 1440, 900), new(Laptop, 1280, 720), new("tablet", 768, 1024), new("mobile", 390, 844)
    ];

    public static BrowserViewport Default => All.Single(item => item.Id == Laptop);

    public static BrowserViewport? Find(string? id) => id is null ? null : All.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.Ordinal));
}

/// <param name="Scope">As regras de origem e de escrita que o adaptador aplica a cada requisição.</param>
/// <param name="HostRules">Todo nome que não está aqui não resolve no navegador.</param>
/// <param name="Viewport">Nulo vale o tamanho padrão (<see cref="BrowserViewports.Default"/>).</param>
public sealed record BrowserLaunch(string BaseUrl, NetworkScope Scope, IReadOnlyList<BrowserHostRule> HostRules, TimeSpan StepTimeout, BrowserViewport? Viewport = null);

public sealed record BrowserAvailability(bool Available, string? Reason);

/// <summary>
/// Um passo já resolvido. Classe, e não record: um record imprime todos os campos, e o texto de um passo de senha pode parar numa
/// mensagem de erro.
/// </summary>
public sealed class BrowserStep(string kind)
{
    public string Kind { get; } = kind;

    public StepLocator? Target { get; init; }

    // O valor a digitar ou a esperar. Num passo sensível é a credencial de teste.
    public string? Text { get; init; }

    // Só no passo open: o endereço absoluto, já conferido contra a origem da aplicação.
    public string? Url { get; init; }

    public string? Path { get; init; }

    public string? Method { get; init; }

    public int? Status { get; init; }

    public bool Sensitive { get; init; }

    public TimeSpan Timeout { get; init; }

    public override string ToString() => $"[passo {Kind}]";
}

/// <param name="State">done, unmet ou blocked (<see cref="StepStates"/>).</param>
public sealed record BrowserStepResult(string State, string? Code = null, string? Detail = null);

/// <param name="Code">UNDECLARED_WRITE ou um dos NETWORK_*. Só o vocabulário fechado: qualquer outro código vira erro de passo.</param>
/// <param name="Origin">Só esquema, nome e porta: o caminho e a consulta podem carregar token.</param>
public sealed record RequestViolation(string Code, string Method, string Origin, string ResourceType);

public sealed class BrowserDriverException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

/// <param name="Url">O endereço em que a página parou, depois de redirecionamentos.</param>
/// <param name="Title">O título que a página declara: texto dela, tratado como dado.</param>
/// <param name="Links">Os destinos de <c>a[href]</c> como o navegador os resolve, no máximo o pedido.</param>
public sealed record PageObservation(string Url, string? Title, IReadOnlyList<string> Links);

/// <param name="Png">A imagem; nulo quando não saiu.</param>
/// <param name="Refused">Por que o adaptador não deu a imagem de propósito (<see cref="EvidenceRefusals"/>); nulo quando só não saiu.</param>
public sealed record EvidenceShot(byte[]? Png, string? Refused);

public static class EvidenceRefusals
{
    /// <summary>O valor de uma credencial de teste aparece no texto da página: nenhuma máscara de campo cobriria isso.</summary>
    public const string SecretOnPage = "SECRET_ON_PAGE";
}
