using System.Text.RegularExpressions;
using Mariliz.Application.Design;
using Mariliz.Application.Quality.Git;

namespace Mariliz.Application.Quality;

/// <summary>
/// O juiz do formato da interface: compara as telas criadas na alteração com o padrão que o desenho decidiu para o recurso (<see cref="InterfaceLayout"/>).
/// Heurístico, como os outros do juiz de interface: lê o nome do arquivo e as linhas acrescentadas, não a tela renderizada; pede conferência e nunca bloqueia sozinho.
/// Só olha telas novas: reescrever uma tela antiga não a joga contra uma decisão que veio depois dela.
/// </summary>
internal static partial class LayoutDetectors
{
    [GeneratedRegex(@"(^|[-_/.])(new|create|novo|nova|criar|edit|editar|form|formulario|cadastro|cadastrar)([-_/.]|$)")]
    private static partial Regex FormName();

    [GeneratedRegex(@"(^|[-_/.])(list|lista|listagem|index|table|tabela)([-_/.]|$)|(^|/)(page|[a-z0-9-]+-page)\.(tsx|jsx)$")]
    private static partial Regex ListName();

    [GeneratedRegex(@"/(pages|routes|views|screens|app)/|(^|/)[a-z0-9-]*-?page\.(tsx|jsx)$", RegexOptions.IgnoreCase)]
    private static partial Regex PageLocation();

    [GeneratedRegex(@"<(Drawer|Modal|Dialog)[\s>/]")]
    private static partial Regex Overlay();

    [GeneratedRegex(@"FormProvider|<form[\s>]|TextFormField|SelectFormField|<TextField[\s>]")]
    private static partial Regex FormMarkup();

    [GeneratedRegex(@"<(DataTable|DataGrid|TableComponent|table)[\s>/]")]
    private static partial Regex ListMarkup();

    [GeneratedRegex(@"filter|filtro|search|busca|buscar|FilterBar", RegexOptions.IgnoreCase)]
    private static partial Regex FilterMarker();

    [GeneratedRegex(@"paginat|pagina|setPage|rowsPerPage|pageSize|\bpage\b", RegexOptions.IgnoreCase)]
    private static partial Regex PagingMarker();

    [GeneratedRegex(@"\b(delete|remove|excluir|apagar)\w*\s*\(|\buseDelete\w*|\bon(Delete|Remove|Excluir)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DeleteCall();

    [GeneratedRegex(@"<(Modal|Dialog|ConfirmDialog)[\s>/]|\bconfirm\w*\s*\(|window\.confirm|Confirm", RegexOptions.IgnoreCase)]
    private static partial Regex Confirmation();

    public static void Run(ChangeSet changes, InterfaceLayout layout, List<FindingDraft> drafts)
    {
        foreach (var file in changes.Files.Where(file => file.Analyzable && file.Status is FileStatuses.Added or FileStatuses.Untracked
                                                         && InterfaceDetectors.IsScreenFile(file.Path) && !InterfaceDetectors.IsEntry(file.Path) && InterfaceDetectors.HasMarkup(file)))
        {
            var path = file.Path.Replace('\\', '/').ToLowerInvariant();
            if (Of(layout, path) is not { } resource) continue;
            var lines = file.AddedLines.Where(line => !InterfaceDetectors.IsComment(line.Text)).Select(line => line.Text).ToList();
            var text = string.Join('\n', lines);
            var isForm = FormName().IsMatch(path);
            var overlay = Overlay().IsMatch(text);

            if (isForm && PageLocation().IsMatch(path) && !overlay && (resource.Create ?? resource.Edit) is { } decided and not InteractionPatterns.Page)
            {
                drafts.Add(new(ReviewRules.UiOffDecidedPattern, file.Path, null, file.Path, EvidenceRelations.ChangedFile, null,
                    $"O formulário de {resource.Name} foi criado como página própria, e o desenho decidiu {InteractionPatterns.Label(decided).ToLowerInvariant()} ({resource.Why}). " +
                    "Se a tela precisa ser página (campos demais, abas, fluxo longo), registre a decisão no desenho em vez de seguir sem justificativa.", "ui-form-as-page"));
                continue;
            }
            if (!isForm && overlay && FormMarkup().IsMatch(text) && (resource.Create ?? resource.Edit) == InteractionPatterns.Page)
            {
                drafts.Add(new(ReviewRules.UiOffDecidedPattern, file.Path, null, file.Path, EvidenceRelations.ChangedFile, null,
                    $"O formulário de {resource.Name} foi montado numa gaveta ou janela, e o desenho decidiu página própria ({resource.Why}). Registre a mudança no desenho ou use a página.",
                    "ui-form-as-overlay"));
                continue;
            }
            if (resource.ConfirmDelete && DeleteCall().IsMatch(text) && !Confirmation().IsMatch(text))
            {
                drafts.Add(new(ReviewRules.UiOffDecidedPattern, file.Path, null, file.Path, EvidenceRelations.ChangedFile, null,
                    $"A tela de {resource.Name} apaga sem pedir confirmação: o padrão decidido é uma janela de confirmação, com a ação visível só a quem tem a permissão.", "ui-delete-without-confirmation"));
                continue;
            }
            if (!isForm && ListName().IsMatch(path) && ListMarkup().IsMatch(text))
            {
                var missing = new List<string>();
                if (resource.FilterForm != FilterForms.None && !FilterMarker().IsMatch(text)) missing.Add($"formulário de filtros ({(resource.FilterForm == FilterForms.Drawer ? "busca e gaveta de mais filtros" : "na barra acima da lista")})");
                if (resource.Paginated && !PagingMarker().IsMatch(text)) missing.Add("paginação");
                if (missing.Count > 0)
                    drafts.Add(new(ReviewRules.UiListWithoutDecidedParts, file.Path, null, file.Path, EvidenceRelations.ChangedFile, null,
                        $"A lista de {resource.Name} não traz {string.Join(" nem ", missing)}, que o desenho decidiu para ela. Estados de carga, vazio e erro seguem o catálogo (REF-R10).", "ui-list-parts"));
            }
        }
    }

    // O recurso do desenho que o caminho do arquivo cita (pasta ou nome); o mais específico vence.
    private static ResourceLayout? Of(InterfaceLayout layout, string path)
    {
        var slug = Slugs.Of(path);
        return layout.Resources.Where(resource => resource.Slug.Length >= 3 && slug.Contains(Root(resource.Slug), StringComparison.Ordinal))
            .OrderByDescending(resource => resource.Slug.Length).FirstOrDefault();
    }

    private static string Root(string slug) => slug.EndsWith('s') && slug.Length > 4 ? slug[..^1] : slug;
}
