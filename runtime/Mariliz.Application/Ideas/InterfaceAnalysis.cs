using System.Text.Json.Nodes;
using Mariliz.Application.Design;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Ideas;

/// <summary>
/// A análise do formato da interface dentro do fluxo Da ideia ao projeto. Roda sozinha sempre que o desenho de um projeto com interface web é gerado,
/// lido ou aprovado: a pessoa não pede. O resultado acompanha o artefato (campo derivado, só para a tela mostrar) e vai para
/// <c>.spock/arquitetura/interface.json</c> quando os documentos são gravados.
/// </summary>
internal static class InterfaceAnalysis
{
    /// <summary>Campo derivado que o motor põe na arquitetura e no backlog para a tela; nunca é lido de volta como decisão.</summary>
    public const string DerivedKey = "interfaceAnalysis";

    /// <summary>Campo derivado com as propostas de tema que a tela oferece; como o anterior, nunca volta como decisão.</summary>
    public const string ProposalsKey = "themeProposals";

    /// <summary>Campo derivado com o tema que a pessoa já tinha gravado no projeto, para a tela partir dele.</summary>
    public const string SavedThemeKey = "savedTheme";

    private static readonly string[] Derived = [DerivedKey, ProposalsKey, SavedThemeKey];

    /// <summary>Campo opcional da arquitetura: o que o modelo ou o agente decidiu de diferente da recomendação, com o motivo.</summary>
    public const string DeclaredKey = "interfaceLayout";

    public static InterfaceLayout? For(IdeaArtifacts artifacts, IProjectFiles? files)
    {
        if (artifacts.Architecture is not { } architecture || !InterfaceChecks.HasWebInterface(architecture, artifacts.Scope)) return null;
        var signals = InterfaceSignalReader.FromDesign(artifacts, files is null ? null : InterfaceSignalReader.FindContract(files), files is null ? null : InterfaceSignalReader.Existing(files));
        // O que a pessoa corrigiu no arquivo gravado vale mais que o que o modelo escreveu antes: uma nova revisão do desenho não desfaz a correção.
        var declared = files is not null && InterfaceLayout.Read(files)?.Declared is { } saved ? saved : DeclaredLayout.From(architecture[DeclaredKey] as JsonObject);
        return InterfaceLayoutAnalyzer.Analyze(signals, declared);
    }

    /// <summary>Põe a análise no artefato da etapa (arquitetura ou backlog) para a tela mostrar; devolve o mesmo objeto.</summary>
    public static JsonObject? Attach(JsonObject? artifact, string stage, IdeaArtifacts approved, IProjectFiles? files)
    {
        if (artifact is null || stage == IdeaStages.Specification) return artifact;
        var current = stage == IdeaStages.Architecture ? approved with { Architecture = artifact } : approved with { Backlog = artifact };
        if (For(current, files) is { } layout) artifact[DerivedKey] = layout.ToJson();
        if (stage == IdeaStages.Architecture) AttachTheme(artifact, files);
        return artifact;
    }

    public static void AttachTheme(JsonObject architecture, IProjectFiles? files)
    {
        if (InterfaceDecision.From(architecture["designSystem"] as JsonObject) is not { UsesKit: true }) return;
        architecture[ProposalsKey] = InterfaceThemes.ProposalsJson();
        if (SavedTheme(files) is { } saved) architecture[SavedThemeKey] = saved.ToJson();
    }

    /// <summary>Tira os campos derivados do que volta da tela: a análise é refeita pelo motor, nunca confiada.</summary>
    public static JsonObject? Strip(JsonObject? artifact)
    {
        if (artifact is null || Derived.All(key => artifact[key] is null)) return artifact;
        var clone = (JsonObject)artifact.DeepClone();
        foreach (var key in Derived) clone.Remove(key);
        return clone;
    }

    /// <summary>O tema é escolha da pessoa na tela: o que o modelo ou o agente escreveu é descartado antes de ser mostrado.</summary>
    public static void DiscardThemeChoice(JsonObject? architecture)
    {
        if (architecture?["designSystem"] is JsonObject designSystem) designSystem.Remove("theme");
    }

    /// <summary>O tema que vale: o que a pessoa escolheu agora ou, sem escolha nova, o que ela já tinha gravado no projeto.</summary>
    public static InterfaceTheme? EffectiveTheme(IdeaArtifacts artifacts, IProjectFiles? files) =>
        InterfaceDecision.From(artifacts.Architecture?["designSystem"] as JsonObject)?.Theme is { ChosenByPerson: true } chosen ? chosen : SavedTheme(files);

    private static InterfaceTheme? SavedTheme(IProjectFiles? files) =>
        files is not null && InterfaceDecision.Read(files)?.Theme is { ChosenByPerson: true } theme ? theme : null;
}
