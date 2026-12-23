using System.Globalization;
using System.Text;
using Mariliz.Application.Context;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Application.Registry;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Mcp;

/// <param name="Type"><c>file</c> ou <c>folder</c> (a pasta não tem hash).</param>
/// <param name="State">Um de <see cref="KnowledgeFreshness"/>, só desta âncora.</param>
internal sealed record LedgerAnchor(string Path, string Type, string State);

/// <summary>Um conhecimento do Registro com o que o disco de agora diz das âncoras dele.</summary>
/// <param name="Anchors">Só as âncoras que as regras de conhecimento do projeto deixam citar.</param>
/// <param name="Barred">Quantas âncoras ficaram de fora por essas regras.</param>
internal sealed record LedgerEntry(KnowledgeEntry Entry, string Freshness, IReadOnlyList<LedgerAnchor> Anchors, int Barred)
{
    /// <summary>Uma pessoa aprovou este texto em algum momento: é o que separa o que pode sair do que nunca foi visto por ninguém.</summary>
    public bool OnceApproved => Entry.Classification == ContextClassifications.Approved;
}

/// <summary>O que casou do pedido: os termos e em que campo.</summary>
internal sealed record LedgerMatch(IReadOnlyList<string> Terms, IReadOnlyList<string> Fields, int TitleHits);

/// <param name="Available">Falso quando esta montagem do motor não tem o Registro.</param>
/// <param name="Unreadable">Registros com segredo no texto (arquivo editado à mão): nunca saem.</param>
/// <param name="Dependents">Por arquivo ancorado, quem depende dele; nulo quando o mapa não respondeu.</param>
internal sealed record KnowledgeLedger(
    bool Available, IReadOnlyList<LedgerEntry> Entries, int Unreadable, IReadOnlyList<ManagementDecision> Decisions,
    IReadOnlyDictionary<string, MapDependents>? Dependents, int? GraphRevision, int AnchorsNotAsked)
{
    public const string File = "file";
    public const string Folder = "folder";

    public static KnowledgeLedger Read(IKnowledgeStore? registry, IReadOnlyList<ManagementDecision> decisions, string projectId, IProjectFiles disk, AttentionGate gate)
    {
        var entries = new List<LedgerEntry>();
        var unreadable = 0;
        // Vários registros ancoram o mesmo arquivo: cada um é lido e conferido uma vez por resposta.
        var seen = new Dictionary<(string Path, string? Hash), string>();
        string StateOf(KnowledgeAnchor anchor)
        {
            if (!seen.TryGetValue((anchor.Path, anchor.Hash), out var state)) seen[(anchor.Path, anchor.Hash)] = state = KnowledgeRegistryService.AnchorStateOf(disk, anchor);
            return state;
        }

        var stored = registry?.List(projectId) ?? [];
        // Um lote só: as regras do projeto (o .gitignore e a varredura de segredo) custam por pergunta, não por caminho.
        gate.Load(stored.SelectMany(entry => entry.Anchors.Select(anchor => anchor.Path)));
        foreach (var entry in stored)
        {
            // O registro já recusa segredo; conferir de novo garante que um arquivo editado à mão não vaze.
            if (SecretScanner.ContainsSecret(entry.Title) || SecretScanner.ContainsSecret(entry.Text) || SecretScanner.ContainsSecret(entry.DecisionNote ?? ""))
            {
                unreadable++;
                continue;
            }

            var anchors = entry.Anchors.Select(anchor => new LedgerAnchor(anchor.Path, anchor.Hash is null ? Folder : File, StateOf(anchor))).ToList();
            var visible = anchors.Where(anchor => gate.Mentionable(anchor.Path)).ToList();
            entries.Add(new LedgerEntry(entry, KnowledgeRegistryService.FreshnessOf(anchors.Select(anchor => anchor.State)), visible, anchors.Count - visible.Count));
        }

        return new KnowledgeLedger(registry is not null, entries, unreadable, decisions, null, null, 0);
    }

    /// <summary>Os arquivos ancorados que o mapa pode ser perguntado: existem, passam pelas regras do projeto e cabem numa pergunta.</summary>
    public static (IReadOnlyList<string> Files, int Dropped) Seeds(IEnumerable<LedgerEntry> shown, AttentionGate gate)
    {
        var files = shown.SelectMany(entry => entry.Anchors)
            .Where(anchor => anchor.Type == File && anchor.State != KnowledgeFreshness.AnchorMissing && ReachRequest.IsSeed(anchor.Path) && gate.Allows(anchor.Path))
            .Select(anchor => anchor.Path).Distinct(StringComparer.Ordinal).ToList();
        return ([.. files.Take(ProjectStructureMap.MaxPaths)], Math.Max(0, files.Count - ProjectStructureMap.MaxPaths));
    }
}

/// <summary>
/// A busca do Registro: palavras do pedido contra o título, o texto e as âncoras, sem modelo e sem índice. Casa palavra com palavra (com o
/// começo igual, para o plural e a conjugação) e não entende sinônimo nem tradução; quem lê a resposta é avisado disso num ponto cego.
/// </summary>
internal static class KnowledgeTerms
{
    public const string InId = "id";
    public const string InTitle = "title";
    public const string InText = "text";
    public const string InAnchor = "anchor";
    private const int MinTerm = 3;
    public const int MaxTerms = 12;

    // Palavras que estão em quase todo pedido e em quase toda regra: casá-las traria o Registro inteiro.
    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "que", "para", "com", "uma", "por", "dos", "das", "nos", "nas", "como", "qual", "quais", "sobre", "quando", "onde", "tem", "ter", "ser", "sao", "the", "and", "for",
        "with", "what", "which", "how", "regra", "regras", "rule", "rules", "negocio", "projeto", "codigo"
    };

    public static IReadOnlyList<string> Of(string? text) => [.. Tokens(text ?? "").Where(token => !Common.Contains(token)).Distinct(StringComparer.Ordinal).Take(MaxTerms)];

    public static LedgerMatch? Match(IReadOnlyList<string> terms, string wanted, string id, string title, string text, IEnumerable<string> anchors)
    {
        if (string.Equals(wanted.Trim(), id, StringComparison.OrdinalIgnoreCase)) return new LedgerMatch([id], [InId], 0);
        if (terms.Count == 0) return null;
        var inTitle = Tokens(title).ToList();
        var inText = Tokens(text).ToList();
        var inAnchor = anchors.SelectMany(Tokens).ToList();
        var matched = new List<string>();
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var titleHits = 0;
        foreach (var term in terms)
        {
            var hitTitle = inTitle.Any(token => Same(term, token));
            var hitText = inText.Any(token => Same(term, token));
            var hitAnchor = inAnchor.Any(token => Same(term, token));
            if (!hitTitle && !hitText && !hitAnchor) continue;
            matched.Add(term);
            if (hitTitle)
            {
                fields.Add(InTitle);
                titleHits++;
            }
            if (hitText) fields.Add(InText);
            if (hitAnchor) fields.Add(InAnchor);
        }

        return matched.Count == 0 ? null : new LedgerMatch(matched, [.. new[] { InTitle, InText, InAnchor }.Where(fields.Contains)], titleHits);
    }

    // Iguais, ou com o começo igual até duas letras do fim da menor (frete e fretes, calculo e calcular). Palavra de três letras só casa inteira.
    private static bool Same(string left, string right)
    {
        if (left == right) return true;
        var shorter = Math.Min(left.Length, right.Length);
        var common = 0;
        while (common < shorter && left[common] == right[common]) common++;
        return common >= Math.Max(4, shorter - 2);
    }

    private static IEnumerable<string> Tokens(string text)
    {
        var folded = new StringBuilder(text.Length);
        foreach (var letter in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.NonSpacingMark) continue;
            folded.Append(char.IsLetterOrDigit(letter) ? char.ToLowerInvariant(letter) : ' ');
        }

        return folded.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(token => token.Length >= MinTerm);
    }
}
