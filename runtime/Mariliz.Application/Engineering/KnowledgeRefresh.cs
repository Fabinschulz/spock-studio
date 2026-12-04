namespace Mariliz.Application.Engineering;

public static class KnowledgeRefreshOutcomes
{
    public const string UpToDate = "upToDate";
    public const string Updated = "updated";
    // Sobrou fonte mudada fora do índice: o banco recusou, o documento não cabe em uma rodada ou as rodadas acabaram.
    public const string Partial = "partial";
    // Só na resposta a quem estava esperando: a atualização não terminou no tempo da espera e continua em segundo plano. Nunca é gravado.
    public const string Running = "running";
}

public static class KnowledgeRefreshStages
{
    public const string Reading = "reading";
    public const string Writing = "writing";
}

/// <param name="Sources">Fontes na lista desta atualização; zero enquanto os arquivos são lidos.</param>
/// <param name="Written">Documentos gravados nesta atualização até agora.</param>
/// <param name="Pending">Fontes cuja versão de hoje ainda não está no índice.</param>
public sealed record KnowledgeRefreshProgress(DateTimeOffset StartedAt, string Stage, int Sources, int Written, int Pending);

/// <param name="Progress">Nulo quando nenhuma atualização deste projeto está rodando neste processo.</param>
/// <param name="Last">A última atualização terminada; nulo enquanto o índice nunca foi atualizado nesta máquina.</param>
public sealed record KnowledgeRefreshStatus(string ProjectId, KnowledgeRefreshProgress? Progress, KnowledgeRefresh? Last);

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
