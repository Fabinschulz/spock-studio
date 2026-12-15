namespace Mariliz.Application.Quality.Assessment;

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
