namespace Mariliz.Application.Management.Impact;

/// <summary>O que mudou, por arquivos e módulos do projeto, e um texto curto que só o modelo lê. Caminhos relativos à raiz do projeto.</summary>
public sealed record ChangeToAnalyze(IReadOnlyList<string> Files, IReadOnlyList<string> Modules, string Text);

public sealed record ImpactScope(int Files, int Modules, int Seeds, int FromModules, IReadOnlyList<string> UnknownModules);

// Força e faixa são vocabulário fechado do motor, sem número: a regra de cada nome vem junto, no texto do motor.
public sealed record ImpactDependent(string File, string Kind, int Distance, string Strength, string PathConfidence, string Via);

public sealed record ImpactSignal(string Name, string Value);

public sealed record ImpactAttention(string File, string Role, string Module, string Band, IReadOnlyList<ImpactSignal> Signals);

public sealed record ImpactRule(string Name, string Rule);

public sealed record ImpactTest(string File, string Reason, string Strength);

public sealed record ImpactCrossing(string DependentModule, string ChangedModule, int Relations);

public sealed record ImpactBlindSpot(string Kind, string Detail, string? Where);

public sealed record ImpactLookFirst(string File, string Reason);

// Sem modelo (Source "none") não há texto: a lista de limitações diz por quê.
public sealed record ImpactNarrative(string Source, string? Summary, IReadOnlyList<ImpactLookFirst> LookFirst, IReadOnlyList<ImpactLookFirst> TestsFirst);

public sealed record ImpactLimitation(string Code, string Message);

public sealed record ChangeImpact(
    string ImpactId,
    string Status,
    ImpactScope Scope,
    int Depth,
    IReadOnlyList<ImpactDependent> Dependents,
    int DependentsTotal,
    IReadOnlyList<ImpactAttention> Attention,
    IReadOnlyList<ImpactRule> BandRules,
    IReadOnlyList<ImpactTest> Tests,
    IReadOnlyList<ImpactCrossing> Crossings,
    IReadOnlyList<ImpactBlindSpot> BlindSpots,
    ImpactNarrative Narrative,
    IReadOnlyList<ImpactLimitation> Limitations);
