namespace Mariliz.Application.Context;

/// <summary>O sentido de uma relação a partir de um arquivo (<c>contracts.messages.REACH_DIRECTIONS</c>).</summary>
public static class RelationDirections
{
    /// <summary>Quem depende do arquivo.</summary>
    public const string In = "in";

    /// <summary>De quem o arquivo depende.</summary>
    public const string Out = "out";

    public const string Both = "both";

    public static readonly IReadOnlyList<string> All = [In, Out, Both];
}

/// <summary>
/// O que perguntar ao <c>between</c>. Valores acima do máximo do contrato são trazidos para o máximo; sentido, tipo ou piso fora do vocabulário é erro de
/// quem chama e o pedido não sai.
/// </summary>
/// <param name="Direction">Um de <see cref="RelationDirections"/>: <c>out</c> é a origem depender do destino; <c>in</c>, o contrário.</param>
/// <param name="MaxDepth">O maior caminho procurado, em saltos.</param>
/// <param name="Slack">Quantos saltos além do menor caminho ainda contam como caminho curto.</param>
public sealed record PathsQuery(
    string Direction = RelationDirections.Both, int MaxDepth = PathsQuery.DepthCeiling, int Slack = PathsQuery.DefaultSlack, int MaxPaths = PathsQuery.DefaultPaths,
    IReadOnlyList<string>? Kinds = null, string MinConfidence = "")
{
    // Os mesmos números do contrato (contracts.messages.BETWEEN_*).
    public const int DepthCeiling = ReachQuery.MaxDepth;
    public const int DefaultSlack = 1;
    public const int SlackCeiling = 2;
    public const int DefaultPaths = 10;
    public const int PathsCeiling = 50;
}

/// <param name="Source">O arquivo que depende.</param>
/// <param name="Target">O arquivo de que depende.</param>
/// <param name="Evidence">Onde o extrator viu a relação, em <paramref name="Source"/>; nula quando o índice não a guardou.</param>
/// <param name="Candidates">Só em relação ambígua: os arquivos que a chave alcança; <paramref name="CandidatesTotal"/> é quantos são de verdade.</param>
public sealed record PathLink(
    string Source, string Target, string Kind, string Confidence, ReachEvidence? Evidence, IReadOnlyList<string> Candidates, int CandidatesTotal);

/// <param name="Direction"><c>out</c>: a origem depende do destino; <c>in</c>: o destino depende da origem.</param>
/// <param name="Files">Os arquivos do caminho, de quem depende até de quem se depende.</param>
public sealed record PathFound(
    string Direction, int Length, string Strength, string PathConfidence, IReadOnlyList<string> Files, IReadOnlyList<PathLink> Links);

/// <param name="Paths">Caminhos achados e não devolvidos por passar do teto pedido.</param>
/// <param name="Stopped">A listagem desistiu antes do fim: há mais caminhos curtos que não foram montados.</param>
/// <param name="Walk">Arquivos que o teto da travessia deixou sem abrir.</param>
public sealed record PathsCut(int Paths, bool Stopped, int Walk);

/// <summary>Como dois arquivos se ligam, como o motor responde. <see cref="BlindSpots"/> e <see cref="Limitations"/> nunca vêm vazios. Nenhum campo é probabilidade.</summary>
/// <param name="Shortest">O tamanho do menor caminho listado; nulo quando nenhum caminho conhecido foi achado.</param>
public sealed record PathsResult(
    int? GraphRevision, DateTimeOffset GeneratedAt, ReachSeed Source, ReachSeed Target, string Direction, int MaxDepth, int? Shortest, IReadOnlyList<PathFound> Paths,
    PathsCut Cut, IReadOnlyList<ReachBlindSpot> BlindSpots, ReachStale Stale, IReadOnlyList<string> Limitations);

/// <param name="Size">Quantos arquivos o grupo tem; <paramref name="Nodes"/> traz os primeiros, com os pedidos na frente.</param>
/// <param name="Example">Um dos menores ciclos do grupo que sai de um arquivo pedido e volta a ele.</param>
public sealed record CycleGroup(int Size, IReadOnlyList<string> Nodes, int NodesOmitted, IReadOnlyList<string> Example);

/// <summary>Os grupos em ciclo que passam por arquivos pedidos.</summary>
public sealed record CyclesResult(
    int? GraphRevision, DateTimeOffset GeneratedAt, int Total, int Omitted, IReadOnlyList<CycleGroup> Components, IReadOnlyList<ReachBlindSpot> BlindSpots,
    IReadOnlyList<string> Limitations);
