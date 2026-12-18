using Mariliz.Core.Policy;

namespace Mariliz.Application.GitIgnore;

public static class GitIgnoreStates
{
    /// <summary>O .gitignore já cobre tudo o que o Spock quer proteger: nada a fazer.</summary>
    public const string Ok = "ok";
    /// <summary>O arquivo não existe: nasce com as regras das stacks do projeto.</summary>
    public const string Create = "create";
    /// <summary>O arquivo existe e falta cobrir algo: o Spock acrescenta só o que falta, num bloco delimitado.</summary>
    public const string Complement = "complement";
    /// <summary>O arquivo não aceita edição segura (marcas quebradas, UTF-16): o Spock não toca nele e diz o motivo.</summary>
    public const string Blocked = "blocked";
}

/// <param name="Text">O arquivo inteiro como ficará, sem BOM; igual ao de antes quando o estado é "ok".</param>
/// <param name="Added">As regras que passam a existir (sem as linhas de negação que as acompanham), na ordem do arquivo.</param>
/// <param name="Problem">Por que o arquivo não pode ser editado, quando o estado é "blocked".</param>
public sealed record GitIgnoreMerge(string State, string Text, bool Bom, IReadOnlyList<string> Added, string? Problem);

/// <summary>
/// Edita um .gitignore que é da pessoa: nunca sobrescreve, só acrescenta o que falta num bloco com início e fim marcados
/// (<see cref="Begin"/> e <see cref="End"/>, comentários que o git ignora). Rodar de novo com o mesmo projeto devolve o mesmo
/// arquivo. O resto do texto, a ordem, os comentários, o fim de linha e o BOM ficam como estavam.
/// </summary>
public static class GitIgnoreFile
{
    public const string Begin = "# spock:begin gitignore";
    public const string End = "# spock:end gitignore";
    private const string BeginNote = " (gerenciado pelo Spock Studio: ele reescreve só o que está entre estas duas marcas)";

    /// <param name="bytes">Os bytes do arquivo existente; nulo quando ele não existe.</param>
    public static GitIgnoreMerge Merge(byte[]? bytes, IReadOnlyList<GitIgnoreGroup> groups)
    {
        if (bytes is null) return Fresh(groups);
        if (bytes.Length >= 2 && (bytes[0] == 0xFF && bytes[1] == 0xFE || bytes[0] == 0xFE && bytes[1] == 0xFF))
            return Blocked("O .gitignore está em UTF-16, que o git não lê. Salve-o em UTF-8 e rode de novo; o Spock não mexe nele assim.");
        var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        var text = System.Text.Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        return MergeText(text, bom, groups);
    }

    private static GitIgnoreMerge Fresh(IReadOnlyList<GitIgnoreGroup> groups)
    {
        var block = Render(Missing(groups, []));
        return new GitIgnoreMerge(GitIgnoreStates.Create, string.Join('\n', block) + "\n", false, AddedOf(block, []), null);
    }

    private static GitIgnoreMerge Blocked(string problem) => new(GitIgnoreStates.Blocked, "", false, [], problem);

    private static GitIgnoreMerge MergeText(string text, bool bom, IReadOnlyList<GitIgnoreGroup> groups)
    {
        var newline = NewLine(text);
        var cr = newline == "\r\n" ? "\r" : "";
        var raw = text.Split('\n');
        var begins = raw.Select((line, index) => (line, index)).Where(item => item.line.TrimEnd().StartsWith(Begin, StringComparison.Ordinal)).Select(item => item.index).ToList();
        var ends = raw.Select((line, index) => (line, index)).Where(item => item.line.TrimEnd() == End).Select(item => item.index).ToList();
        if (begins.Count > 1 || ends.Count > 1 || begins.Count != ends.Count || begins.Count == 1 && ends[0] < begins[0])
            return Blocked("As marcas do bloco do Spock no .gitignore estão incompletas, repetidas ou fora de ordem. Conserte-as à mão (ou apague o bloco) e rode de novo; o Spock não mexe em arquivo que não entende.");

        var hasBlock = begins.Count == 1;
        var before = hasBlock ? raw.Take(begins[0]).ToList() : [.. raw];
        var after = hasBlock ? raw.Skip(ends[0] + 1).ToList() : [];
        var oldBlock = hasBlock ? raw.Skip(begins[0] + 1).Take(ends[0] - begins[0] - 1).Select(line => line.TrimEnd('\r').TrimEnd()).ToList() : [];

        // O que a pessoa já tem fora do bloco do Spock decide o que falta.
        var outside = before.Concat(after).Select(line => line.TrimEnd('\r')).ToList();
        var block = Render(Missing(groups, outside));
        var oldRules = oldBlock.Where(IsRule).ToHashSet(StringComparer.Ordinal);
        var added = AddedOf(block, oldRules);

        List<string> result;
        if (block.Count == 0)
        {
            // Nada falta: o bloco antigo, se havia, some com a linha em branco que o separava.
            if (hasBlock && before.Count > 0 && before[^1].TrimEnd('\r').Length == 0) before.RemoveAt(before.Count - 1);
            result = [.. before, .. after];
        }
        else
        {
            var rendered = block.Select(line => line + cr).ToList();
            if (hasBlock) result = [.. before, .. rendered, .. after];
            else
            {
                // Termina com uma linha em branco e o bloco depois dela. O texto sem quebra no fim ganha a que faltava.
                var tail = before;
                if (tail.Count > 0 && tail[^1].Length == 0) tail.RemoveAt(tail.Count - 1);
                if (tail.Count > 0) tail.Add(cr);
                result = [.. tail, .. rendered, ""];
            }
        }

        var merged = string.Join('\n', result);
        if (merged.Length > 0 && !merged.EndsWith('\n')) merged += newline;
        var same = merged == text;
        return new GitIgnoreMerge(same ? GitIgnoreStates.Ok : GitIgnoreStates.Complement, same ? text : merged, bom, same ? [] : added, null);
    }

    // As linhas do bloco: marcas, um título por grupo, as regras que faltam e as negações que as acompanham.
    private static List<string> Render(IReadOnlyList<(GitIgnoreGroup Group, List<GitIgnoreRule> Rules)> missing)
    {
        if (missing.Count == 0) return [];
        var lines = new List<string> { Begin + BeginNote };
        foreach (var (group, rules) in missing)
        {
            lines.Add($"# {group.Label}");
            foreach (var rule in rules)
            {
                lines.Add(rule.Line);
                if (rule.Reinclude is not null) lines.AddRange(rule.Reinclude);
            }
        }
        lines.Add(End);
        return lines;
    }

    private static List<string> AddedOf(List<string> block, HashSet<string> already) =>
        [.. block.Where(IsRule).Where(line => !line.StartsWith('!') && !already.Contains(line))];

    private static bool IsRule(string line) => line.Length > 0 && !line.StartsWith('#');

    // As regras de cada grupo que o arquivo da pessoa ainda não cobre, sem repetir a que um grupo anterior já pôs.
    private static List<(GitIgnoreGroup, List<GitIgnoreRule>)> Missing(IReadOnlyList<GitIgnoreGroup> groups, IReadOnlyList<string> outside)
    {
        var existing = Coverage.Read(outside);
        var emitted = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<(GitIgnoreGroup, List<GitIgnoreRule>)>();
        foreach (var group in groups)
        {
            var rules = new List<GitIgnoreRule>();
            foreach (var rule in group.Rules)
            {
                var key = Coverage.Key(rule.Line);
                if (!emitted.Add(key) || existing.Covers(rule)) continue;
                rules.Add(rule);
            }
            if (rules.Count > 0) result.Add((group, rules));
        }
        return result;
    }

    private static string NewLine(string text)
    {
        var crlf = 0;
        var lf = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            if (i > 0 && text[i - 1] == '\r') crlf++;
            else lf++;
        }
        return crlf > lf ? "\r\n" : "\n";
    }

    /// <summary>O que um .gitignore já cobre: a mesma regra escrita igual, ou um caminho de amostra que as regras dele casam.</summary>
    internal sealed class Coverage
    {
        private readonly HashSet<string> _keys;
        private readonly HashSet<string> _negated;
        private readonly IgnorePatterns _patterns;

        private Coverage(HashSet<string> keys, HashSet<string> negated, IgnorePatterns patterns)
        {
            _keys = keys;
            _negated = negated;
            _patterns = patterns;
        }

        public static Coverage Read(IReadOnlyList<string> lines)
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var negated = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith('#')) continue;
                if (line.StartsWith('!')) negated.Add(Key(line[1..]));
                else keys.Add(Key(line));
            }
            return new Coverage(keys, negated, IgnorePatterns.Parse(lines));
        }

        // A pessoa que reincluiu o arquivo de propósito (!bin/) não quer a regra de volta.
        public bool Covers(GitIgnoreRule rule)
        {
            var key = Key(rule.Line);
            if (_negated.Contains(key) || _keys.Contains(key)) return true;
            var samples = Samples(rule.Line).ToList();
            return samples.Count > 0 && samples.All(_patterns.Matches);
        }

        // "bin/" e "bin" são a mesma pasta para este fim; a barra na frente ou no meio prende a regra a um lugar e a muda.
        internal static string Key(string line)
        {
            var key = line.Trim();
            while (key.StartsWith("**/", StringComparison.Ordinal)) key = key[3..];
            return key.TrimEnd('/');
        }

        // Um caminho na raiz e um fundo na árvore: uma regra presa à raiz não cobre "backend/bin".
        private static IEnumerable<string> Samples(string line)
        {
            var name = Key(line).Replace("*", "x").Replace("?", "x").Replace("[cod]", "c");
            if (name.StartsWith('/') || name.Contains('/')) yield break;
            var leaf = line.EndsWith('/') ? name + "/x" : name;
            yield return leaf;
            yield return "a/b/" + leaf;
        }
    }
}
