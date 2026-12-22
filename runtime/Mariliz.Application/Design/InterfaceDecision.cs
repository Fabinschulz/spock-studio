using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Application.Ideas;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Design;

public static class DesignSystemChoices
{
    public const string Kit = "kit";
    public const string Other = "other";
    public const string None = "none";

    /// <summary>O pacote do design system próprio da organização: MIT, público no npm.</summary>
    public const string KitPackage = "@mariliz/ui-kit";

    /// <summary>Lê o que a pessoa ou o agente escreveu em "choice" (o pacote, "outra identidade", "nenhum") e devolve a opção; nulo se não reconhece.</summary>
    public static string? Normalize(string? text)
    {
        var value = (text ?? "").Trim().ToLowerInvariant();
        if (value.Length == 0) return null;
        if (value.Contains("ui-kit", StringComparison.Ordinal) || value == Kit) return Kit;
        if (System.Text.RegularExpressions.Regex.IsMatch(value, @"^(outra|outro|other)\b")) return Other;
        if (value is "none" or "nenhum" or "nenhuma" || value.StartsWith("nenhum ", StringComparison.Ordinal) || value.StartsWith("sem ", StringComparison.Ordinal)) return None;
        return null;
    }
}

/// <summary>
/// A decisão de design system de um projeto com interface web: o que a pessoa aprovou em Da ideia ao projeto e o Spock grava em
/// <c>.spock/arquitetura/interface.json</c>. É a fonte única do prompt do agente, da regra do Harness, do esqueleto e do juiz de interface.
/// </summary>
/// <param name="Choice">Ver <see cref="DesignSystemChoices"/>.</param>
/// <param name="Identity">Só com outra identidade: qual (nome do sistema de design, biblioteca ou guia de marca).</param>
/// <param name="Requirements">Os requisitos não funcionais (NFR-..) que a decisão atende, em geral o de qualidade de produto.</param>
/// <param name="Verification">Como a decisão se prova (por exemplo, teste de acessibilidade nas telas).</param>
/// <param name="AccessibilityRequired">A especificação tem um requisito não funcional de acessibilidade ou de qualidade de interface: as telas pedem teste de acessibilidade.</param>
public sealed record InterfaceDecision(string Choice, string? Identity, string Reason, IReadOnlyList<string> Requirements, string? Verification,
    bool AccessibilityRequired = false)
{
    public bool UsesKit => Choice == DesignSystemChoices.Kit;

    /// <summary>O tema do produto; nulo enquanto a pessoa não escolheu.</summary>
    public InterfaceTheme? Theme { get; init; }

    public static string FileIn(HarnessNaming naming) => IdeaDocuments.InterfaceFile(naming);

    public static InterfaceDecision? Read(IProjectFiles files) => Parse(files.ReadText(FileIn(files.Naming())));

    /// <summary>Lê da raiz de um projeto autorizado, sem a abstração de arquivos (o brief da tarefa só tem a raiz).</summary>
    public static InterfaceDecision? ReadFrom(string root)
    {
        try
        {
            var naming = HarnessNaming.Detect(path => File.Exists(Path.Combine(root, path)), path => Directory.Exists(Path.Combine(root, path)));
            var file = Path.Combine(root, FileIn(naming).Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(file) ? Parse(File.ReadAllText(file)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static InterfaceDecision? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var root = JsonNode.Parse(json) as JsonObject;
            var decision = From(root?["designSystem"] as JsonObject);
            return decision is not null && root?["accessibilityRequired"] is JsonValue flag && flag.TryGetValue<bool>(out var required)
                ? decision with { AccessibilityRequired = required }
                : decision;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Do objeto "designSystem" da arquitetura (ou do arquivo gravado). Nulo quando não há uma opção reconhecida.</summary>
    public static InterfaceDecision? From(JsonObject? node)
    {
        if (node is null) return null;
        if (DesignSystemChoices.Normalize(IdeaChecks.Text(node, "choice")) is not { } choice) return null;
        var identity = IdeaChecks.Text(node, "identity");
        var verification = IdeaChecks.Text(node, "verification");
        return new(choice, identity.Length == 0 ? null : identity, IdeaChecks.Text(node, "reason"), IdeaChecks.Strings(node, "requirements"),
            verification.Length == 0 ? null : verification) { Theme = InterfaceTheme.From(node["theme"] as JsonObject) };
    }

    public JsonObject ToJson()
    {
        var node = new JsonObject
        {
            ["choice"] = Choice,
            ["package"] = UsesKit ? DesignSystemChoices.KitPackage : null,
            ["identity"] = Identity,
            ["reason"] = Reason,
            ["requirements"] = new JsonArray(Requirements.Select(id => (JsonNode)JsonValue.Create(id)!).ToArray()),
            ["verification"] = Verification
        };
        if (Theme is not null) node["theme"] = Theme.ToJson();
        return new JsonObject { ["designSystem"] = node, ["accessibilityRequired"] = AccessibilityRequired };
    }
}
