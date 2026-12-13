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

/// <summary>
/// O navegador, visto pelo motor. A implementação mora fora do executável do motor: o domínio não conhece a ferramenta que
/// dirige a página, e o que o motor sabe é este vocabulário fechado.
/// Quem implementa garante: nomes só resolvem pelos <see cref="BrowserLaunch.HostRules"/> (sem DNS próprio e sem proxy), sem
/// service worker, origem, método e WebSocket fora do escopo são barrados e voltam em <see cref="IBrowserScenario.TakeViolations"/>,
/// escrita só passa se o cenário a declarou, o conteúdo da página nunca é tratado como instrução, o texto de um passo
/// sensível não vai para log, rastro, HAR nem imagem (nem o registro de chamadas do Playwright), o localizador é sempre dado e
/// nunca seletor (getByRole, getByLabel, getByTestId), um <c>open</c> com resposta de erro ou falha de rede não volta como
/// feito, só GET, HEAD e preflight passam como leitura (qualquer outro método é escrita, e origem só de leitura nunca
/// aceita escrita), o perfil é temporário e apagado ao fim, o cancelamento e o prazo do passo interrompem o passo em curso
/// e o valor de um campo de senha sai mascarado no retrato.
/// </summary>
public interface IBrowserDriver
{
    BrowserAvailability Availability();

    Task<IBrowserSession> OpenAsync(BrowserLaunch launch, CancellationToken ct);
}

// Um navegador aberto. Cada cenário nasce num contexto novo, sem cookie nem armazenamento do anterior.
public interface IBrowserSession : IAsyncDisposable
{
    Task<IBrowserScenario> BeginScenarioAsync(IReadOnlyList<DeclaredWrite> writes, CancellationToken ct);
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

public interface IBrowserScenario : IAsyncDisposable
{
    Task<BrowserStepResult> ExecuteAsync(BrowserStep step, CancellationToken ct);

    // O retrato de acessibilidade da página: texto, cortado pelo adaptador em maxChars antes de voltar. Pode trazer o que a
    // pessoa digitou, e por isso só sai do motor redigido.
    Task<string> SnapshotAsync(int maxChars, CancellationToken ct);

    // Lê a página aberta, sem clicar nem digitar: endereço final, título e destinos dos links. É um roteiro fixo do adaptador; nenhum
    // seletor ou texto de fora entra nele.
    Task<PageObservation> ObserveAsync(int maxLinks, CancellationToken ct);

    // Um quadro da página para a visualização ao vivo: JPEG, com todo campo de texto coberto antes de a imagem sair do navegador.
    // Nulo quando o quadro não pôde ser tirado: a visualização perde um quadro e o passo não muda. O quadro nunca vira evidência.
    Task<byte[]?> CaptureFrameAsync(CancellationToken ct);

    // O endereço da página no último quadro tirado: só esquema, nome, porta e caminho, sem consulta, fragmento nem credencial (uma
    // consulta carrega token com frequência). Nulo quando o adaptador não o informa.
    string? LastFrameUrl => null;

    // Uma imagem da página para a evidência, em PNG e sem perda: a QA confere valores e detalhe visual, e um desfoque ou uma tarja
    // sobre tudo tiraria isso. A única cobertura é pontual: campo de senha e campo onde a credencial de teste foi digitada. O adaptador
    // não devolve imagem quando o valor da credencial aparece no texto da página, e diz isso em <see cref="EvidenceShot.Refused"/>.
    // Sem imagem e sem recusa vale "não foi possível": o passo não muda. A imagem só sai daqui para o disco do motor, nunca para a tela
    // pelo caminho dos quadros.
    Task<EvidenceShot> CaptureEvidenceAsync(CancellationToken ct) => Task.FromResult(new EvidenceShot(null, null));

    // As requisições que o adaptador barrou desde a última chamada.
    IReadOnlyList<RequestViolation> TakeViolations();
}
