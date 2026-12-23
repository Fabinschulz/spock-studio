namespace Mariliz.Application.Context;

/// <summary>
/// A faixa de um caminho do impacto, pela menor classe de confiança entre as arestas dele (documento 6, seção 3). É uma faixa nomeada, nunca uma
/// probabilidade: nenhum tipo desta família tem campo numérico de chance.
/// </summary>
public static class ImpactStrength
{
    /// <summary>Todas as arestas do caminho são explícitas no código (<see cref="MapConfidence.Extracted"/> ou <see cref="MapConfidence.Declared"/>).</summary>
    public const string Strong = "strong";

    /// <summary>Alguma aresta do caminho foi inferida (<see cref="MapConfidence.Inferred"/>).</summary>
    public const string Probable = "probable";

    /// <summary>Há dúvida no caminho: uma chave que leva a mais de um arquivo (<see cref="MapConfidence.Ambiguous"/>).</summary>
    public const string Possible = "possible";

    public static readonly IReadOnlyList<string> All = [Strong, Probable, Possible];

    /// <summary>Para ordenar do mais firme (0) para o mais fraco.</summary>
    public static int Order(string strength) => strength == Strong ? 0 : strength == Probable ? 1 : 2;
}

/// <summary>
/// Os tipos de ponto cego que o motor declara (<c>knowledge/analysis/blind_spots.py</c>), escritos à mão dos dois lados e conferidos por teste.
/// Um tipo que o motor passar a dizer e que não está aqui chega como texto: o cliente não o recusa, só não o conhece.
/// </summary>
public static class BlindSpotKinds
{
    public const string Approximation = "approximation";
    public const string Behavior = "behavior";
    public const string Reflection = "reflection";
    public const string AssemblyScan = "assembly_scan";
    public const string GlobalUsing = "global_using";
    public const string DynamicImport = "dynamic_import";
    public const string ComponentScan = "component_scan";
    public const string FileCeiling = "file_ceiling";
    public const string NotIndexed = "not_indexed";
    public const string NoExtractor = "no_extractor";
    public const string UnmappedLanguages = "unmapped_languages";
    public const string EdgesCut = "edges_cut";
    public const string DependentsCut = "dependents_cut";
    public const string StaleMap = "stale_map";
    public const string StaleUnchecked = "stale_unchecked";
    public const string AmbiguousEdges = "ambiguous_edges";

    /// <summary>Só na análise que segue para quem o arquivo depende: o mapa não liga o que é de fora do projeto.</summary>
    public const string ExternalDependencies = "external_dependencies";

    /// <summary>Entre dois arquivos, nenhum caminho foi achado (não prova que não se ligam).</summary>
    public const string NoKnownPath = "no_known_path";

    /// <summary>A busca de caminhos parou no teto de arquivos.</summary>
    public const string SearchCut = "search_cut";

    /// <summary>Uma linha de contagem no lugar dos arquivos que passaram do teto de itens por situação.</summary>
    public const string More = "more";

    /// <summary>
    /// Os tipos cujo <see cref="ReachBlindSpot.Where"/> é um arquivo do projeto (os outros dizem uma linguagem ou nada): só estes passam pelas regras de
    /// conhecimento antes de sair, porque o arquivo pode ser um que elas não deixam citar.
    /// </summary>
    public static readonly IReadOnlySet<string> PerFile = new HashSet<string>(StringComparer.Ordinal) { NotIndexed, NoExtractor, EdgesCut, DependentsCut, StaleMap };
}

/// <summary>O estado de leitura de um arquivo semente no índice (<c>knowledge.graph</c>).</summary>
public static class ReachSeedStates
{
    public const string Read = "read";
    public const string Unmapped = "unmapped";
    public const string NoExtractor = "noExtractor";
    public const string NotIndexed = "notIndexed";
    public const string NotRead = "notRead";
}

/// <summary>
/// O que perguntar ao <c>reach</c> além das sementes. Profundidade e tetos acima do máximo do contrato são trazidos para o máximo (o resultado diz a
/// profundidade usada); tipo ou piso fora do vocabulário é erro de quem chama e o pedido não sai.
/// </summary>
/// <param name="Depth">Quantos saltos para trás (dependentes dos dependentes), de 1 a <see cref="MaxDepth"/>.</param>
/// <param name="Kinds">As relações atravessadas (<see cref="MapKinds"/>); nulo ou vazio é todas.</param>
/// <param name="MinConfidence">A classe mínima de uma aresta atravessada: vazio (todas, menos <see cref="MapConfidence.Broken"/>), <see cref="MapConfidence.Extracted"/> ou <see cref="MapConfidence.Inferred"/>.</param>
/// <param name="MaxPerDepth">O teto de arquivos devolvidos por salto; o motor corta primeiro os de menor força, com vagas guardadas para testes.</param>
/// <param name="MaxTotal">O teto de arquivos devolvidos no total.</param>
/// <param name="Direction">Um de <see cref="RelationDirections"/>: <c>in</c> (quem depende das sementes, o padrão), <c>out</c> (de quem elas dependem) ou os dois.</param>
public sealed record ReachQuery(
    int Depth = ReachQuery.DefaultDepth, IReadOnlyList<string>? Kinds = null, string MinConfidence = "", int MaxPerDepth = ReachQuery.DefaultPerDepth,
    int MaxTotal = ReachQuery.DefaultTotal, string Direction = RelationDirections.In)
{
    // Os mesmos números do contrato (contracts.messages.REACH_*): a profundidade 3 é o padrão e a 6 o teto medido em tempo interativo.
    public const int DefaultDepth = 3;
    public const int MaxDepth = 6;
    public const int DefaultPerDepth = 100;
    public const int DefaultTotal = 300;
    public const int PerDepthCeiling = 1000;
    public const int TotalCeiling = 2000;
}

/// <param name="File">O arquivo do projeto.</param>
/// <param name="State">Um de <see cref="ReachSeedStates"/>.</param>
public sealed record ReachSeed(string File, string State);

/// <param name="File">O arquivo de quem depende, onde o extrator viu a relação.</param>
public sealed record ReachEvidence(string File, int StartLine, int EndLine);

/// <param name="File">Quem é alcançado.</param>
/// <param name="Distance">Quantos saltos separam o arquivo da semente (1 é dependente direto).</param>
/// <param name="Strength">Um de <see cref="ImpactStrength"/>.</param>
/// <param name="PathConfidence">A menor classe de confiança do caminho (<see cref="MapConfidence"/>, mais <c>resolved</c> e <c>approved</c>).</param>
/// <param name="Kind">Um de <see cref="MapKinds"/>: a relação do último salto (<c>tests</c> é um teste que alcança a semente).</param>
/// <param name="Path">Da semente até o arquivo, os arquivos do caminho.</param>
/// <param name="Evidence">Uma evidência por salto que a tem: o arquivo e as linhas em que o extrator viu a relação (nunca o trecho).</param>
/// <param name="Candidates">Só em <see cref="ImpactStrength.Possible"/>: os arquivos que a chave ambígua alcança; <paramref name="CandidatesTotal"/> é quantos são de verdade.</param>
public sealed record ReachAffected(
    string File, int Distance, string Strength, string PathConfidence, string Kind, IReadOnlyList<string> Path, IReadOnlyList<ReachEvidence> Evidence,
    IReadOnlyList<string> Candidates, int CandidatesTotal);

/// <param name="Depth">O salto a que o corte se refere.</param>
/// <param name="Omitted">Quantos arquivos o teto por salto deixou de mostrar nele.</param>
public sealed record ReachDepthCut(int Depth, int Omitted);

/// <param name="ByDepth">O que o teto por salto cortou, salto a salto.</param>
/// <param name="ByTotal">O que o teto total cortou.</param>
/// <param name="Omitted">A soma: arquivos que a travessia viu e não mostrou. Zero é "nada cortado".</param>
public sealed record ReachCut(IReadOnlyList<ReachDepthCut> ByDepth, int ByTotal, int Omitted);

/// <param name="Kind">Um de <see cref="BlindSpotKinds"/> (ou um tipo novo do motor, em texto).</param>
/// <param name="Detail">A frase que diz o que o mapa não enxerga.</param>
/// <param name="Where">O arquivo ou a linguagem a que se refere; nulo quando vale para a análise inteira.</param>
public sealed record ReachBlindSpot(string Kind, string Detail, string? Where);

/// <param name="Checked">A consulta conferiu o disco (veio com a pasta do projeto). Falso é "não conferido", não "nada mudou".</param>
/// <param name="Files">Os arquivos que mudaram depois da indexação.</param>
public sealed record ReachStale(bool Checked, IReadOnlyList<string> Files);

/// <summary>
/// Quem depende de uma semente, até a profundidade pedida, como o motor responde (documento 6, seção 5). <see cref="BlindSpots"/> e
/// <see cref="Limitations"/> nunca vêm vazios: uma resposta sem ponto cego pareceria uma garantia que o mapa não dá. Nenhum campo é probabilidade.
/// </summary>
/// <param name="GraphRevision">A revisão do grafo que respondeu; nula quando o motor não disse.</param>
/// <param name="Depth">A profundidade usada.</param>
/// <param name="Affected">Por salto, do mais firme para o mais fraco, como o motor devolve; os testes que a travessia alcançou são os de <see cref="MapKinds.Tests"/>.</param>
/// <param name="Dependencies">De quem as sementes dependem; nulo quando a pergunta foi só <c>in</c>.</param>
public sealed record ReachResult(
    int? GraphRevision, DateTimeOffset GeneratedAt, int Depth, IReadOnlyList<ReachSeed> Seeds, IReadOnlyList<ReachAffected> Affected, ReachCut Cut,
    IReadOnlyList<ReachBlindSpot> BlindSpots, ReachStale Stale, IReadOnlyList<string> Limitations,
    IReadOnlyList<ReachAffected>? Dependencies = null, ReachCut? DependenciesCut = null);
