using System.Text.Json.Serialization;

namespace Mariliz.Application.Context;

public static class ImpactModes
{
    /// <summary>O alvo é um nome de código (classe, função, membro): o motor achou onde ele é declarado.</summary>
    public const string Symbol = "symbol";

    /// <summary>O alvo é um arquivo do projeto.</summary>
    public const string File = "file";

    /// <summary>Nada no índice responde ao alvo.</summary>
    public const string None = "none";
}

public static class ImpactKinds
{
    /// <summary>Não vem do mapa: é um arquivo em que a busca por texto achou o nome inteiro.</summary>
    public const string Mention = "mention";
}

/// <summary>O que um consumidor da <c>spock_impact</c> pode pedir além do alvo. O padrão é o resultado de sempre: um salto, sem filtro.</summary>
/// <param name="Limit">Quantos arquivos dependentes trazer.</param>
/// <param name="Depth">Quantos saltos para trás (dependentes dos dependentes), de 1 a <see cref="ReachQuery.MaxDepth"/>.</param>
/// <param name="IncludeTests">Os testes que a travessia alcançou saem numa lista própria (<see cref="ImpactReach.Tests"/>), fora de <see cref="ImpactReport.Dependents"/>.</param>
/// <param name="MinConfidence">Vazio (todas as relações), <see cref="MapConfidence.Extracted"/> ou <see cref="MapConfidence.Inferred"/>: a classe mínima de uma aresta atravessada.</param>
/// <param name="IncludeAttention">Pergunta ao motor a faixa de atenção do alvo e dos arquivos mostrados (<see cref="ImpactReport.Attention"/>). Não muda a travessia, por isso não entra em <see cref="IsDefault"/>.</param>
/// <param name="IncludeEntryPoints">Pergunta ao motor quais pontos de entrada alcançam o alvo e os arquivos mostrados (<see cref="ImpactReport.EntryPoints"/>). Como a atenção, não muda a travessia.</param>
/// <param name="IncludeCapabilities">Traz a capacidade candidata de cada ponto de entrada listado. A capacidade se identifica pelo ponto de entrada, então este pedido inclui o anterior.</param>
public sealed record ImpactQuery(
    int Limit = ProjectImpact.DefaultLimit, int Depth = 1, bool IncludeTests = false, string MinConfidence = "", bool IncludeAttention = false,
    bool IncludeEntryPoints = false, bool IncludeCapabilities = false)
{
    /// <summary>Só a travessia de um salto com tudo no padrão, que é o resultado que existia antes de <c>depth</c>.</summary>
    public bool IsDefault => Depth == 1 && !IncludeTests && MinConfidence.Length == 0;
}

/// <param name="Line">Linha do arquivo no disco, de 1 em diante.</param>
public sealed record ImpactLine(int Line, string Text);

/// <summary>Como o motor chegou ao arquivo: o que o distingue de uma menção por texto, que o mapa não ligou.</summary>
/// <param name="Distance">Quantos saltos o separam do alvo (1 é dependente direto).</param>
/// <param name="Strength">Um de <see cref="ImpactStrength"/>: faixa nomeada, nunca probabilidade.</param>
/// <param name="PathConfidence">A menor classe de confiança do caminho.</param>
/// <param name="Route">Do alvo até o arquivo (os dois pontas incluídas); só arquivos que passam pelas regras de conhecimento de agora. Chama-se rota e não caminho porque <see cref="ImpactDependent.Path"/> já é o arquivo.</param>
/// <param name="Evidence">Onde o extrator viu cada relação da rota (posições, nunca o trecho).</param>
/// <param name="Candidates">Só em <see cref="ImpactStrength.Possible"/> por chave ambígua: os arquivos que a chave alcança; o motor não atravessa por ela.</param>
public sealed record ImpactWay(
    int Distance, string Strength, string PathConfidence, IReadOnlyList<string> Route, IReadOnlyList<ReachEvidence> Evidence, IReadOnlyList<string> Candidates,
    int CandidatesTotal);

/// <param name="Kind"><c>uses</c>, <c>imports</c>, <c>tests</c> (do mapa) ou <c>mention</c> (da busca por texto).</param>
/// <param name="Lines">Onde o nome aparece no arquivo (de um dependente direto) ou onde o extrator viu a relação (de um transitivo); vazio quando o mapa liga o arquivo por outro nome ou ele mudou depois da indexação.</param>
/// <param name="Way">Nulo numa menção por texto.</param>
public sealed record ImpactDependent(string Path, string Kind, IReadOnlyList<ImpactLine> Lines, ImpactWay? Way = null);

public sealed record ImpactDefinition(string Path, int Line, string? Heading);

/// <summary>
/// O que a travessia do motor trouxe além da lista de dependentes. <see cref="BlindSpots"/> nunca vem vazio: uma resposta sem ponto cego pareceria uma
/// garantia que o mapa não dá.
/// </summary>
/// <param name="Depth">A profundidade usada pelo motor.</param>
/// <param name="Tests">Só com <see cref="ImpactQuery.IncludeTests"/>: os testes alcançados, do mais próximo e firme ao mais distante e fraco.</param>
/// <param name="TestsTotal">Quantos testes a travessia alcançou, antes do limite.</param>
/// <param name="Answered">O motor respondeu à travessia. Falso é "ninguém perguntou ou o mapa ficou mudo", não "nenhum dependente": quem conta resultado confere isto antes. Fica fora do JSON: é só do processo, e a resposta de quem pergunta ao motor não muda.</param>
/// <param name="Cut">O que os tetos do motor tiraram; a lista de <see cref="ImpactReport.Dependents"/> pode ter ainda menos, pelo limite e pelo orçamento de texto.</param>
public sealed record ImpactReach(
    int Depth, int? GraphRevision, IReadOnlyList<ImpactDependent> Tests, int TestsTotal, ReachCut Cut, ReachStale Stale, IReadOnlyList<ReachBlindSpot> BlindSpots,
    [property: System.Text.Json.Serialization.JsonIgnore] bool Answered = true)
{
    /// <summary>A resposta de quem não chegou a perguntar ao motor (sem índice, alvo que não existe): o ponto cego é o próprio motivo.</summary>
    public static ImpactReach NothingSearched(string reason) =>
        new(1, null, [], 0, new ReachCut([], 0, 0), new ReachStale(false, []), [new ReachBlindSpot(BlindSpotKinds.NotIndexed, reason, null)], Answered: false);
}

/// <param name="Mode">Um de <see cref="ImpactModes"/>.</param>
/// <param name="Indexed">O projeto tem índice (e o motor respondeu).</param>
/// <param name="Total">Quantos dependentes distintos a análise achou, antes do limite.</param>
/// <param name="Withheld">Arquivos que o mapa liga e que saíram das regras de conhecimento de agora ou não existem mais.</param>
/// <param name="Attention">Só com <see cref="ImpactQuery.IncludeAttention"/>: a faixa e os sinais do alvo e dos arquivos mostrados, na ordem de atenção; nulo é "não pedido" (e uma lista vazia, "pedido e sem resposta para estes arquivos").</param>
/// <param name="EntryPoints">Só com <see cref="ImpactQuery.IncludeEntryPoints"/> ou <see cref="ImpactQuery.IncludeCapabilities"/>; nulo é "não pedido" e fica fora do JSON, como a atenção.</param>
/// <param name="AttentionRules">As regras dos sinais e das faixas que aparecem em <paramref name="Attention"/>; nulo sem o pedido. Os dois campos ficam fora do JSON quando nulos: a resposta que a tela lê continua a mesma sem o pedido.</param>
public sealed record ImpactReport(
    string Mode, bool Indexed, IReadOnlyList<ImpactDefinition> Definitions, IReadOnlyList<ImpactDependent> Dependents, int Total, int Withheld,
    IReadOnlyList<string> Limitations, ImpactReach Reach,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AttentionEntry>? Attention = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AttentionSignalRule>? AttentionRules = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImpactEntryPoints? EntryPoints = null);
