namespace Mariliz.Application.Engineering;

public static class KnowledgeRefreshOutcomes
{
    public const string UpToDate = "upToDate";
    public const string Updated = "updated";
    // Sobrou fonte mudada fora do índice: o banco recusou, o documento não cabe em uma rodada ou as rodadas acabaram.
    public const string Partial = "partial";
}

/// <param name="RefreshedAt">Quando as fontes foram conferidas contra o índice pela última vez.</param>
/// <param name="Sources">Quantas fontes o projeto tem hoje (arquivos, externas, decisões, referências e análise).</param>
/// <param name="Updated">Documentos gravados nesta atualização.</param>
/// <param name="Removed">Documentos que saíram do índice porque a fonte não existe mais ou saiu das regras.</param>
/// <param name="Pending">Fontes mudadas que ainda não entraram.</param>
/// <param name="Truncated">Documentos que bateram no teto de trechos e perderam o fim.</param>
/// <param name="Valid">O índice aceitou tudo o que recebeu e nenhum documento ficou sem trecho.</param>
public sealed record KnowledgeRefresh(
    string ProjectId,
    string Outcome,
    DateTimeOffset RefreshedAt,
    int Sources,
    int Updated,
    int Removed,
    int Pending,
    int Documents,
    int Chunks,
    int Truncated,
    bool Valid);

/// <param name="Digest">Resumo das fontes na última atualização: com o mesmo resumo e nada pendente, o índice não precisa ser aberto.</param>
public sealed record KnowledgeRefreshState(string Digest, KnowledgeRefresh Last);
