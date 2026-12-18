using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz da estrutura de pastas do código: compara os arquivos da alteração com a estrutura que o desenho decidiu (<see cref="CodeStructure"/>, pasta por feature).
/// Heurístico, como os outros do juiz de interface: lê o caminho e as linhas acrescentadas, não o projeto inteiro; pede conferência e nunca bloqueia sozinho.
/// Só olha arquivos novos ou alterados na revisão, e só com o estilo por feature: uma estrutura por tipo, decidida com motivo, não é cobrada.
/// </summary>
internal static partial class StructureDetectors
{
    private const int MaxPerRule = 5;

    [GeneratedRegex(@"-(api|keys|queries|request-schema|response-schema)\.(ts|tsx)$", RegexOptions.IgnoreCase)]
    private static partial Regex ServiceFileName();

    [GeneratedRegex(@"\b(axios|http)\.(get|post|put|patch|delete|request)\b|\bfetch\s*\(|\buse(Query|Mutation|InfiniteQuery)\s*[(<]|from\s+['""]@/shared/api|from\s+['""]axios['""]")]
    private static partial Regex ApiCall();

    [GeneratedRegex(@"\b(toast|enqueueSnackbar|useNavigate|navigate|alert|message\.(success|error|info))\s*[.(]|window\.location|from\s+['""](react-router[\w-]*|sonner|react-toastify|@mui/[\w/-]+|@mariliz/ui-kit)['""]")]
    private static partial Regex InterfaceEffect();

    [GeneratedRegex(@"(?:from|import)\s*\(?\s*['""]([^'""]+)['""]")]
    private static partial Regex ImportTarget();

    [GeneratedRegex(@"^\s*export\s+(?:async\s+)?(?:function\s+([a-z][A-Za-z0-9]{5,})|const\s+([a-z][A-Za-z0-9]{5,})\s*=)")]
    private static partial Regex ExportedName();

    // Nomes que se repetem sem ser a mesma regra escrita duas vezes (cada tela monta as suas colunas e as suas opções).
    private static readonly HashSet<string> GenericNames = new(StringComparer.Ordinal)
    {
        "columns", "filters", "routes", "schema", "options", "initialValues", "defaultValues", "handlers", "children"
    };

    public static void Run(ChangeSet changes, CodeStructure structure, List<FindingDraft> drafts)
    {
        if (!structure.UsesFeatureFolders) return;
        var root = new Regex($@"(?:^|/){Regex.Escape(structure.FeaturesFolder)}/([^/]+)/(.+)$", RegexOptions.IgnoreCase);
        var files = changes.Files.Where(file => file.Analyzable && !FileClassifier.IsTestPath(file.Path))
            .Select(file => (File: file, Path: file.Path.Replace('\\', '/'))).ToList();
        var inFeatures = files.Select(item => (item.File, item.Path, Match: root.Match(item.Path))).Where(item => item.Match.Success)
            .Select(item => (item.File, item.Path, Domain: item.Match.Groups[1].Value, Tail: item.Match.Groups[2].Value)).ToList();

        FlatFolders(inFeatures, drafts);
        ServiceEffects(inFeatures, drafts);
        CrossImports(files, inFeatures, structure, drafts);
        Duplicates(files, inFeatures, structure, drafts);
    }

    // Tela e chamada de API (ou schema de resposta) na mesma pasta de feature, sem o service: a pasta de área plana que mistura tudo.
    private static void FlatFolders(List<(ChangedFile File, string Path, string Domain, string Tail)> files, List<FindingDraft> drafts)
    {
        var groups = files.Where(item => !IsService(item.Tail)).GroupBy(item => Directory(item.Path));
        var found = 0;
        foreach (var group in groups)
        {
            var screens = group.Where(item => InterfaceDetectors.IsScreenFile(item.Path) && InterfaceDetectors.HasMarkup(item.File)).ToList();
            var data = group.Where(item => ServiceFileName().IsMatch(item.Path) || item.File.AddedLines.Any(line => ApiCall().IsMatch(line.Text) && !InterfaceDetectors.IsComment(line.Text))).ToList();
            if (screens.Count == 0 || data.Count == 0) continue;
            var others = data.Where(item => !screens.Contains(item)).ToList();
            var offender = others.Count > 0 ? others[0] : data[0];
            var line = offender.File.AddedLines.FirstOrDefault(item => ApiCall().IsMatch(item.Text) && !InterfaceDetectors.IsComment(item.Text));
            drafts.Add(new(ReviewRules.StructureFlatFolder, offender.Path, line?.NewNumber, line is null ? offender.Path : ChangeDetectors.Excerpt(line.Text), line is null ? EvidenceRelations.ChangedFile : EvidenceRelations.AddedLine, null,
                $"A pasta {Directory(offender.Path)} traz a tela e a chamada de API (ou o schema da resposta) juntas, sem a camada de service. A estrutura decidida separa: a tela fica na pasta da rota e a chamada vai para " +
                $"features/{offender.Domain}/service/ (*-api, *-keys, *-queries, *-request-schema, *-response-schema e index).", "structure-flat-folder"));
            if (++found == MaxPerRule) break;
        }
    }

    // O service é o que a tela chama: nenhum efeito de interface (toast, navegação, componente) mora nele.
    private static void ServiceEffects(List<(ChangedFile File, string Path, string Domain, string Tail)> files, List<FindingDraft> drafts)
    {
        var found = 0;
        foreach (var item in files.Where(item => IsService(item.Tail)))
        {
            if (item.Path.EndsWith(".tsx", StringComparison.OrdinalIgnoreCase) || item.Path.EndsWith(".vue", StringComparison.OrdinalIgnoreCase))
            {
                drafts.Add(new(ReviewRules.StructureServiceEffect, item.Path, null, item.Path, EvidenceRelations.ChangedFile, null,
                    "O service tem um arquivo de componente (JSX ou template). Ele só tem chamadas, chaves, hooks de consulta e schemas; o componente fica na pasta da tela.", "structure-service-component"));
                if (++found == MaxPerRule) return;
                continue;
            }
            var line = item.File.AddedLines.FirstOrDefault(added => InterfaceEffect().IsMatch(ChangeDetectors.WithoutStringContents(added.Text)) && !InterfaceDetectors.IsComment(added.Text));
            if (line is null) continue;
            drafts.Add(new(ReviewRules.StructureServiceEffect, item.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null,
                "O service tem efeito de interface (toast, navegação ou componente). A mutation é pura: só chama a API e invalida as chaves; o efeito fica no container da tela.", "structure-service-effect"));
            if (++found == MaxPerRule) return;
        }
    }

    // Nenhuma feature importa arquivo interno de outra, e shared nunca importa de features: o reuso passa por shared.
    private static void CrossImports(List<(ChangedFile File, string Path)> all, List<(ChangedFile File, string Path, string Domain, string Tail)> features, CodeStructure structure, List<FindingDraft> drafts)
    {
        var found = 0;
        var folder = structure.FeaturesFolder.Trim('/');
        foreach (var item in all.Where(item => item.Path.Contains("/shared/", StringComparison.Ordinal) || item.Path.StartsWith("shared/", StringComparison.Ordinal) || features.Any(feature => feature.Path == item.Path)))
        {
            string? domain = features.Where(feature => feature.Path == item.Path).Select(feature => (string?)feature.Domain).FirstOrDefault();
            foreach (var line in item.File.AddedLines)
            {
                if (InterfaceDetectors.IsComment(line.Text) || ImportTarget().Match(line.Text) is not { Success: true } match) continue;
                var target = Resolve(item.Path, match.Groups[1].Value, folder);
                var other = target is null ? null : Regex.Match(target, $@"(?:^|/){Regex.Escape(folder)}/([^/]+)(?:/|$)");
                if (other is not { Success: true }) continue;
                var otherDomain = other.Groups[1].Value;
                if (domain == otherDomain) continue;
                var message = domain is null
                    ? $"shared importa de features/{otherDomain}: o que shared usa não pode depender de uma feature. Suba o código para shared ou inverta a dependência."
                    : $"A feature {domain} importa de features/{otherDomain}. Uma feature nunca importa arquivo interno de outra; o que as duas usam sobe para shared (e a cópia sai).";
                drafts.Add(new(ReviewRules.StructureCrossFeatureImport, item.Path, line.NewNumber, ChangeDetectors.Excerpt(line.Text), EvidenceRelations.AddedLine, null, message, "structure-cross-import"));
                if (++found == MaxPerRule) return;
                break;
            }
        }
    }

    // O mesmo nome exportado em duas features (ou numa feature e em shared): a função, o schema ou o componente escrito duas vezes. Sobe para shared, uma vez só.
    private static void Duplicates(List<(ChangedFile File, string Path)> all, List<(ChangedFile File, string Path, string Domain, string Tail)> features, CodeStructure structure, List<FindingDraft> drafts)
    {
        var declarations = new List<(string Name, string Area, string Path, DiffLine Line)>();
        foreach (var item in all)
        {
            var area = features.Where(candidate => candidate.Path == item.Path).Select(candidate => (string?)candidate.Domain).FirstOrDefault() ?? (item.Path.Contains("/shared/", StringComparison.Ordinal) || item.Path.StartsWith("shared/", StringComparison.Ordinal) ? "shared" : null);
            if (area is null || item.Path.EndsWith("/index.ts", StringComparison.OrdinalIgnoreCase) || item.Path.EndsWith("/index.tsx", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var line in item.File.AddedLines)
            {
                if (InterfaceDetectors.IsComment(line.Text) || ExportedName().Match(line.Text) is not { Success: true } match) continue;
                var name = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
                if (!GenericNames.Contains(name)) declarations.Add((name, area, item.Path, line));
            }
        }
        var found = 0;
        foreach (var group in declarations.GroupBy(item => item.Name).Where(group => group.Select(item => item.Area).Distinct().Count() > 1))
        {
            var places = group.Select(item => item.Area == "shared" ? "shared" : $"features/{item.Area}").Distinct().ToList();
            var later = group.Skip(1).First(item => item.Area != group.First().Area);
            drafts.Add(new(ReviewRules.StructureDuplicatedHelper, later.Path, later.Line.NewNumber, ChangeDetectors.Excerpt(later.Line.Text), EvidenceRelations.AddedLine, null,
                $"\"{group.Key}\" é exportado em {string.Join(" e ", places)}. Se for a mesma regra, é duplicação: promova para {structure.SourceRoot}/shared/ uma vez só e apague as cópias " +
                $"(só sobe com {structure.SharedMinUses} ou mais usos). Se são regras diferentes, dê nomes diferentes.", "structure-duplicated-helper"));
            if (++found == MaxPerRule) return;
        }
    }

    private static bool IsService(string rest) => rest.StartsWith("service/", StringComparison.Ordinal) || rest.Contains("/service/", StringComparison.Ordinal);

    private static string Directory(string path)
    {
        var index = path.LastIndexOf('/');
        return index < 0 ? "" : path[..index];
    }

    // O caminho que um import aponta, a partir do arquivo que o escreve: relativo (sobe pastas), com o alias @/ (src) ou com o caminho completo da pasta de features.
    private static string? Resolve(string from, string target, string featuresFolder)
    {
        if (target.StartsWith("@/", StringComparison.Ordinal)) return "src/" + target[2..];
        if (target.StartsWith(featuresFolder, StringComparison.Ordinal)) return target;
        if (!target.StartsWith('.')) return null;
        var parts = Directory(from).Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach (var part in target.Split('/'))
        {
            if (part == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); }
            else if (part != ".") parts.Add(part);
        }
        return string.Join('/', parts);
    }
}
