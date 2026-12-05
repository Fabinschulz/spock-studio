using System.Text;
using Mariliz.Core.Text;

namespace Mariliz.Application.Registry;

/// <summary>
/// O arquivo que viaja com o clone (DD-PB-5): markdown com um cabeçalho curto e o texto. Só traz o que a equipe pode ler em um
/// pull request (tipo, título, texto e os caminhos das âncoras); nunca a nota de quem decidiu, o hash nem o projeto.
/// </summary>
public static class KnowledgeRepositoryFile
{
    public const string Marker = "spock-knowledge: 1";
    public const int MaxBytes = 8 * 1024;

    public static string FileName(string entryId) => entryId + ".md";

    public static string Render(KnowledgeEntry entry)
    {
        var text = new StringBuilder();
        text.Append("---\n").Append(Marker).Append('\n');
        text.Append("id: ").Append(entry.Id).Append('\n');
        text.Append("kind: ").Append(entry.Kind).Append('\n');
        text.Append("title: ").Append(OneLine(entry.Title)).Append('\n');
        text.Append("anchors:\n");
        foreach (var anchor in entry.Anchors) text.Append("  - ").Append(anchor.Path).Append('\n');
        text.Append("---\n\n").Append(entry.Text.Trim().Replace("\r\n", "\n")).Append('\n');
        return text.ToString();
    }

    public static string Sha256(string content) => Hashing.Sha256(Encoding.UTF8.GetBytes(content));

    /// <summary>Lê um arquivo da pasta. Qualquer coisa fora do formato volta como motivo, nunca como exceção.</summary>
    public static (ParsedKnowledge? Parsed, string? Reason) Parse(string? content)
    {
        if (string.IsNullOrWhiteSpace(content)) return (null, "O arquivo está vazio.");
        var lines = content.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 3 || lines[0] != "---") return (null, "O arquivo não começa com o cabeçalho do Spock.");
        var close = Array.IndexOf(lines, "---", 1);
        if (close < 0) return (null, "O cabeçalho não termina.");

        string? marker = null, id = null, kind = null, title = null;
        var anchors = new List<string>();
        var inAnchors = false;
        foreach (var line in lines[1..close])
        {
            if (inAnchors && line.StartsWith("  - ", StringComparison.Ordinal))
            {
                anchors.Add(line[4..].Trim());
                continue;
            }

            inAnchors = false;
            var split = line.IndexOf(':');
            if (split <= 0) continue;
            var key = line[..split].Trim();
            var value = line[(split + 1)..].Trim();
            switch (key)
            {
                case "spock-knowledge": marker = key + ": " + value; break;
                case "id": id = value; break;
                case "kind": kind = value; break;
                case "title": title = value; break;
                case "anchors": inAnchors = true; break;
            }
        }

        if (marker != Marker) return (null, "A versão do formato não é a que este Spock lê.");
        if (string.IsNullOrWhiteSpace(id)) return (null, "Falta o id.");
        if (string.IsNullOrWhiteSpace(kind) || !KnowledgeKinds.All.Contains(kind, StringComparer.Ordinal)) return (null, "O tipo não é um dos conhecidos.");
        if (string.IsNullOrWhiteSpace(title)) return (null, "Falta o título.");
        if (anchors.Count == 0) return (null, "Falta ao menos uma âncora.");
        var body = string.Join('\n', lines[(close + 1)..]).Trim();
        if (body.Length == 0) return (null, "Falta o texto.");
        return (new ParsedKnowledge(id, kind, title, body, anchors), null);
    }

    private static string OneLine(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

public sealed record ParsedKnowledge(string Id, string Kind, string Title, string Text, IReadOnlyList<string> Anchors);
