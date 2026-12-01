using YamlDotNet.Core;

namespace Mariliz.Application.Harness;

// Edita linha a linha, sem reescrever o arquivo: comentários, ordem e o restante ficam como a pessoa deixou. Formato não reconhecido, ou resultado que não lê exatamente como o esperado, não edita e devolve null.
public static class DeclarationEditor
{
    public static string? WithExcluded(string text, IReadOnlyList<string> exclude)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var edited = Edit(lines, exclude);
        if (edited is null) return null;

        var result = string.Join("\n", edited);
        return ReadsAsExpected(text, result, exclude) ? result : null;
    }

    // F1: só acrescenta "id:" no bloco project; um id que já esteja lá (mesmo vazio) não é trocado.
    public static string? WithProjectId(string text, string id)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var project = lines.FindIndex(line => IsKey(line, "project", indent: 0));
        if (project < 0)
        {
            var at = lines.FindIndex(line => !IsBlankOrComment(line));
            lines.InsertRange(at < 0 ? lines.Count : at, ["project:", $"  id: {id}"]);
        }
        else
        {
            if (Value(lines[project]).Length > 0) return null; // project: {} ou na mesma linha: formato não reconhecido.
            var end = project + 1;
            while (end < lines.Count && (IsBlankOrComment(lines[end]) || Indent(lines[end]) > 0)) end++;
            var children = Enumerable.Range(project + 1, end - project - 1).Where(i => !IsBlankOrComment(lines[i])).ToList();
            if (children.Any(i => lines[i].TrimStart().StartsWith("id:", StringComparison.Ordinal))) return null;
            var indent = children.Count > 0 ? new string(' ', Indent(lines[children[0]])) : "  ";
            lines.Insert(project + 1, $"{indent}id: {id}");
        }

        var result = string.Join("\n", lines);
        return ReadsWithId(text, result, id) ? result : null;
    }

    // C3: o principal fica em aiEnvironment e, com mais de uma IDE, a lista inteira em aiEnvironments, logo abaixo.
    public static string? WithEnvironments(string text, IReadOnlyList<string> environments)
    {
        if (environments.Count == 0) return null;
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();

        // primaryEnvironment e environments são cópias calculadas que versões anteriores gravavam; com a lista nova
        // ficariam desatualizadas, então saem junto.
        if (!RemoveKey(lines, "primaryEnvironment", out _) || !RemoveKey(lines, "environments", out _)) return null;
        if (!RemoveKey(lines, "aiEnvironments", out var at)) return null;

        var primary = lines.FindIndex(line => IsKey(line, "aiEnvironment", indent: 0));
        var block = environments.Count > 1
            ? new List<string> { "aiEnvironments:" }.Concat(environments.Select(e => $"  - {e}")).ToList()
            : [];
        if (primary >= 0)
        {
            var value = lines[primary][(lines[primary].IndexOf(':') + 1)..];
            var comment = value.IndexOf(" #", StringComparison.Ordinal);
            lines[primary] = $"aiEnvironment: {environments[0]}" + (comment >= 0 ? value[comment..] : "");
            lines.InsertRange(primary + 1, block);
        }
        else
        {
            if (at < 0) at = lines.FindIndex(line => IsKey(line, "components", indent: 0));
            if (at < 0) at = lines.Count > 0 && lines[^1].Length == 0 ? lines.Count - 1 : lines.Count;
            lines.InsertRange(at, [$"aiEnvironment: {environments[0]}", .. block]);
        }

        var result = string.Join("\n", lines);
        return ReadsWithEnvironments(text, result, environments) ? result : null;
    }

    // A seção databases inteira: sem credencial nem endereço, só o que a equipe versiona. Vazia, a seção sai. Nulo num formato que a
    // aplicação não edita com segurança (valor em linha que não seja uma lista vazia).
    public static string? WithDatabases(string text, IReadOnlyList<DatabaseDeclaration> databases)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var at = lines.FindIndex(line => IsKey(line, "databases", indent: 0));
        if (at >= 0)
        {
            var inline = Value(lines[at]);
            if (inline.Length > 0 && inline != "[]") return null;
            var end = at + 1;
            while (end < lines.Count && (lines[end].Trim().Length == 0 || lines[end].StartsWith(' ') || lines[end].StartsWith('-'))) end++;
            while (end > at + 1 && lines[end - 1].Trim().Length == 0) end--;
            lines.RemoveRange(at, end - at);
        }
        else
        {
            at = lines.Count > 0 && lines[^1].Length == 0 ? lines.Count - 1 : lines.Count;
        }

        if (databases.Count > 0)
        {
            var block = new List<string> { "databases:" };
            foreach (var database in databases.OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                block.Add($"- id: {database.Id}");
                block.Add($"  engine: {database.Engine}");
                if (database.Port is { } port) block.Add($"  port: {port}");
                if (database.Ssl) block.Add("  ssl: true");
                if (database.Path is not null) block.Add($"  path: {database.Path}");
                if (database.MaxRows is { } rows) block.Add($"  maxRows: {rows}");
            }
            lines.InsertRange(at, block);
        }

        var result = string.Join("\n", lines);
        return ReadsWithDatabases(text, result, databases) ? result : null;
    }

    private static bool ReadsWithDatabases(string original, string edited, IReadOnlyList<DatabaseDeclaration> databases)
    {
        try
        {
            var before = YamlFiles.Reader.Deserialize<DeclaredConfig>(original) ?? new DeclaredConfig();
            var after = YamlFiles.Reader.Deserialize<DeclaredConfig>(edited) ?? new DeclaredConfig();
            var read = after.Databases ?? [];
            if (read.Count != databases.Count) return false;
            foreach (var wanted in databases)
            {
                var found = read.FirstOrDefault(item => item.Id == wanted.Id);
                if (found is null || found.Engine != wanted.Engine || found.Ssl != wanted.Ssl || found.Path != wanted.Path
                    || found.MaxRows != wanted.MaxRows || found.Port != wanted.Port) return false;
            }

            // Fora os bancos, nada mais pode mudar de sentido.
            before.Databases = null;
            after.Databases = null;
            return YamlFiles.Writer.Serialize(before) == YamlFiles.Writer.Serialize(after);
        }
        catch (YamlException)
        {
            return false;
        }
    }

    // Tira uma chave de topo com valor simples, lista em linha ou lista em bloco. Falso num formato que não reconhece;
    // `at` é onde a chave estava, ou -1.
    private static bool RemoveKey(List<string> lines, string key, out int at)
    {
        at = lines.FindIndex(line => IsKey(line, key, indent: 0));
        if (at < 0) return true;
        var end = at + 1;
        var inline = Value(lines[at]);
        if (inline.Length == 0)
        {
            while (end < lines.Count && (lines[end].Trim().Length == 0 || IsItem(lines[end], 0))) end++;
            while (end > at + 1 && lines[end - 1].Trim().Length == 0) end--;
        }
        else if (inline.StartsWith('[') != inline.EndsWith(']') || inline.StartsWith('{')) return false;
        lines.RemoveRange(at, end - at);
        return true;
    }

    private static bool ReadsWithEnvironments(string original, string edited, IReadOnlyList<string> environments)
    {
        try
        {
            var before = YamlFiles.Reader.Deserialize<DeclaredConfig>(original) ?? new DeclaredConfig();
            var after = YamlFiles.Reader.Deserialize<DeclaredConfig>(edited) ?? new DeclaredConfig();
            if (after.PrimaryEnvironment != environments[0] || !after.Environments.SequenceEqual(environments, StringComparer.Ordinal)) return false;

            // Fora os ambientes, nada mais pode mudar de sentido.
            foreach (var config in new[] { before, after })
            {
                config.AiEnvironment = "";
                config.AiEnvironments = null;
            }
            return YamlFiles.Writer.Serialize(before) == YamlFiles.Writer.Serialize(after);
        }
        catch (YamlException)
        {
            return false;
        }
    }

    private static bool ReadsWithId(string original, string edited, string id)
    {
        try
        {
            var before = YamlFiles.Reader.Deserialize<DeclaredConfig>(original) ?? new DeclaredConfig();
            var after = YamlFiles.Reader.Deserialize<DeclaredConfig>(edited) ?? new DeclaredConfig();
            if (after.Project?.Id != id) return false;

            // Fora o id, nada mais pode mudar de sentido. "project:" sem nada embaixo lê como nulo.
            before.Project = new DeclaredConfig.ProjectSection { Name = before.Project?.Name ?? "" };
            after.Project = new DeclaredConfig.ProjectSection { Name = after.Project?.Name ?? "" };
            return YamlFiles.Writer.Serialize(before) == YamlFiles.Writer.Serialize(after);
        }
        catch (YamlException)
        {
            return false;
        }
    }

    private static List<string>? Edit(List<string> lines, IReadOnlyList<string> exclude)
    {
        var components = lines.FindIndex(line => IsKey(line, "components", indent: 0));
        if (components < 0)
        {
            var appended = new List<string>(lines);
            var at = appended.Count > 0 && appended[^1].Length == 0 ? appended.Count - 1 : appended.Count;
            appended.InsertRange(at, ["components:", .. Block("  ", exclude)]);
            return appended;
        }
        if (Value(lines[components]).Length > 0) return null; // components: {} ou na mesma linha: formato não reconhecido.

        var end = components + 1;
        while (end < lines.Count && (IsBlankOrComment(lines[end]) || Indent(lines[end]) > 0)) end++;
        while (end > components + 1 && IsBlankOrComment(lines[end - 1])) end--;

        var excludeLine = -1;
        for (var i = components + 1; i < end; i++)
            if (!IsBlankOrComment(lines[i]) && lines[i].TrimStart().StartsWith("exclude:", StringComparison.Ordinal)) { excludeLine = i; break; }

        var result = new List<string>(lines);
        if (excludeLine < 0)
        {
            var childIndent = Enumerable.Range(components + 1, end - components - 1)
                .Where(i => !IsBlankOrComment(lines[i])).Select(i => new string(' ', Indent(lines[i]))).FirstOrDefault() ?? "  ";
            result.InsertRange(components + 1, Block(childIndent, exclude));
            return result;
        }

        var indent = new string(' ', Indent(lines[excludeLine]));
        var value = Value(lines[excludeLine]);
        var itemsEnd = excludeLine + 1;
        if (value.Length == 0)
        {
            // Lista em bloco: só itens simples ("- id"), na indentação da chave ou mais funda.
            while (itemsEnd < end && (lines[itemsEnd].Trim().Length == 0 || IsItem(lines[itemsEnd], indent.Length))) itemsEnd++;
            if (itemsEnd < end && Indent(lines[itemsEnd]) > indent.Length) return null;
        }
        else if (!(value.StartsWith('[') && value.EndsWith(']'))) return null;

        result.RemoveRange(excludeLine, itemsEnd - excludeLine);
        result.InsertRange(excludeLine, Block(indent, exclude));
        return result;
    }

    private static IEnumerable<string> Block(string indent, IReadOnlyList<string> exclude) =>
        exclude.Count == 0 ? [$"{indent}exclude: []"] : [$"{indent}exclude:", .. exclude.Select(id => $"{indent}  - {id}")];

    private static bool ReadsAsExpected(string original, string edited, IReadOnlyList<string> exclude)
    {
        try
        {
            var before = YamlFiles.Reader.Deserialize<DeclaredConfig>(original) ?? new DeclaredConfig();
            var after = YamlFiles.Reader.Deserialize<DeclaredConfig>(edited) ?? new DeclaredConfig();
            if (!(after.Components?.Exclude ?? []).SequenceEqual(exclude, StringComparer.Ordinal)) return false;

            // Fora a lista, nada mais pode mudar de sentido. "components:" sem nada embaixo lê como nulo.
            before.Components = new DeclaredConfig.ComponentsSection();
            after.Components = new DeclaredConfig.ComponentsSection();
            return YamlFiles.Writer.Serialize(before) == YamlFiles.Writer.Serialize(after);
        }
        catch (YamlException)
        {
            return false;
        }
    }

    private static bool IsKey(string line, string key, int indent) =>
        Indent(line) == indent && line.TrimStart().StartsWith(key + ":", StringComparison.Ordinal);

    private static string Value(string line)
    {
        var value = line[(line.IndexOf(':') + 1)..];
        var comment = value.IndexOf(" #", StringComparison.Ordinal);
        return (comment >= 0 ? value[..comment] : value).Trim();
    }

    private static bool IsItem(string line, int minIndent)
    {
        var trimmed = line.TrimStart();
        if (Indent(line) < minIndent || !trimmed.StartsWith("- ", StringComparison.Ordinal)) return false;
        var item = trimmed[2..].Trim();
        return item.Length > 0 && item.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_');
    }

    private static bool IsBlankOrComment(string line) => line.Trim().Length == 0 || line.TrimStart().StartsWith('#');

    private static int Indent(string line) => line.Length - line.TrimStart(' ').Length;
}
