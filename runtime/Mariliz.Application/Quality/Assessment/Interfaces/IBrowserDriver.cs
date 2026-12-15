namespace Mariliz.Application.Quality.Assessment;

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
