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

/// <summary>
/// O que a última atualização completa viu no projeto, gravado ao lado do índice. É o ponto de partida da seguinte: diz o que o índice
/// já tem (para o texto só viajar quando mudou) e, com o git, o que não precisa ser relido.
/// </summary>
/// <param name="Rules">Formato deste registro e limites usados na leitura. Com outro valor, o registro não serve.</param>
/// <param name="Digest">O resumo das fontes, igual ao do <see cref="KnowledgeRefreshState"/> gravado junto: liga os dois arquivos.</param>
/// <param name="ReconciledAt">A última vez em que todos os arquivos foram relidos.</param>
/// <param name="Head">O commit do HEAD naquela leitura. Nulo quando o git não respondeu pela pasta.</param>
/// <param name="Dirty">Arquivos rastreados que diferiam do HEAD naquela leitura: o git não diz se mudaram de novo depois.</param>
/// <param name="Sources">Caminho e hash de tudo o que foi para o índice (arquivos e documentos do motor).</param>
/// <param name="Withheld">Arquivos que as regras de caminho aceitam e o conteúdo tirou (vazio, binário ou possível segredo).</param>
/// <param name="ActivityHead">O commit até onde o histórico do git já está no índice. Só avança depois de os commits terem sido gravados: se a gravação falhar, a próxima atualização lê de onde parou.</param>
/// <param name="ActivityReadAt">Quando o histórico chegou a esse commit: a última leitura do git que trouxe commits novos. Nulo antes deste campo.</param>
public sealed record KnowledgeScan(
    string Rules,
    string Digest,
    DateTimeOffset ReconciledAt,
    string? Head,
    IReadOnlyList<string> Dirty,
    IReadOnlyDictionary<string, string> Sources,
    IReadOnlyList<string> Withheld,
    string? ActivityHead = null,
    DateTimeOffset? ActivityReadAt = null);

public interface IKnowledgeScanStore
{
    // Nulo quando não há registro legível: a atualização relê o projeto.
    KnowledgeScan? ReadScan(string projectId);

    void WriteScan(string projectId, KnowledgeScan scan);
}
