namespace Mariliz.Application.Context;

/// <summary>As faixas de atenção, como o motor as nomeia (<c>knowledge/analysis/attention.py</c>), escritas dos dois lados e conferidas por teste. Faixa nomeada, nunca nota.</summary>
public static class AttentionBands
{
    public const string Low = "baixa";
    public const string Medium = "média";
    public const string High = "alta atenção";

    /// <summary>Da mais baixa para a mais alta.</summary>
    public static readonly IReadOnlyList<string> All = [Low, Medium, High];
}

/// <summary>
/// Os sinais que o motor mede por arquivo (<c>knowledge.analysis.attention.SIGNALS</c>), com a classe de confiança do que sustenta cada um do lado de quem
/// lê. Um nome que o motor passar a dizer e que não está aqui recusa a resposta: sinal que o cliente não conhece não pode entrar numa faixa calado.
/// </summary>
public static class AttentionSignals
{
    public const string Centrality = "centrality";
    public const string Cycle = "cycle";
    public const string Churn = "churn";
    public const string Cochange = "cochange";
    public const string Violation = "violation";
    public const string Untested = "untested";
    public const string Size = "size";
    public const string Complexity = "complexity";

    public static readonly IReadOnlyList<string> All = [Centrality, Cycle, Churn, Cochange, Violation, Untested, Size, Complexity];

    /// <summary>Aparecem na lista e na ordem dentro da faixa, mas não mudam a faixa (regra do motor): são informação.</summary>
    public static readonly IReadOnlyList<string> Informative = [Size, Complexity];

    /// <summary>
    /// A classe de confiança do que sustenta o sinal. Ciclo, centralidade e falta de teste vêm de relações estruturais que o índice pode ter inferido
    /// (<c>uses</c>, convenção de nome do teste); mudança conjunta é estatística; tamanho e complexidade são contagem aproximada por texto. Só churn
    /// (commits indexados) e violação (análise de arquitetura registrada) são fatos lidos como estão.
    /// </summary>
    public static string Confidence(string signal) => signal is Churn or Violation ? MapConfidence.Extracted : MapConfidence.Inferred;
}

/// <summary>
/// O que a lista de atenção traz: de um <see cref="Module"/> (vazio: o projeto), os <see cref="Top"/> primeiros e, com <see cref="Signal"/>, só quem tem o sinal.
/// A centralidade e os ciclos são sempre os do projeto inteiro; o escopo só escolhe o que a resposta mostra.
/// </summary>
public sealed record AttentionQuery(string Module = "", int Top = AttentionQuery.DefaultTop, string Signal = "")
{
    // Os mesmos números do contrato do motor (contracts.messages.ATTENTION_*).
    public const int DefaultTop = 30;
    public const int TopCeiling = 200;
    public const int MaxModule = 200;
}

/// <param name="Value">O fato visto neste arquivo, em texto legível.</param>
/// <param name="Rule">A regra que torna o fato um sinal.</param>
public sealed record AttentionSignal(string Name, string Value, string Rule);

/// <param name="Band">Um de <see cref="AttentionBands"/>.</param>
/// <param name="RuleText">A regra da faixa e os sinais do arquivo, numa frase.</param>
public sealed record AttentionEntry(string File, string Module, string Band, IReadOnlyList<AttentionSignal> Signals, string RuleText);

/// <param name="Kind"><c>project</c>, <c>module</c> ou <c>files</c>.</param>
public sealed record AttentionScope(string Kind, string? Module, IReadOnlyList<string> Files);

/// <param name="Total">Quantos arquivos o recorte pedido tem, antes do <c>top</c>.</param>
/// <param name="Omitted">Quantos desses a lista não traz.</param>
/// <param name="FilesNotLoaded">Arquivos de código que o teto de leitura da análise deixou de fora do cálculo.</param>
public sealed record AttentionCut(int Total, int Omitted, int FilesNotLoaded);

public sealed record AttentionHub(string File, int Dependents);

/// <param name="Threshold">Acima deste número de dependentes diretos o arquivo é hub.</param>
public sealed record AttentionHubs(int Threshold, int Total, int Omitted, IReadOnlyList<AttentionHub> Listed);

/// <param name="Files">Os grupos de arquivos que dependem uns dos outros em ciclo.</param>
/// <param name="Modules">Os grupos de módulos.</param>
public sealed record AttentionCycles(BoundaryCycles Files, BoundaryCycles Modules);

public sealed record AttentionHistory(string Since, string Until, int Commits, int WindowDays);

/// <summary>Com o que a análise mediu: tamanho do grafo, o que o PageRank e o betweenness fizeram e a janela do histórico (nula sem commits).</summary>
public sealed record AttentionMeasured(int Files, int Relations, int PageRankIterations, bool PageRankConverged, int BetweennessPivots, AttentionHistory? History);

public sealed record AttentionBandRule(string Band, string Rule);

public sealed record AttentionSignalRule(string Name, string Rule);

/// <summary>As regras que produziram o resultado, ditas em toda resposta: as faixas, cada sinal e o que os sinais informativos não fazem.</summary>
public sealed record AttentionRules(
    IReadOnlyList<AttentionBandRule> Bands, IReadOnlyList<AttentionSignalRule> Signals, IReadOnlyList<string> InformativeSignals, string InformativeRule);

/// <summary>
/// A lista de atenção como o motor responde (documento 6, seção 5.1). <see cref="BlindSpots"/> e <see cref="Limitations"/> nunca vêm vazios. Nenhum campo é
/// probabilidade nem nota: a faixa é nomeada e cada arquivo traz o texto da regra.
/// </summary>
/// <param name="Signal">O filtro de sinal que o pedido levou; nulo sem filtro.</param>
/// <param name="Entries">Na ordem da atenção: faixa mais alta, mais sinais, mais sinais de estado, mais dependentes, caminho.</param>
public sealed record AttentionMap(
    int? GraphRevision, DateTimeOffset GeneratedAt, AttentionScope Scope, string? Signal, IReadOnlyList<AttentionEntry> Entries, AttentionCut Cut,
    AttentionHubs Hubs, AttentionCycles Cycles, AttentionMeasured? Measured, AttentionRules Rules, IReadOnlyList<ReachBlindSpot> BlindSpots,
    IReadOnlyList<string> Limitations);
