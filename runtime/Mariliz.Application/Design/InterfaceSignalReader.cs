using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Mariliz.Application.Discovery;
using Mariliz.Application.Harness;
using Mariliz.Application.Ideas;
using Mariliz.Application.Ports;
using static Mariliz.Application.Ideas.IdeaChecks;

namespace Mariliz.Application.Design;

/// <summary>
/// Lê os artefatos que o Spock já tem do projeto (especificação, arquitetura, backlog, escopo, contrato da API e o código que existe) e devolve os
/// sinais objetivos do escopo de interface. O texto dá estimativas (marcadas como premissa); o contrato da API e o código dão números.
/// </summary>
internal static partial class InterfaceSignalReader
{
    private const int MaxContractCharacters = 2_000_000;

    // O Spock grava a própria análise na arquitetura ("Formato da interface"); relê-la daria o que ele mesmo escreveu ("área pública", "SEO") como se fosse o escopo.
    private const string OwnSection = "Formato da interface";

    [GeneratedRegex(@"\b(login|autentic\w*|senha|permiss\w*|pap[eé]is|perfis? de acesso|acesso restrito|restrito|usu[aá]rio logado|administrador\w*|sess[aã]o)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AuthWords();

    // Palavras que só existem num conteúdo aberto ao público. "Catálogo" não está aqui: num painel de loja ou de integração é o cadastro de produtos.
    [GeneratedRegex(@"\b(p[uú]blic[oa]s?|visitantes?|sem login|sem cadastro|site institucional|landing|blog|seo|buscadores?|vitrine)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PublicWords();

    [GeneratedRegex(@"\b(vue|nuxt)(\.?js)?\b", RegexOptions.IgnoreCase)]
    private static partial Regex VueWords();

    // "Catálogo" sozinho é ambíguo: só conta como sinal público quando nada diz que o painel é interno e o contrato não exige chave em tudo.
    [GeneratedRegex(@"\bcat[aá]logos?\b", RegexOptions.IgnoreCase)]
    private static partial Regex CatalogWords();

    // O que diz que a interface é de uso interno.
    [GeneratedRegex(@"\b(uso interno|backoffice|back-office|painel (administrativo|interno|de administra\w*)|chave de administra\w*|restrit[oa]s? (a|aos|à|às)\b|equipe interna|somente (a )?equipe|apenas (a )?equipe|administra[cç][aã]o da (plataforma|equipe))", RegexOptions.IgnoreCase)]
    private static partial Regex InternalWords();

    // Mencionar o público para negá-lo ("não há SSR nem SEO", "sem área pública") ou falar da API pública de outro sistema não é conteúdo público desta interface.
    [GeneratedRegex(@"\b(n[aã]o|nem|sem|nenhum\w*|nunca|jamais)\b[^.\n;:]{0,40}?\b(p[uú]blic[oa]s?|visitantes?|seo|buscadores?|landing|blog|vitrine|site institucional)\b|\b(api|apis|endpoints?|rotas?|webhooks?|documenta[cç][aã]o|dados|reposit[oó]rios?)\s+p[uú]blic\w*", RegexOptions.IgnoreCase)]
    private static partial Regex PublicNegation();

    [GeneratedRegex(@"p[uú]blico[- ]alvo", RegexOptions.IgnoreCase)]
    private static partial Regex TargetAudience();

    [GeneratedRegex(@"tempo real|websocket|\bsse\b|ao vivo|streaming|push", RegexOptions.IgnoreCase)]
    private static partial Regex RealtimeWords();

    [GeneratedRegex(@"\b(tela|p[aá]gina|listar|lista|cadastr\w*|formul[aá]rio|painel|visualiz\w*|dashboard|filtr\w*|detalh\w*|editar|consult\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ScreenWords();

    [GeneratedRegex(@"\b(cri(ar|e|a|ado|ada)|cadastr\w*|registr\w*|adicion\w*|inclu\w*|nov[oa]s?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex CreateWords();

    [GeneratedRegex(@"\b(edit\w*|alter\w*|atualiz\w*|modific\w*|corrig\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UpdateWords();

    [GeneratedRegex(@"\b(exclu\w*|remov\w*|apag\w*|delet\w*|cancel\w*|arquiv\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DeleteWords();

    [GeneratedRegex(@"\b(list\w*|consult\w*|pesquis\w*|busc\w*|filtr\w*|acompanh\w*|exib\w*|mostr\w*|visualiz\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ListWords();

    // O texto diz que a tela só lê: sem criar, editar nem apagar, mesmo que a frase cite "cancelar" ou "novo" (o recusado, o novo pedido) sem ser uma operação da tela.
    [GeneratedRegex(@"somente leitura|s[oó] leitura|apenas (consult\w*|leitura|visualiz\w*|list\w*)|\bsem (criar|editar|apagar|excluir|cadastr\w*)|n[aã]o (cria|edita|apaga|exclui|cadastra)\w*", RegexOptions.IgnoreCase)]
    private static partial Regex ReadOnlyWords();

    [GeneratedRegex(@"\b(detalh\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DetailWords();

    [GeneratedRegex(@"\b(filtr\w*|busc\w*|pesquis\w*|ordenar|ordena[cç][aã]o)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FilterWords();

    [GeneratedRegex(@"\b(status|situa[cç][aã]o|data|per[ií]odo|nome|categoria|tipo|cliente|valor|respons[aá]vel|prioridade|etiqueta|tag|cidade|local)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FilterDimensions();

    [GeneratedRegex(@"pagina[cç]|paginad", RegexOptions.IgnoreCase)]
    private static partial Regex PagingWords();

    [GeneratedRegex(@"perfil|profile|conta|account|configura|settings|prefer", RegexOptions.IgnoreCase)]
    private static partial Regex SingletonName();

    // O que a arquitetura lista como componente ou dado e não é uma tela do usuário.
    [GeneratedRegex(@"\b(api|frontend|backend|painel|web|app|banco|database|fila|cache|servi[cç]o|gateway|autentica\w*|auth|log\w*|monitor\w*|infra\w*|front|back|interface|aplica[cç][aã]o|integra\w*|notifica\w*|e-?mail)\b", RegexOptions.IgnoreCase)]
    private static partial Regex InfrastructureName();

    public static InterfaceSignals FromDesign(IdeaArtifacts artifacts, string? contract = null, ExistingInterface? existing = null, bool? ssrFromCode = null)
    {
        var spec = artifacts.Specification ?? new JsonObject();
        var architecture = artifacts.Architecture ?? new JsonObject();
        var sentences = new List<string> { artifacts.Idea, Text(spec, "title"), Text(spec, "problem") };
        sentences.AddRange(Strings(spec, "goals"));
        sentences.AddRange(Strings(spec, "users"));
        sentences.AddRange(Objects(spec, "requirements").Select(item => Text(item, "text")));
        sentences.AddRange(Objects(spec, "nonFunctional").Select(item => Text(item, "text")));
        sentences.Add(Text(architecture, "summary"));

        var epics = new List<(string Title, IReadOnlyList<string> Sentences)>();
        foreach (var epic in Objects(artifacts.Backlog ?? new JsonObject(), "epics"))
        {
            var epicSentences = new List<string> { Text(epic, "title") };
            foreach (var story in Objects(epic, "stories"))
            {
                epicSentences.Add(Text(story, "title"));
                epicSentences.AddRange(Strings(story, "acceptance"));
            }
            epics.Add((Text(epic, "title"), epicSentences));
            sentences.AddRange(epicSentences);
        }

        var candidates = new List<string>();
        candidates.AddRange(Strings(architecture, "data").Select(EntityName));
        candidates.AddRange(Objects(architecture, "components").Select(component => Text(component, "name")));
        var ssr = ssrFromCode ?? Objects(architecture, "stack").Any(item => ScopeChecks.IsFrontendToCreate(item) && Technologies.Named(Text(item, "choice"))?.Id == Technologies.Nextjs.Id);
        var screens = epics.SelectMany(epic => epic.Sentences.Skip(1)).Count(sentence => ScreenWords().IsMatch(sentence));
        var vue = Objects(architecture, "stack").Any(item => ScopeChecks.IsFrontendToCreate(item) && VueWords().IsMatch(Text(item, "choice")));
        return Build(new DesignText(sentences, candidates, epics, Strings(spec, "users").Count, ssr, screens, vue ? UiFrameworks.Vue : null), artifacts.Scope, contract, existing);
    }

    /// <summary>Sem o desenho em memória (tarefa que chega a um projeto): lê o que a aprovação gravou, o contrato que estiver numa pasta do projeto e o código.</summary>
    public static InterfaceSignals FromProject(IProjectFiles files)
    {
        var naming = files.Naming();
        var sentences = new List<string>();
        var candidates = new List<string>();
        var epics = new List<(string Title, IReadOnlyList<string> Sentences)>();
        var users = 0;
        foreach (var path in IdeaDocuments.Files(naming))
        {
            var text = files.ReadText(path);
            if (text is null) continue;
            var heading = "";
            var skipping = false;
            (string Title, List<string> Sentences)? epic = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    if (epic is { } closed) epics.Add((closed.Title, closed.Sentences));
                    epic = null;
                    heading = line[3..].Trim();
                    skipping = heading == OwnSection;
                    if (path.EndsWith(IdeaDocuments.BacklogName, StringComparison.Ordinal)) epic = (heading, [heading]);
                    continue;
                }
                if (skipping) continue;
                var bullet = line.TrimStart('-', '*', ' ', '\t').Replace("**", "");
                sentences.Add(bullet);
                epic?.Sentences.Add(bullet);
                if (path.EndsWith(IdeaDocuments.ArchitectureName, StringComparison.Ordinal) && heading is "Dados" or "Componentes" && line.StartsWith('-'))
                    candidates.Add(heading == "Dados" ? EntityName(bullet) : ComponentName(bullet));
                if (path.EndsWith(IdeaDocuments.SpecificationName, StringComparison.Ordinal) && heading == "Usuários" && line.StartsWith('-')) users++;
            }
            if (epic is { } last) epics.Add((last.Title, last.Sentences));
        }

        var scope = ProjectScope.Parse(JsonNode.Parse(files.ReadText(IdeaDocuments.ScopeFile(naming)) ?? "null")).Scope;
        var existing = Existing(files);
        var ssr = files.ReadText("package.json")?.Contains("\"next\"", StringComparison.Ordinal) == true
                  || files.ReadText("frontend/package.json")?.Contains("\"next\"", StringComparison.Ordinal) == true;
        var screens = epics.SelectMany(epic => epic.Sentences.Skip(1)).Count(sentence => ScreenWords().IsMatch(sentence));
        var vue = new[] { "package.json", "frontend/package.json" }.Any(path => files.ReadText(path)?.Contains("\"vue\"", StringComparison.Ordinal) == true);
        return Build(new DesignText(sentences, candidates, epics, users, ssr, screens, vue ? UiFrameworks.Vue : null), scope, FindContract(files), existing);
    }

    private sealed record DesignText(IReadOnlyList<string> Sentences, IReadOnlyList<string> Candidates, IReadOnlyList<(string Title, IReadOnlyList<string> Sentences)> Epics,
        int Roles, bool Ssr, int PlannedScreens, string? Framework = null);

    private static InterfaceSignals Build(DesignText text, ProjectScope? scope, string? contract, ExistingInterface? existing)
    {
        var corpus = string.Join('\n', text.Sentences);
        var surface = OpenApiSurface.Read(contract);
        var authenticated = AuthWords().IsMatch(corpus) || scope?.ExistingApi?.Auth is { Kind: not "none" };
        var contractExpected = scope?.ExistingApi is { } api && (api.Kind == "openapi" || Regex.IsMatch(api.Location, @"openapi|swagger", RegexOptions.IgnoreCase));
        if (surface is { Authenticated: true }) authenticated = true;
        var publicContent = PublicContent(corpus, authenticated);

        var resources = surface is { Resources.Count: > 0 } ? surface.Resources.ToList() : FromText(text);
        resources = [.. resources.Select(resource => resource with
        {
            Area = resource.Area ?? AreaOf(resource, text.Epics),
            // O contrato nomeia por identificador: o nome de tela vem do que o projeto já escreve, quando escreve.
            Label = resource.Label ?? (resource.Source == SignalSources.Contract ? ResourceLabels.FromText(resource.Name, text.Sentences) : null)
        })];
        var areaNames = text.Epics.Where(epic => epic.Sentences.Skip(1).Any(sentence => ScreenWords().IsMatch(sentence))).Select(epic => epic.Title).Where(title => title.Length > 0).ToList();
        return new InterfaceSignals(resources, areaNames, text.Roles, authenticated, publicContent, RealtimeWords().IsMatch(corpus), surface is not null, contractExpected, text.Ssr,
            text.PlannedScreens, existing, surface?.Integrations, text.Framework);
    }

    // Duas palavras mudam de lado conforme o resto do escopo: "público" negado não conta, e "catálogo" só conta quando nada diz que o acesso é restrito (login, chave, uso interno).
    private static bool PublicContent(string corpus, bool authenticated)
    {
        var text = PublicNegation().Replace(TargetAudience().Replace(corpus, ""), " ");
        if (PublicWords().IsMatch(text)) return true;
        return CatalogWords().IsMatch(text) && !authenticated && !InternalWords().IsMatch(text);
    }

    private static List<ResourceSignal> FromText(DesignText text)
    {
        var resources = new List<ResourceSignal>();
        foreach (var name in text.Candidates.Where(name => name.Length >= 3 && !InfrastructureName().IsMatch(name)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var stem = Stem(name);
            if (stem.Length < 3 || resources.Any(resource => Stem(resource.Name) == stem)) continue;
            var mentions = text.Sentences.Where(sentence => Slugs.Of(sentence).Contains(stem, StringComparison.Ordinal)).ToList();
            var readOnly = mentions.Any(sentence => ReadOnlyWords().IsMatch(sentence));
            var create = !readOnly && mentions.Any(sentence => CreateWords().IsMatch(sentence));
            var update = !readOnly && mentions.Any(sentence => UpdateWords().IsMatch(sentence));
            var delete = !readOnly && mentions.Any(sentence => DeleteWords().IsMatch(sentence));
            var list = mentions.Any(sentence => ListWords().IsMatch(sentence));
            var detail = mentions.Any(sentence => DetailWords().IsMatch(sentence));
            // Uma entidade que nenhum requisito ou história usa com um verbo de tela é armazenamento, não tela.
            if (!create && !update && !delete && !list && !detail) continue;
            var filterSentences = mentions.Where(sentence => FilterWords().IsMatch(sentence)).ToList();
            var filters = filterSentences.SelectMany(sentence => FilterDimensions().Matches(sentence).Select(match => Slugs.Of(match.Value))).Distinct().Count();
            var singleton = SingletonName().IsMatch(name);
            resources.Add(new ResourceSignal(Display(name), List: !singleton, Detail: detail, Create: create && !singleton, Update: update || singleton && create, Delete: delete, Filters: filters,
                Paginated: mentions.Any(sentence => PagingWords().IsMatch(sentence)), Singleton: singleton));
        }
        return resources;
    }

    private static string? AreaOf(ResourceSignal resource, IReadOnlyList<(string Title, IReadOnlyList<string> Sentences)> epics)
    {
        var stem = Stem(resource.Name);
        if (stem.Length < 3) return null;
        return epics.Select(epic => (epic.Title, Hits: epic.Sentences.Count(sentence => Slugs.Of(sentence).Contains(stem, StringComparison.Ordinal))))
            .Where(item => item.Hits > 0).OrderByDescending(item => item.Hits).Select(item => item.Title).FirstOrDefault();
    }

    // "Pedidos (tabela orders no banco)" -> "Pedidos". Corta no primeiro separador de explicação.
    private static string EntityName(string text)
    {
        var cut = text.IndexOfAny(['(', ':', ',', ';', '\u2014', '\u2013']);
        var name = (cut > 0 ? text[..cut] : text).Trim();
        var split = Regex.Match(name, @"\s(em|no|na|para|guardad\w+|fica\w*)\s", RegexOptions.IgnoreCase);
        return (split.Success ? name[..split.Index] : name).Trim();
    }

    private static string ComponentName(string text)
    {
        var trimmed = Regex.Replace(text, @"^CMP-\d+\s*[:\-]?\s*", "");
        return EntityName(trimmed);
    }

    private static string Display(string name) => name.Length == 0 ? name : char.ToUpperInvariant(name[0]) + name[1..];

    // A raiz da palavra: sem acento, minúscula e sem o plural; "Candidaturas" e "candidatura" caem na mesma chave.
    private static string Stem(string name)
    {
        var words = Slugs.Of(name).Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return "";
        var last = words[^1];
        if (last.EndsWith("oes", StringComparison.Ordinal)) last = last[..^3] + "ao";
        else if (last.EndsWith("ais", StringComparison.Ordinal)) last = last[..^3] + "al";
        else if (last.EndsWith('s') && last.Length > 3) last = last[..^1];
        return string.Join('-', words[..^1].Append(last));
    }

    /// <summary>Os nomes que o contrato da API do projeto dá aos recursos; vazio sem contrato numa pasta do projeto.</summary>
    internal static IReadOnlyList<string> ContractResources(IProjectFiles files) =>
        OpenApiSurface.Read(FindContract(files)) is { } surface ? [.. surface.Resources.Select(resource => resource.Name)] : [];

    internal static string? FindContract(IProjectFiles files)
    {
        foreach (var directory in new[] { "", "docs", "contracts", "api", "openapi", "swagger" })
        {
            foreach (var name in new[] { "openapi.json", "openapi.yaml", "openapi.yml", "swagger.json", "swagger.yaml", "swagger.yml" })
            {
                var path = directory.Length == 0 ? name : directory + "/" + name;
                if (!files.FileExists(path)) continue;
                var text = files.ReadText(path);
                if (text is { Length: > 0 and <= MaxContractCharacters }) return text;
            }
        }
        return null;
    }

    /// <summary>As rotas e a navegação que o código do projeto já tem; nulo quando não há frontend a ler.</summary>
    public static ExistingInterface? Existing(IProjectFiles files)
    {
        var sources = files.EnumerateFiles("src").Concat(files.EnumerateFiles("frontend/src"))
            .Where(path => Regex.IsMatch(path, @"\.(tsx|jsx|ts|js)$") && !Regex.IsMatch(path, @"\.(test|spec|stories)\.|/test/|__tests__")).ToList();
        if (sources.Count == 0) return null;

        var routes = new HashSet<string>(StringComparer.Ordinal);
        string? navigation = null;
        var items = 0;
        foreach (var path in sources)
        {
            var normalized = path.Replace('\\', '/');
            var page = Regex.Match(normalized, @"(?:^|/)src/app/(.*)/page\.(tsx|jsx|ts|js)$");
            if (page.Success) routes.Add(page.Groups[1].Value);
            if (Regex.IsMatch(normalized, @"(?:^|/)src/pages/.+\.(tsx|jsx)$") && !normalized.Contains("/_", StringComparison.Ordinal)) routes.Add(normalized);
            var text = files.ReadText(path);
            if (text is null) continue;
            foreach (Match route in Regex.Matches(text, @"<Route\s[^>]*path=[""']([^""']+)[""']")) routes.Add(route.Groups[1].Value);
            if (navigation is null && Regex.IsMatch(text, @"\bAppBar\b|\bToolbar\b|\bNavbar\b|\bTopBar\b|<nav[\s>]") && Regex.IsMatch(text, @"\bhref\b|\bto=")) (navigation, items) = (NavigationKinds.TopBar, Regex.Matches(text, @"\bhref\s*[:=]|\bto=").Count);
            if (Regex.IsMatch(text, @"<Menu\b[^>]*\bitems=|\bSidebar\b|\bpermanent\b.*Drawer|variant=[""']permanent[""']")) (navigation, items) = (NavigationKinds.Sidebar, Math.Max(items, Regex.Matches(text, @"\bhref\s*:").Count));
        }
        return new ExistingInterface(routes.Count, navigation, items);
    }
}
