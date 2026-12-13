namespace Mariliz.Application.Quality.Assessment;

public static class RegressionContract
{
    public const string Version = "quality.regression.v1";
}

/// <summary>Por que uma tela ou um endpoint do mapa entrou na lista do que mudou.</summary>
public static class RegressionReasons
{
    /// <summary>A mudança caiu nas linhas que o item "possui": da linha onde ele é declarado até a do próximo item do mesmo arquivo.</summary>
    public const string Declaration = "declaration";
    /// <summary>O arquivo do componente que a rota carrega mudou.</summary>
    public const string Component = "component";
    /// <summary>O arquivo que declarava o item foi apagado: o item do mapa já não existe no código.</summary>
    public const string Removed = "removed";
    /// <summary>O arquivo que declara o item mudou fora das linhas de qualquer item (importações, cabeçalho, código comum) ou sem linha confiável.</summary>
    public const string File = "file";
    /// <summary>Uma moldura (layout) que envolve o item mudou.</summary>
    public const string Layout = "layout";

    public static bool IsDirect(string reason) => reason is Declaration or Component or Removed;
}

public static class RegressionStrengths
{
    /// <summary>A mudança é no próprio item: as linhas dele, o componente dele ou o arquivo apagado.</summary>
    public const string Direct = "direct";
    /// <summary>A mudança é no contexto do item: o mesmo arquivo de rotas ou a moldura em volta.</summary>
    public const string Related = "related";
}

public static class RegressionSources
{
    public const string WorkingTree = "working_tree";
    public const string Branch = "branch";
}

/// <summary>Uma tela ou um endpoint do mapa de código, com o arquivo e a linha de onde veio.</summary>
public sealed record SurfaceRef(string Kind, string? Path, string? Method, string File, int Line);

/// <param name="ChangedFile">O arquivo do diff que causou a entrada: o que declara o item, o do componente ou o da moldura.</param>
public sealed record ChangedSurface(SurfaceRef Item, string Reason, string ChangedFile);

/// <param name="Because">O que mudou e este cenário percorre, sem repetir (no máximo <see cref="RegressionSelector.MaxBecause"/>).</param>
public sealed record ScenarioSuggestion(string ScenarioId, string Title, string Strength, IReadOnlyList<ChangedSurface> Because);

/// <summary>Uma tela ou um endpoint que mudou no próprio item e que nenhum cenário do plano percorre.</summary>
public sealed record UncoveredSurface(SurfaceRef Item, string Reason);

/// <summary>Se o que o motor diz de um item do impacto foi lido ou deduzido. Inferência nunca se apresenta como certeza.</summary>
public static class ImpactNatures
{
    /// <summary>Lido do diff e do mapa: a mudança caiu no próprio item.</summary>
    public const string Fact = "fact";
    /// <summary>Deduzido por relação: o arquivo ou a moldura do item mudou, e o motor não sabe se isso o afeta.</summary>
    public const string Inference = "inference";
}

public static class ImpactConfidences
{
    public const string High = "high";
    public const string Medium = "medium";
    // Não existe "baixa": o motor ainda não deduz impacto por dependência (arquivo comum importado pela tela). Quando existir, entra aqui.
}

/// <summary>De onde o motor tirou o item. Nomeia a fonte; não é outro índice.</summary>
public static class ImpactSources
{
    public const string DiffLines = "git_diff_lines";
    public const string DiffFile = "git_diff_file";
    public const string RouteMap = "route_map";
}

/// <param name="Nature">fact ou inference.</param>
/// <param name="Confidence">high (a mudança é no próprio item) ou medium (no contexto dele).</param>
/// <param name="Sources">De onde veio.</param>
/// <param name="ScenarioIds">Os cenários do plano que percorrem o item; vazio é lacuna de cobertura.</param>
public sealed record ImpactItem(
    SurfaceRef Item, string Reason, string ChangedFile, string Nature, string Confidence, IReadOnlyList<string> Sources, IReadOnlyList<string> ScenarioIds);

/// <param name="Source">De onde veio o diff: as alterações locais ou a comparação com uma base.</param>
/// <param name="Base">A referência base, quando a fonte é uma comparação.</param>
/// <param name="PlanHash">A impressão do plano lido; nulo quando a avaliação não tem plano.</param>
/// <param name="Untouched">Os cenários do plano que nada do que mudou toca.</param>
public sealed record RegressionSuggestion(
    string Contract, string AssessmentId, DateTimeOffset At, string Source, string? Base, string? PlanHash, DateTimeOffset MapScannedAt, int ChangedFiles,
    IReadOnlyList<ChangedSurface> Changed, IReadOnlyList<ScenarioSuggestion> Rerun, IReadOnlyList<string> Untouched, IReadOnlyList<UncoveredSurface> Uncovered,
    IReadOnlyList<string> Limitations,
    IReadOnlyList<ImpactItem>? Impact = null, IReadOnlyList<SurfaceRef>? Unknown = null);
