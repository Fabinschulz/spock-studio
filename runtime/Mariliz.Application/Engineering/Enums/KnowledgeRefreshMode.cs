namespace Mariliz.Application.Engineering;

public enum KnowledgeRefreshMode
{
    /// <summary>Relê todos os arquivos. É a conferência de quando o projeto abre, do botão da tela e da rotina.</summary>
    Reconcile,

    /// <summary>
    /// Pergunta ao git o que mudou e relê só isso, mais o que o git não rastreia. Sem git, sem leitura anterior ou com a última
    /// conferência completa velha demais, vira <see cref="Reconcile"/>.
    /// </summary>
    Fast
}
