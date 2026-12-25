namespace Mariliz.Application.Design;

/// <summary>
/// Reconhece o recurso que o desenho citou pelo nome. O contrato dá nomes de caminho (<c>orders</c>, <c>not-imported</c>) e o desenho costuma escrever
/// o nome da tela em outras palavras ("Pedido com atenção"), então a comparação não é só do texto inteiro: ignora acento, caixa e plural, e aceita
/// palavras em comum com o nome, a área e os trechos de caminho do recurso, inclusive as mais comuns entre português e inglês.
/// </summary>
internal static class ResourceNames
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        "de", "do", "da", "dos", "das", "e", "o", "a", "os", "as", "com", "sem", "para", "por", "em", "no", "na", "nos", "nas", "ao", "um", "uma",
        "item", "itens", "lista", "tela", "area", "of", "the", "and", "with", "by", "to", "in", "id", "api", "all", "lote"
    };

    // Palavras do dia a dia de um painel, de um idioma para o outro (depois de tirar acento e plural). Só o que um contrato e um desenho costumam dizer.
    private static readonly Dictionary<string, string> Glossary = new(StringComparer.Ordinal)
    {
        ["pedido"] = "order", ["catalogo"] = "catalog", ["produto"] = "product", ["vinculo"] = "link", ["vincular"] = "link", ["vinculado"] = "link", ["vinculacao"] = "link",
        ["unlinked"] = "link", ["locatario"] = "tenant", ["inquilino"] = "tenant", ["prazo"] = "deadline", ["agenda"] = "schedule", ["agendamento"] = "schedule",
        ["fila"] = "queue", ["cliente"] = "customer", ["usuario"] = "user", ["fatura"] = "invoice", ["estoque"] = "stock", ["inventory"] = "stock",
        ["pagamento"] = "payment", ["entrega"] = "delivery", ["marca"] = "brand", ["categoria"] = "category", ["evento"] = "event", ["configuracao"] = "setting",
        ["ajuste"] = "setting", ["preferencia"] = "setting", ["relatorio"] = "report", ["empresa"] = "company", ["dado"] = "data", ["referencia"] = "reference",
        ["sincronizacao"] = "sync", ["sincronizar"] = "sync", ["conferencia"] = "reconciliation", ["reconciliacao"] = "reconciliation", ["checklist"] = "checklist",
        ["ativar"] = "enable", ["ativacao"] = "enable", ["desativar"] = "disable", ["recusa"] = "refusal", ["bloqueado"] = "blocked", ["importado"] = "imported",
        ["atencao"] = "attention", ["variacao"] = "variation", ["tipo"] = "type", ["valor"] = "value"
    };

    // Do glossário, o que não serve de nome de tela: verbos, particípios e palavras que já são inglesas.
    private static readonly HashSet<string> NotNames = new(StringComparer.Ordinal)
    {
        "vincular", "vinculado", "unlinked", "inventory", "sincronizar", "ativar", "desativar", "bloqueado", "importado"
    };

    /// <summary>Os substantivos em português (no singular, sem acento) que o glossário liga a um nome em inglês.</summary>
    public static IReadOnlyList<string> PortugueseNouns(string english)
    {
        var word = Singular(english);
        return [.. Glossary.Where(entry => entry.Value == word && entry.Key != word && !NotNames.Contains(entry.Key)).Select(entry => entry.Key)];
    }

    public static bool IsPortugueseWord(string singular) => Glossary.ContainsKey(singular) && !NotNames.Contains(singular);

    /// <summary>A palavra é o lado inglês de uma entrada do glossário, e não também o português.</summary>
    public static bool IsEnglishWord(string singular) => Glossary.ContainsValue(singular) && !Glossary.ContainsKey(singular);

    /// <summary>O índice do nome igual (sem acento, caixa e plural), ou -1: para o que não pode ser adivinhado.</summary>
    public static int Exact(string name, IReadOnlyList<string> names)
    {
        var key = Key(name);
        for (var index = 0; key.Length > 0 && index < names.Count; index++)
            if (Key(names[index]) == key) return index;
        return -1;
    }

    /// <summary>As palavras que contam de um nome: sem acento, caixa nem plural, sem as de ligação, e levadas ao idioma do glossário.</summary>
    public static IReadOnlyList<string> Words(string? text)
    {
        var words = new List<string>();
        foreach (var raw in Slugs.Of(text ?? "").Split('-', StringSplitOptions.RemoveEmptyEntries))
        {
            var word = Singular(raw);
            if (word.Length < 2 || Stopwords.Contains(word)) continue;
            word = Glossary.TryGetValue(word, out var mapped) ? mapped : word;
            if (!words.Contains(word)) words.Add(word);
        }
        return words;
    }

    /// <summary>
    /// O índice do recurso que o nome cita, ou -1 quando nenhum bate. Ordem: o mesmo nome (sem acento e plural), um contido no outro e, por último,
    /// o que tem mais palavras em comum com o nome, a área e os trechos de caminho (empate fica com o primeiro).
    /// </summary>
    public static int Match(string name, IReadOnlyList<ResourceSignal> resources)
    {
        var key = Key(name);
        if (key.Length == 0) return -1;
        var exact = Find(resources, resource => Key(resource.Name) == key);
        if (exact >= 0) return exact;
        var contained = Find(resources, resource => Key(resource.Name) is { Length: >= 3 } other && (key.Contains(other, StringComparison.Ordinal) || other.Contains(key, StringComparison.Ordinal)));
        if (contained >= 0) return contained;

        var wanted = Words(name);
        if (wanted.Count == 0) return -1;
        var best = -1;
        var bestScore = 0;
        for (var index = 0; index < resources.Count; index++)
        {
            var own = Words(resources[index].Name);
            var around = own.Concat(Words(resources[index].Area)).Concat(resources[index].Aliases?.SelectMany(alias => Words(alias)) ?? []).ToList();
            var shared = wanted.Count(word => around.Any(other => SameWord(word, other)));
            if (shared == 0) continue;
            var score = shared * 10 + wanted.Count(word => own.Any(other => SameWord(word, other)));
            if (score > bestScore) (best, bestScore) = (index, score);
        }
        return best;
    }

    private static int Find(IReadOnlyList<ResourceSignal> resources, Func<ResourceSignal, bool> predicate)
    {
        for (var index = 0; index < resources.Count; index++)
            if (predicate(resources[index])) return index;
        return -1;
    }

    private static string Key(string text) => string.Join('-', Slugs.Of(text).Split('-', StringSplitOptions.RemoveEmptyEntries).Select(Singular));

    // "oes" vira "ao" (pedidos de "relacoes"), "ais" vira "al", "ies" vira "y" (categories) e o "s" final cai; palavras curtas ficam como estão.
    internal static string Singular(string word)
    {
        if (word.Length <= 3) return word;
        if (word.EndsWith("oes", StringComparison.Ordinal)) return word[..^3] + "ao";
        if (word.EndsWith("ais", StringComparison.Ordinal)) return word[..^3] + "al";
        if (word.EndsWith("ies", StringComparison.Ordinal)) return word[..^3] + "y";
        return word.EndsWith('s') && !word.EndsWith("ss", StringComparison.Ordinal) ? word[..^1] : word;
    }

    // Seis letras iniciais em comum bastam para "reconciliacao" e "reconciliation"; palavras menores só valem iguais.
    private static bool SameWord(string left, string right)
    {
        if (left == right) return true;
        var shortest = Math.Min(left.Length, right.Length);
        if (shortest < 6) return false;
        var common = 0;
        while (common < shortest && left[common] == right[common]) common++;
        return common >= 6;
    }
}
