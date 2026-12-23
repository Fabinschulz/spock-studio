using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz de onde fica e como se chama cada arquivo (<see cref="SourceLayoutRules"/>): teste solto na raiz ou longe da unidade, arquivo nomeado por rodada ou
/// tarefa e arquivo novo grande demais. Só olha o que a alteração cria ou move: o que o projeto já tinha não é cobrado a cada tarefa.
/// </summary>
internal static partial class SourceLayoutDetectors
{
    private const int MaxPerRule = 5;

    private static readonly string[] UnitExtensions = [".ts", ".tsx", ".js", ".jsx", ".vue", ".d.ts"];

    [GeneratedRegex(@"\.(test|spec)\.[cm]?[jt]sx?$", RegexOptions.IgnoreCase)]
    private static partial Regex TestSuffix();

    [GeneratedRegex(@"\.([cm]?[jt]sx?|vue)$", RegexOptions.IgnoreCase)]
    private static partial Regex CodeFile();

    [GeneratedRegex(@"^(main|index)\.[cm]?[jt]sx?$|\.d\.ts$")]
    private static partial Regex EntryFile();

    public static void Run(ChangeSet changes, CodeStructure structure, IProjectFiles files, List<FindingDraft> drafts)
    {
        var source = structure.SourceRoot.Trim('/');
        var changed = changes.Files.Where(file => file.Status != FileStatuses.Deleted).Select(file => file.Path.Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
        var roots = new Dictionary<string, bool>(StringComparer.Ordinal);
        var pattern = new Regex($@"^(?<app>(?:.*?/)??){Regex.Escape(source)}/(?<rest>.+)$");
        var misplaced = 0;
        var named = 0;
        var oversized = 0;
        foreach (var file in changes.Files.Where(file => file.Analyzable && file.Status is FileStatuses.Added or FileStatuses.Untracked or FileStatuses.Renamed))
        {
            var path = file.Path.Replace('\\', '/');
            if (!CodeFile().IsMatch(path) || pattern.Match(path) is not { Success: true } match) continue;
            var app = match.Groups["app"].Value;
            // Um backend em TypeScript também tem src/: só vale onde há a interface (a pasta de features ou o ponto de entrada do Vite).
            if (!roots.TryGetValue(app, out var ui)) roots[app] = ui = IsInterface(app, structure, files, changed);
            if (!ui) continue;

            var rest = match.Groups["rest"].Value;
            var name = FileClassifier.Name(path);
            var isTest = TestSuffix().IsMatch(name);
            var atRoot = !rest.Contains('/');
            var crossCutting = isTest && $"{source}/{rest}".StartsWith(SourceLayoutRules.CrossCuttingTestFolder + "/", StringComparison.Ordinal);
            var stem = isTest ? TestSuffix().Replace(name, "") : CodeFile().Replace(name, "");
            var unit = isTest && HasUnit(path[..^name.Length], stem, files, changed);

            var problem = isTest
                ? atRoot ? $"O teste {name} está solto na raiz de {app}{source}/. Ponha-o ao lado da unidade que ele testa, com o nome dela, ou em {app}{SourceLayoutRules.CrossCuttingTestFolder}/ se ele confere o projeto inteiro."
                    : crossCutting || unit ? null
                    : $"Não há {stem}.ts nem {stem}.tsx ao lado do teste {name}. Um teste leva o nome da unidade ao lado; o que confere o projeto inteiro vai para {app}{SourceLayoutRules.CrossCuttingTestFolder}/."
                // Só no React com Vite: o Next.js e o Vue têm arquivos próprios na raiz (middleware, App.vue).
                : atRoot && structure.Framework == UiFrameworks.React && !EntryFile().IsMatch(name)
                    ? $"{name} foi criado na raiz de {app}{source}/, onde fica só o ponto de entrada. O App e as rotas vão para {app}{SourceLayoutRules.AppFolder}/; o resto, para a feature ou para shared."
                    : null;
            if (problem is not null && misplaced++ < MaxPerRule) Add(ReviewRules.TestMisplaced, path, problem, "source-layout-misplaced");

            if (!unit && SourceLayoutRules.WorkRoundIn(stem, isTest) is { } word && named++ < MaxPerRule)
                Add(ReviewRules.FileNamedAfterWork, path, $"O nome {name} traz \"{word}\", que é uma rodada de trabalho ou tarefa, não o que o arquivo é. {(isTest ? "Leve cada caso para o teste da unidade que ele confere." : "Dê o nome do assunto.")}", "source-layout-named");

            if (file.Status != FileStatuses.Renamed && file.AddedLines.Count() > SourceLayoutRules.MaxLinesPerNewFile && oversized++ < MaxPerRule)
                Add(ReviewRules.OversizedNewFile, path, $"{name} nasce com {file.AddedLines.Count()} linhas (acima de {SourceLayoutRules.MaxLinesPerNewFile}). " +
                    (isTest ? "Divida os casos pelas unidades: cada componente, hook e serviço com o próprio teste." : "Separe as responsabilidades em componentes, hooks ou funções, cada um no próprio arquivo."), "source-layout-oversized");
        }

        void Add(string rule, string path, string message, string key) => drafts.Add(new(rule, path, null, path, EvidenceRelations.ChangedFile, null, message, key));
    }

    private static bool IsInterface(string app, CodeStructure structure, IProjectFiles files, HashSet<string> changed)
    {
        var features = app + structure.FeaturesFolder.Trim('/');
        var entry = $"{app}{structure.SourceRoot.Trim('/')}/main.tsx";
        return files.DirectoryExists(features) || files.FileExists(entry) || changed.Contains(entry) || changed.Any(path => path.StartsWith(features + "/", StringComparison.Ordinal));
    }

    // A unidade de "x.a11y.test.tsx" é x.a11y ou x, na mesma pasta.
    private static bool HasUnit(string folder, string stem, IProjectFiles files, HashSet<string> changed)
    {
        for (var name = stem; name.Length > 0; name = name.LastIndexOf('.') is var dot and > 0 ? name[..dot] : "")
            if (UnitExtensions.Any(extension => changed.Contains(folder + name + extension) || files.FileExists(folder + name + extension))) return true;
        return false;
    }
}
