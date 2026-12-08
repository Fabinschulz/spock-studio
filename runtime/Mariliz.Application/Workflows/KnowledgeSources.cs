using System.Text.Json.Nodes;
using Mariliz.Application.Harness;
using Mariliz.Application.Integrations;
using Mariliz.Application.Management;
using Mariliz.Application.Ports;
using Mariliz.Core.Policy;
using Mariliz.Core.Text;

namespace Mariliz.Application.Workflows;

// O texto só vai quando mudou e cabe no orçamento desta execução: o resto entra nas próximas, então o índice converge sem reenviar o projeto inteiro. A tela de conhecimento usa a mesma avaliação, então o que ela mostra é o que o índice recebe.
internal static class KnowledgeSources
{
    // O teto fica abaixo do da listagem de pastas do motor (20 mil entradas): assim quem corta é o índice, que diz na tela o que ficou
    // de fora, e não a listagem, que para sem avisar. Acima de InlineFiles quem lê o projeto é só a atualização em segundo plano: a
    // execução deixa de pagar essa leitura no orçamento dela.
    public const int MaxFiles = 10_000;
    public const int InlineFiles = 2_000;
    // O arquivo entra inteiro. O teto só segura o arquivo fora do comum (dado gerado, log versionado): acima dele entra o começo, e a
    // tela de conhecimento diz quais foram cortados.
    public const int MaxChars = 400_000;
    public const int MaxTextChars = 1_500_000;

    private static readonly HashSet<string> BlockedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".ico", ".svg", ".exe", ".dll", ".pdb", ".so", ".dylib", ".zip", ".gz", ".tar",
        ".woff", ".woff2", ".ttf", ".pdf", ".bin", ".pem", ".key", ".p12", ".pfx", ".jks", ".keystore", ".map", ".lock", ".sqlite", ".db"
    };

    private static readonly HashSet<string> BlockedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".gitignore", "package-lock.json", "pnpm-lock.yaml", "yarn.lock", "packages.lock.json", "poetry.lock", "Cargo.lock", "composer.lock"
    };

    // O conhecimento que o Spock grava no repositório chega ao contexto só pelo registro (@knowledge/), depois de aprovado: o
    // arquivo da pasta não entra no índice como se fosse texto do projeto. O gabarito da busca também fica de fora: ele traz as
    // perguntas da medição, e no índice cada pergunta casaria com o próprio gabarito.
    private static readonly IgnorePatterns BlockedPatterns = IgnorePatterns.Parse(
    [
        ".env", ".env.*", "id_rsa*", "id_ed25519*", "id_ecdsa*", "credentials.*", "secrets.*", "*.min.js", "*.min.css",
        "node_modules/", "bin/", "obj/", "dist/", "build/", "target/", ".git/", ".venv/", "venv/", "__pycache__/", ".next/",
        .. HarnessNaming.All.Select(naming => naming.KnowledgeFolder + "/"),
        .. HarnessNaming.All.Select(naming => naming.SearchEvals)
    ]);

    /// <param name="Links">Arestas do documento para outros (tipo: violates, changes, anchors, includes; alvo: caminho cru). Só viajam junto com o texto: o hash já muda quando elas mudam.</param>
    public sealed record Source(string Path, string Hash, string? Text, IReadOnlyDictionary<string, IReadOnlyList<string>>? Links = null)
    {
        public JsonObject ToWire()
        {
            var item = new JsonObject { ["path"] = Path, ["hash"] = Hash };
            if (Text is null) return item;
            item["text"] = Text;
            foreach (var (kind, targets) in Links ?? new Dictionary<string, IReadOnlyList<string>>())
                if (targets.Count > 0) item[kind] = new JsonArray([.. targets.Take(MaxLinkTargets).Select(target => (JsonNode)JsonValue.Create(target)!)]);
            return item;
        }
    }

    // O mesmo teto do índice (SYNC_MAX_TOUCHES).
    public const int MaxLinkTargets = 200;

    /// <summary>Uma lista de arestas de um tipo para os arquivos dados: sem os de nome bloqueado (credencial, binário, dependência), sem repetição e no teto do índice. Nulo quando não sobra nenhum.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>>? Link(string kind, IEnumerable<string> targets)
    {
        var kept = targets.Where(path => path.Length is > 0 and <= 500 && !path.Contains('\\') && !path.Split('/').Contains("..") && !BlockedByName(path) && !SecretScanner.ContainsSecret(path)).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).Take(MaxLinkTargets).ToList();
        return kept.Count == 0 ? null : new Dictionary<string, IReadOnlyList<string>> { [kind] = kept };
    }

    public enum Exclusion
    {
        None,
        Blocked,
        Gitignored,
        Excluded,
        NotIncluded,
        OverLimit,
        Empty,
        Secret
    }

    /// <param name="Cut">O arquivo passa de <see cref="MaxChars"/>: o texto e o hash são só do começo.</param>
    public sealed record Evaluated(string Path, Exclusion Reason, string? Text, string? Hash, bool Cut = false);

    /// <summary>O que uma leitura anterior já sabe dos arquivos do projeto, para a seguinte não reler o que não mudou.</summary>
    /// <param name="Hashes">Arquivos aceitos naquela leitura, com o hash.</param>
    /// <param name="Withheld">Arquivos que as regras de caminho aceitam e o conteúdo tirou (vazio, binário ou possível segredo).</param>
    /// <param name="Unchanged">Verdadeiro quando o conteúdo do caminho é o mesmo daquela leitura. Na dúvida, falso: o arquivo é relido.</param>
    /// <param name="Analysis">Os documentos da análise de arquitetura daquela leitura. Só valem se nenhum arquivo mudou.</param>
    public sealed record Known(
        IReadOnlyDictionary<string, string> Hashes,
        IReadOnlySet<string> Withheld,
        Func<string, bool> Unchanged,
        IReadOnlyList<Source>? Analysis = null);

    public sealed record FileScan(IReadOnlyDictionary<string, string> Hashes, IReadOnlySet<string> Withheld)
    {
        public bool SameAs(Known known) =>
            Hashes.Count == known.Hashes.Count && Withheld.SetEquals(known.Withheld)
            && Hashes.All(file => known.Hashes.TryGetValue(file.Key, out var hash) && hash == file.Value);
    }

    // A lista de uma rodada: o texto só vai para o que o índice ainda não tem, até o orçamento da rodada.
    public sealed class Batch(IReadOnlyDictionary<string, string> indexed)
    {
        private readonly List<Source> _sources = [];
        private int _budget = MaxTextChars;

        public IReadOnlyList<Source> Sources => _sources;

        public bool Missing(string path, string hash) => !indexed.TryGetValue(path, out var previous) || previous != hash;

        public bool Add(string path, string hash, string? text, IReadOnlyDictionary<string, IReadOnlyList<string>>? links = null)
        {
            var send = text is not null && Missing(path, hash) && text.Length <= _budget;
            if (send) _budget -= text!.Length;
            _sources.Add(new Source(path, hash, send ? text : null, send ? links : null));
            return send;
        }
    }

    public static (IReadOnlyList<string> Include, IReadOnlyList<string> Exclude) DeclaredRules(IProjectFiles files)
    {
        var declared = DeclaredConfig.TryRead(files).Config?.Knowledge;
        return (declared?.Include ?? [], declared?.Exclude ?? []);
    }

    public static IReadOnlyList<Source> Select(IProjectFiles files, IReadOnlyDictionary<string, string> indexed, IEnumerable<ExternalDocument>? external = null,
        IEnumerable<MemoryDocument>? memory = null)
    {
        var batch = new Batch(indexed);
        AddFiles(batch, files);
        foreach (var document in external ?? []) batch.Add(document.Path, document.Hash, document.Text, Link("changes", document.Files));
        foreach (var document in memory ?? []) batch.Add(document.Path, document.Hash, document.Text);
        return batch.Sources;
    }

    /// <summary>
    /// Põe os arquivos do projeto na lista. Com <paramref name="known"/>, o arquivo que não mudou entra pelo hash que já se conhece,
    /// sem ser lido; o texto dele só é lido se o índice ainda não tem essa versão.
    /// </summary>
    public static FileScan AddFiles(Batch batch, IProjectFiles files, Known? known = null)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        var withheld = new HashSet<string>(StringComparer.Ordinal);
        // Um texto relido que não coube encerra as releituras da rodada: os seguintes seriam lidos só para ficar de fora também.
        var reading = true;
        foreach (var (path, reason) in Paths(files))
        {
            if (reason != Exclusion.None) continue;
            if (known is not null && known.Unchanged(path))
            {
                if (known.Withheld.Contains(path))
                {
                    withheld.Add(path);
                    continue;
                }
                if (known.Hashes.TryGetValue(path, out var hash) && (!reading || !batch.Missing(path, hash)))
                {
                    hashes[path] = hash;
                    batch.Add(path, hash, null);
                    continue;
                }
            }

            var file = ByContent(files, path);
            if (file.Reason != Exclusion.None)
            {
                withheld.Add(path);
                continue;
            }
            hashes[path] = file.Hash!;
            if (!batch.Add(path, file.Hash!, file.Text) && batch.Missing(path, file.Hash!) && known is not null) reading = false;
        }
        return new FileScan(hashes, withheld);
    }

    // Na ordem em que o índice recebe (documentação primeiro). Só lê o texto do que passou pelas regras de caminho.
    public static IEnumerable<Evaluated> Evaluate(IProjectFiles files) =>
        Paths(files).Select(item => item.Reason == Exclusion.None ? ByContent(files, item.Path) : new Evaluated(item.Path, item.Reason, null, null));

    // O que as regras de caminho e o limite de arquivos decidem, sem abrir arquivo nenhum além dos dois que trazem as regras.
    private static IEnumerable<(string Path, Exclusion Reason)> Paths(IProjectFiles files)
    {
        var rules = Rules.Read(files);
        var allowed = 0;
        foreach (var path in files.EnumerateFiles("").OrderBy(Rank).ThenBy(IsTest).ThenBy(path => path, StringComparer.Ordinal))
        {
            var byPath = ByPath(path, rules);
            if (byPath != Exclusion.None)
            {
                yield return (path, byPath);
                continue;
            }
            if (allowed >= MaxFiles)
            {
                yield return (path, Exclusion.OverLimit);
                continue;
            }
            allowed++;
            yield return (path, Exclusion.None);
        }
    }

    /// <summary>
    /// O projeto tem mais arquivos permitidos pelas regras de caminho do que uma execução lê sozinha. Não abre arquivo além dos dois
    /// que trazem as regras, e para de contar assim que passa.
    /// </summary>
    public static bool Large(IProjectFiles files)
    {
        var rules = Rules.Read(files);
        var allowed = 0;
        foreach (var path in files.EnumerateFiles(""))
            if (ByPath(path, rules) == Exclusion.None && ++allowed > InlineFiles) return true;
        return false;
    }

    // Os mesmos critérios só para os caminhos pedidos: conferir um punhado de trechos não relê o projeto inteiro. Não conta o
    // limite de arquivos, que depende da ordem do projeto todo. Um arquivo que não existe mais sai como vazio.
    public static IReadOnlyList<Evaluated> EvaluatePaths(IProjectFiles files, IEnumerable<string> paths)
    {
        var rules = Rules.Read(files);
        return paths.Distinct(StringComparer.Ordinal)
            .Select(path => ByPath(path, rules) is var byPath && byPath != Exclusion.None ? new Evaluated(path, byPath, null, null) : ByContent(files, path))
            .ToList();
    }

    private sealed record Rules(IgnorePatterns Ignored, IgnorePatterns Include, IgnorePatterns Exclude)
    {
        public static Rules Read(IProjectFiles files)
        {
            var (include, exclude) = DeclaredRules(files);
            return new(IgnorePatterns.Parse((files.ReadText(".gitignore") ?? "").Split('\n')), IgnorePatterns.Parse(include), IgnorePatterns.Parse(exclude));
        }
    }

    private static Evaluated ByContent(IProjectFiles files, string path)
    {
        var text = files.ReadText(path);
        if (string.IsNullOrWhiteSpace(text) || text.Contains('\0')) return new Evaluated(path, Exclusion.Empty, null, null);
        var cut = text.Length > MaxChars;
        // O corte não pode partir um par substituto: a metade solta viraria outro caractere ao gravar.
        if (cut) text = text[..(char.IsHighSurrogate(text[MaxChars - 1]) ? MaxChars - 1 : MaxChars)];
        if (SecretScanner.ContainsSecret(text)) return new Evaluated(path, Exclusion.Secret, null, null);
        return new Evaluated(path, Exclusion.None, text, Hashing.Sha256(text), cut);
    }

    /// <summary>O nome do arquivo (ou o caminho) está entre os que nunca entram no índice: chave, credencial, binário. Só pelo nome, sem abrir nada.</summary>
    public static bool BlockedByName(string path)
    {
        var name = path.Split('/')[^1];
        return BlockedNames.Contains(name) || BlockedExtensions.Contains(System.IO.Path.GetExtension(name)) || BlockedPatterns.Matches(path);
    }

    // Documentos que o motor monta (decisões, fontes externas, referências, análise, commits): nunca são arquivos do projeto.
    public static bool EngineDocument(string path) =>
        path.StartsWith(ExternalKnowledge.Prefix, StringComparison.Ordinal) || path.StartsWith(DecisionMemory.Prefix, StringComparison.Ordinal)
        || path.StartsWith(ActivityDocuments.Prefix, StringComparison.Ordinal)
        || path.StartsWith(OrganizationReferences.Prefix, StringComparison.Ordinal)
        || path.StartsWith(Registry.ApprovedKnowledgeMemory.Prefix, StringComparison.Ordinal)
        || path.StartsWith(Registry.SharedKnowledgeMemory.Prefix, StringComparison.Ordinal)
        || path.StartsWith(Analysis.ArchitectureAnalysisDocuments.Prefix, StringComparison.Ordinal)
        || SpockWorkMemory.IsWork(path);

    private static Exclusion ByPath(string path, Rules rules)
    {
        var (ignored, include, exclude) = (rules.Ignored, rules.Include, rules.Exclude);
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\\') || path.Split('/').Contains("..")) return Exclusion.Blocked;
        // O prefixo das fontes externas é só do motor: um arquivo do projeto com esse nome não se passa por dado de terceiros.
        if (EngineDocument(path)) return Exclusion.Blocked;
        var name = path.Split('/')[^1];
        if (BlockedNames.Contains(name) || BlockedExtensions.Contains(System.IO.Path.GetExtension(name)) || BlockedPatterns.Matches(path))
            return Exclusion.Blocked;
        if (ignored.Matches(path)) return Exclusion.Gitignored;
        if (exclude.Matches(path)) return Exclusion.Excluded;
        return include.IsEmpty || include.Matches(path) ? Exclusion.None : Exclusion.NotIncluded;
    }

    // No mesmo tipo, o código vem antes dos testes dele: em ordem alfabética, scripts/*.test.* passava na frente de src/ e o
    // limite de arquivos cortava o código-fonte.
    internal static bool IsTest(string path)
    {
        var name = path.Split('/')[^1];
        return name.Contains(".test.", StringComparison.OrdinalIgnoreCase) || name.Contains(".spec.", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("Tests.cs", StringComparison.Ordinal) || name.StartsWith("test_", StringComparison.Ordinal)
            || path.Split('/').SkipLast(1).Any(dir => dir is "test" or "tests" or "__tests__");
    }

    private static int Rank(string path)
    {
        var extension = System.IO.Path.GetExtension(path);
        return extension.ToLowerInvariant() switch
        {
            ".md" => 0,
            ".cs" => 1,
            // .cjs/.mjs/.cts/.mts são código como .js/.ts: no fim da fila, o limite de arquivos os cortava antes de configuração.
            ".ts" or ".tsx" or ".js" or ".jsx" or ".cjs" or ".mjs" or ".cts" or ".mts" or ".py" => 2,
            ".json" or ".yml" or ".yaml" => 3,
            _ => 4
        };
    }
}
