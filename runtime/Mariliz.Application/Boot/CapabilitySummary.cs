namespace Mariliz.Application.Boot;

/// <param name="Headline">A frase que resume o resultado.</param>
/// <param name="Evidence">Linhas de apoio, só com contagens, estados e nomes de tecnologia lidos do JSON.</param>
public sealed record CapabilitySummary(string Headline, IReadOnlyList<string> Evidence, IReadOnlyList<JudgeVerdictLine>? Judges = null);

/// <summary>O parecer de um juiz da revisão: só o nome que o motor deu e o veredito, sem o motivo (que pode citar o projeto).</summary>
public sealed record JudgeVerdictLine(string Id, string Name, string Verdict);
