using System.Text;

namespace Mariliz.Application.Scaffold;

// Um modelo de arquivo do esqueleto com trechos opcionais. Linhas "//#if nome", "//#elif nome", "//#else" e "//#end" (que podem se aninhar)
// escolhem o que entra; "!nome" nega e "a|b" aceita qualquer um. Os valores "__Chave__" são trocados depois da escolha.
internal static class ScaffoldTemplate
{
    public static string Render(string template, IReadOnlySet<string> flags, IReadOnlyDictionary<string, string> values)
    {
        var text = new StringBuilder();
        // (o trecho de fora está ativo, algum ramo já valeu, o ramo atual vale)
        var blocks = new Stack<(bool Outer, bool Taken, bool Active)>();
        var active = true;
        foreach (var line in template.Replace("\r\n", "\n").Split('\n'))
        {
            var directive = line.TrimStart();
            if (directive.StartsWith("//#if ", StringComparison.Ordinal))
            {
                var value = Holds(directive[6..], flags);
                blocks.Push((active, value, value));
                active &= value;
            }
            else if (directive.StartsWith("//#elif ", StringComparison.Ordinal))
            {
                var block = blocks.Pop();
                var value = !block.Taken && Holds(directive[8..], flags);
                blocks.Push((block.Outer, block.Taken || value, value));
                active = block.Outer && value;
            }
            else if (directive == "//#else")
            {
                var block = blocks.Pop();
                blocks.Push((block.Outer, true, !block.Taken));
                active = block.Outer && !block.Taken;
            }
            else if (directive == "//#end") active = blocks.Pop().Outer;
            else if (active) text.Append(line).Append('\n');
        }
        if (blocks.Count > 0) throw new InvalidOperationException("Modelo com //#if sem //#end.");
        foreach (var (key, value) in values) text.Replace($"__{key}__", value);
        return text.ToString().TrimEnd('\n') + "\n";
    }

    private static bool Holds(string condition, IReadOnlySet<string> flags) =>
        condition.Split('|', StringSplitOptions.TrimEntries).Any(name => name.StartsWith('!') ? !flags.Contains(name[1..]) : flags.Contains(name));
}
