using System.Text.Json.Nodes;
using Mariliz.Application.Ideas;

namespace Mariliz.Application.Design;

/// <summary>Como as pastas do código de interface se organizam: por feature (padrão) ou por tipo de arquivo (só quando o desenho decide assim, com o motivo).</summary>
public static class CodeStyles
{
    /// <summary>Uma pasta por domínio e por rota, cada uma com o que é só daquela tela; a chamada de API fica numa camada de service por domínio; só o que dois ou mais domínios usam sobe para shared.</summary>
    public const string FeatureFolders = "feature-folders";

    /// <summary>Pastas por tipo de arquivo (components, hooks, services), sem pasta por feature. Não é o padrão: só vale decidido no desenho, com o motivo; os juízes de estrutura não a cobram.</summary>
    public const string ByType = "by-type";

    public static readonly IReadOnlyList<string> All = [FeatureFolders, ByType];

    public static string Label(string style) => style switch
    {
        FeatureFolders => "Pastas por feature (service, tela e shared)",
        ByType => "Pastas por tipo de arquivo",
        _ => style
    };
}

/// <summary>O framework de interface que a estrutura segue: React com Vite, Next.js (App Router) ou Vue.</summary>
public static class UiFrameworks
{
    public const string React = "react";
    public const string Next = "next";
    public const string Vue = "vue";

    public static readonly IReadOnlyList<string> All = [React, Next, Vue];

    public static string Label(string framework) => framework switch
    {
        React => "React (Vite)",
        Next => "Next.js (App Router)",
        Vue => "Vue",
        _ => framework
    };
}

/// <summary>Uma tela (rota) de um domínio: o recurso que ela atende e a pasta dela, com o arquivo da página e só o que é dela.</summary>
public sealed record ScreenFolder(string Resource, string Path);

/// <summary>Um domínio do código: a pasta de features, a pasta do service que as telas dele dividem e as telas.</summary>
public sealed record FeatureFolder(string Domain, string Path, string ServicePath, IReadOnlyList<ScreenFolder> Screens);

/// <summary>
/// A estrutura de pastas do código de interface, decidida junto do formato e gravada em <c>.spock/arquitetura/interface.json</c> (campo "layout.codeStructure").
/// O esqueleto nasce com ela, o Harness manda o agente segui-la, e o juiz de interface cobra o que foge dela.
/// </summary>
/// <param name="Origin">"recommended" (veio da stack e do formato) ou "declared" (a pessoa ou o agente decidiu outro estilo e deu o motivo).</param>
public sealed record CodeStructure(string Style, string Framework, string SourceRoot, string FeaturesFolder, string ScreenFile, string HooksFolder,
    IReadOnlyList<FeatureFolder> Features, IReadOnlyList<string> ServiceFiles, IReadOnlyList<string> SharedFolders, int SharedMinUses, bool PureMutations,
    bool NoCrossFeatureImports, string ArchitectureTest, string Why, string Origin)
{
    public const string Recommended = "recommended";
    public const string DeclaredOrigin = "declared";

    /// <summary>Os juízes de estrutura só cobram o estilo por feature.</summary>
    public bool UsesFeatureFolders => Style == CodeStyles.FeatureFolders;

    public FeatureFolder? FeatureOf(string resource) =>
        Features.FirstOrDefault(feature => feature.Screens.Any(screen => string.Equals(screen.Resource, resource, StringComparison.OrdinalIgnoreCase)));

    public JsonObject ToJson()
    {
        var node = new JsonObject
        {
            ["version"] = CodeStructureRules.Version,
            ["origin"] = Origin,
            ["style"] = Style,
            ["framework"] = Framework,
            ["reason"] = Why,
            ["sourceRoot"] = SourceRoot,
            ["featuresFolder"] = FeaturesFolder,
            ["screenFile"] = ScreenFile,
            ["hooksFolder"] = HooksFolder,
            ["features"] = new JsonArray(Features.Select(feature => (JsonNode)new JsonObject
            {
                ["domain"] = feature.Domain,
                ["path"] = feature.Path,
                ["servicePath"] = feature.ServicePath,
                ["screens"] = new JsonArray(feature.Screens.Select(screen => (JsonNode)new JsonObject { ["resource"] = screen.Resource, ["path"] = screen.Path }).ToArray())
            }).ToArray()),
            ["serviceFiles"] = new JsonArray(ServiceFiles.Select(item => (JsonNode)JsonValue.Create(item)!).ToArray()),
            ["sharedFolders"] = new JsonArray(SharedFolders.Select(item => (JsonNode)JsonValue.Create(item)!).ToArray()),
            ["rules"] = new JsonObject
            {
                ["sharedMinUses"] = SharedMinUses,
                ["pureMutations"] = PureMutations,
                ["noCrossFeatureImports"] = NoCrossFeatureImports
            },
            ["architectureTest"] = ArchitectureTest
        };
        return node;
    }

    public static CodeStructure? From(JsonObject? node)
    {
        var style = IdeaChecks.Text(node ?? new JsonObject(), "style");
        if (node is null || style.Length == 0) return null;
        var rules = node["rules"] as JsonObject ?? new JsonObject();
        var features = IdeaChecks.Objects(node, "features").Select(feature => new FeatureFolder(IdeaChecks.Text(feature, "domain"), IdeaChecks.Text(feature, "path"), IdeaChecks.Text(feature, "servicePath"),
            [.. IdeaChecks.Objects(feature, "screens").Select(screen => new ScreenFolder(IdeaChecks.Text(screen, "resource"), IdeaChecks.Text(screen, "path")))])).ToList();
        var origin = IdeaChecks.Text(node, "origin");
        return new CodeStructure(style, Or(IdeaChecks.Text(node, "framework"), UiFrameworks.React), Or(IdeaChecks.Text(node, "sourceRoot"), "src"),
            Or(IdeaChecks.Text(node, "featuresFolder"), "src/features"), Or(IdeaChecks.Text(node, "screenFile"), "index.tsx"), Or(IdeaChecks.Text(node, "hooksFolder"), "hooks"),
            features, IdeaChecks.Strings(node, "serviceFiles"), IdeaChecks.Strings(node, "sharedFolders"),
            rules["sharedMinUses"] is JsonValue uses && uses.TryGetValue<int>(out var min) ? min : CodeStructureRules.SharedMinUses,
            !(rules["pureMutations"] is JsonValue pure && pure.TryGetValue<bool>(out var pureValue)) || pureValue,
            !(rules["noCrossFeatureImports"] is JsonValue cross && cross.TryGetValue<bool>(out var crossValue)) || crossValue,
            CodeStructureRules.CurrentArchitectureTest(IdeaChecks.Text(node, "architectureTest")), IdeaChecks.Text(node, "reason"), origin.Length == 0 ? Recommended : origin);
    }

    private static string Or(string value, string fallback) => value.Length == 0 ? fallback : value;
}

/// <summary>
/// As regras da estrutura de código num lugar só, com nome. O que o analisador decide, o esqueleto gera, o Harness manda seguir e os juízes cobram sai daqui.
/// A fonte é o frontend de referência do catálogo (<c>EMP-FE</c>): pasta por domínio e por rota, service por domínio, shared por responsabilidade.
/// </summary>
public static class CodeStructureRules
{
    public const int Version = 1;

    /// <summary>Só sobe para <c>shared/</c> o que duas ou mais features usam; ao subir, a duplicação some (uma função, um schema, um componente).</summary>
    public const int SharedMinUses = 2;

    public const string ArchitectureTestFile = SourceLayoutRules.CrossCuttingTestFolder + "/architecture.test.ts";

    /// <summary>Onde o teste de arquitetura era gravado. Nunca foi escolha da pessoa: um desenho que ainda o registra passa a apontar o lugar atual.</summary>
    private const string FormerArchitectureTestFile = "src/architecture.test.ts";

    public static string CurrentArchitectureTest(string recorded) =>
        recorded.Length == 0 || recorded == FormerArchitectureTestFile ? ArchitectureTestFile : recorded;

    /// <summary>Um arquivo por responsabilidade no service: a chamada, as chaves da consulta, os hooks do TanStack Query, o schema do pedido e o da resposta; o índice só exporta o que a tela usa.</summary>
    public static readonly IReadOnlyList<string> ServiceFiles = ["*-api.ts", "*-keys.ts", "*-queries.ts", "*-request-schema.ts", "*-response-schema.ts", "index.ts"];

    // ---- Ids dos padrões (catálogo de referências) ----
    public const string PatternFeatureFolders = "REF-R22";
    public const string PatternServiceLayer = "REF-R23";
    public const string PatternLocalOrShared = "REF-R24";
    public const string PatternSharedByResponsibility = "REF-R25";
    public const string PatternNoDuplication = "REF-R26";

    public static string[] SharedFor(string framework) => framework == UiFrameworks.Vue
        ? ["api", "schema", "composables", "utils", "components", "layout"]
        : ["api", "schema", "hooks", "utils", "components", "layout", "context"];
}
