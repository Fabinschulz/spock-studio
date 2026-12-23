namespace Mariliz.Application.Design;

/// <summary>
/// Decide a estrutura de pastas do código de interface a partir do framework e dos recursos do formato decidido. Determinístico e sem modelo:
/// o mesmo formato dá a mesma estrutura. O domínio de um recurso é a área dele (várias telas dividem um service); um recurso sem área é o próprio domínio.
/// Com os recursos lidos do contrato da API, o domínio é o próprio recurso: o nome da área vem do backlog, no idioma do produto, e misturá-lo com
/// o nome do contrato dava pastas em dois idiomas (<c>features/catalogo/catalog</c>).
/// </summary>
public static class CodeStructureAnalyzer
{
    private const string DefaultArea = "Principal";
    private const string ServiceFolder = "service";

    /// <summary>Quantos domínios a estrutura lista: o resto do backlog segue a mesma regra, sem entrar no arquivo.</summary>
    public const int MaxScreens = 40;

    public static CodeStructure Recommend(string framework, IReadOnlyList<ResourceLayout> resources, string? declaredStyle = null, string? reason = null, bool namesFromContract = false)
    {
        framework = UiFrameworks.All.Contains(framework) ? framework : UiFrameworks.React;
        var style = declaredStyle is not null && CodeStyles.All.Contains(declaredStyle) && declaredStyle != CodeStyles.FeatureFolders && !string.IsNullOrWhiteSpace(reason)
            ? declaredStyle
            : CodeStyles.FeatureFolders;
        var declared = style != CodeStyles.FeatureFolders;
        var features = Features(resources.Where(resource => resource.Slug.Length > 0).Take(MaxScreens).ToList(), namesFromContract);
        var screens = features.Sum(feature => feature.Screens.Count);
        var why = declared
            ? $"Decidido no desenho: {reason}"
            : $"{UiFrameworks.Label(framework)}: {screens} tela(s) em {features.Count} domínio(s). Cada domínio tem a pasta da tela (com o que é só dela) e um service com um arquivo por responsabilidade " +
              $"(a chamada da API, as chaves, os hooks de consulta e os schemas); o que duas ou mais features usam sobe para shared, sem duplicar ({CodeStructureRules.PatternFeatureFolders} a {CodeStructureRules.PatternNoDuplication}).";
        return new CodeStructure(style, framework, "src", "src/features", framework == UiFrameworks.Vue ? "index.vue" : "index.tsx", framework == UiFrameworks.Vue ? "composables" : "hooks",
            features, CodeStructureRules.ServiceFiles, CodeStructureRules.SharedFor(framework), CodeStructureRules.SharedMinUses, true, true, CodeStructureRules.ArchitectureTestFile,
            why, declared ? CodeStructure.DeclaredOrigin : CodeStructure.Recommended);
    }

    private static List<FeatureFolder> Features(IReadOnlyList<ResourceLayout> resources, bool namesFromContract)
    {
        var groups = new List<(string Domain, List<ResourceLayout> Items)>();
        foreach (var resource in resources)
        {
            var domain = namesFromContract ? resource.Slug : DomainOf(resource);
            var group = groups.FirstOrDefault(item => item.Domain == domain);
            if (group.Items is null) groups.Add(group = (domain, []));
            group.Items.Add(resource);
        }
        return [.. groups.Select(group =>
        {
            var path = $"src/features/{group.Domain}";
            // Uma tela cujo recurso é o próprio domínio mora na pasta do domínio; as telas de uma área têm uma pasta cada.
            return new FeatureFolder(group.Domain, path, $"{path}/{ServiceFolder}",
                [.. group.Items.Select(item => new ScreenFolder(item.Name, item.Slug == group.Domain ? path : $"{path}/{item.Slug}"))]);
        })];
    }

    private static string DomainOf(ResourceLayout resource)
    {
        var area = string.IsNullOrWhiteSpace(resource.Area) ? null : Slugs.Of(resource.Area);
        return area is null || area.Length == 0 || area == Slugs.Of(DefaultArea) ? resource.Slug : area;
    }

    /// <summary>A pasta da tela de um recurso na estrutura (ou nula quando o recurso não está nela).</summary>
    public static string? ScreenPath(CodeStructure structure, string resource) =>
        structure.Features.SelectMany(feature => feature.Screens).FirstOrDefault(screen => string.Equals(screen.Resource, resource, StringComparison.OrdinalIgnoreCase))?.Path;
}
