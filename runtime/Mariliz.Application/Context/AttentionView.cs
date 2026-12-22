using System.Text.RegularExpressions;
using Mariliz.Application.Ports;
using Mariliz.Application.Workflows;

namespace Mariliz.Application.Context;

/// <summary>Os pontos cegos de atenção que o cliente conhece e a regra de dívida que não existe como sinal. O motor os declara (<c>knowledge/analysis/quality.py</c> e <c>survey.py</c>).</summary>
public static class AttentionBlindSpotKinds
{
    /// <summary>Dependência desatualizada ou vulnerável não é sinal desta versão: o motor o diz em toda resposta de atenção e a dívida o repete.</summary>
    public const string Dependencies = "quality_dependencies";

    public const string TestsConvention = "tests_convention";
    public const string ViolationsSource = "violations_source";
    public const string UnknownModule = "unknown_module";

    /// <summary>Do cliente, não do motor: a lista de dívida olhou só os primeiros arquivos da ordem de atenção, e há mais arquivos com sinal depois deles.</summary>
    public const string DebtWindow = "debt_window";
}

/// <summary>
/// Quais arquivos a resposta de atenção pode citar: os que passam, agora, pelas regras de conhecimento do projeto (fora do <c>.gitignore</c>, sem segredo,
/// existentes), como em <see cref="ImpactVisibility"/>. Lê cada caminho uma vez só por resposta.
/// </summary>
internal sealed class AttentionGate(IProjectFiles disk)
{
    private readonly Dictionary<string, KnowledgeSources.Exclusion> _decided = new(StringComparer.Ordinal);

    public bool Allows(string path)
    {
        Load([path]);
        return _decided[path] == KnowledgeSources.Exclusion.None;
    }

    /// <summary>
    /// Um texto pode citar o caminho se nenhuma regra de conhecimento o barra. Um caminho que só "não existe" (uma pasta, um módulo, um arquivo que saiu) não é segredo: não
    /// há o que vazar, e recusá-lo apagaria o nome de um módulo do texto de um sinal.
    /// </summary>
    public bool Mentionable(string path)
    {
        Load([path]);
        return _decided[path] is KnowledgeSources.Exclusion.None or KnowledgeSources.Exclusion.Empty or KnowledgeSources.Exclusion.OverLimit;
    }

    public void Load(IEnumerable<string> paths)
    {
        var missing = paths.Where(path => !_decided.ContainsKey(path)).Distinct(StringComparer.Ordinal).ToList();
        if (missing.Count == 0) return;
        foreach (var item in KnowledgeSources.EvaluatePaths(disk, missing)) _decided[item.Path] = item.Reason;
    }
}

/// <summary>
/// O que a resposta de atenção pode mostrar: os arquivos que passam pelas regras de conhecimento, com o texto dos sinais sem citar um que não passa. Função
/// sobre o resultado do motor: não pergunta nada a ninguém.
/// </summary>
internal static class AttentionView
{
    public const string Redacted = "[detalhe omitido: cita um arquivo que as regras de conhecimento do projeto não deixam mostrar]";

    // O texto dos sinais cita arquivos (o exemplo de um ciclo, o parceiro de uma mudança conjunta): um token com barra ou com extensão de arquivo.
    private static readonly Regex PathLike = new(@"[\w@+.\-]+(?:/[\w@+.\-]+)+|[\w\-]+\.[A-Za-z][A-Za-z0-9]{0,7}\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Os primeiros <paramref name="take"/> arquivos de <paramref name="entries"/> (na ordem) que passam pelas regras e que <paramref name="wanted"/> aceita, e quantos
    /// o filtro de regras tirou entre os que olhou (<paramref name="hidden"/>, se dado, recebe os nomes: um arquivo que várias listas barram conta uma vez). Lê os arquivos em lotes, para pedir poucos quando se quer poucos.
    /// </summary>
    public static (IReadOnlyList<AttentionEntry> Kept, int Withheld) Choose(
        AttentionGate gate, IEnumerable<AttentionEntry> entries, Func<AttentionEntry, bool> wanted, int take, ISet<string>? hidden = null)
    {
        var kept = new List<AttentionEntry>();
        var withheld = 0;
        foreach (var batch in entries.Where(wanted).Chunk(Math.Max(take, 10)))
        {
            gate.Load(batch.SelectMany(Cited));
            foreach (var entry in batch)
            {
                if (kept.Count >= take) return (kept, withheld);
                if (gate.Allows(entry.File)) kept.Add(Redact(gate, entry));
                else
                {
                    withheld++;
                    hidden?.Add(entry.File);
                }
            }
        }
        return (kept, withheld);
    }

    public static AttentionEntry Redact(AttentionGate gate, AttentionEntry entry) =>
        entry with { Signals = [.. entry.Signals.Select(signal => signal with { Value = Mentioned(signal.Value).All(gate.Mentionable) ? signal.Value : Redacted })] };

    public static IReadOnlyList<AttentionHub> Hubs(AttentionGate gate, AttentionHubs hubs)
    {
        gate.Load(hubs.Listed.Select(hub => hub.File));
        return [.. hubs.Listed.Where(hub => gate.Allows(hub.File))];
    }

    /// <summary>Os pontos cegos de um arquivo só saem se o arquivo passa pelas regras; os que valem para a análise inteira (ou dizem uma linguagem) saem sempre.</summary>
    public static IReadOnlyList<ReachBlindSpot> BlindSpots(AttentionGate gate, IEnumerable<ReachBlindSpot> spots)
    {
        var list = spots.ToList();
        gate.Load(list.Where(ImpactVisibility.IsAboutFile).Select(spot => spot.Where!));
        return [.. list.Where(spot => !ImpactVisibility.IsAboutFile(spot) || gate.Allows(spot.Where!))];
    }

    /// <summary>O arquivo da entrada e os que o texto dos sinais cita: o que precisa passar pelas regras antes de a entrada sair.</summary>
    private static IEnumerable<string> Cited(AttentionEntry entry) => entry.Signals.SelectMany(signal => Mentioned(signal.Value)).Append(entry.File);

    public static IEnumerable<string> Cited(string text) => Mentioned(text);

    private static IEnumerable<string> Mentioned(string text) => PathLike.Matches(text).Select(match => match.Value);
}
