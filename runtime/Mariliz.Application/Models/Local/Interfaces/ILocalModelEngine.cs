namespace Mariliz.Application.Models.Local;

// Um motor local de modelos. Falar com o motor é a única responsabilidade: quem decide o que baixar e quando é o LocalModelService.
public interface ILocalModelEngine
{
    LocalEngineSpec Spec { get; }

    // Nunca lança por motor desligado: "não responde" é uma resposta, é o que a tela mostra.
    Task<LocalEngineProbe> ProbeAsync(CancellationToken ct);

    Task PullAsync(string modelRef, IProgress<LocalPullProgress> progress, CancellationToken ct);

    Task RemoveAsync(string modelRef, CancellationToken ct);
}
