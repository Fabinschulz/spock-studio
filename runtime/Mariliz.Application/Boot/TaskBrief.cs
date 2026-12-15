using System.Text.RegularExpressions;

namespace Mariliz.Application.Boot;

public static class TaskKinds
{
    public const string Bugfix = "bugfix";
    public const string Feature = "feature";
    public const string Refactor = "refactor";
    public const string Investigation = "investigation";
    public const string Security = "security";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All = [Bugfix, Feature, Refactor, Investigation, Security, Other];
}

public static class TaskRisks
{
    public const string Low = "low";
    public const string Medium = "medium";
    public const string High = "high";

    public static readonly IReadOnlyList<string> All = [Low, Medium, High];
}

public static class TaskBriefWhen
{
    public const string Start = "start";
    public const string BeforeEdit = "before_edit";
    public const string BeforeDone = "before_done";

    public static readonly IReadOnlyList<string> All = [Start, BeforeEdit, BeforeDone];
}

/// <param name="Tool">A ferramenta do servidor MCP que cumpre o passo; nulo quando é uma ação que o agente faz sozinho (rodar os testes) ou que é da pessoa.</param>
/// <param name="Args">Só argumentos que o brief sabe sem copiar o pedido (intent, focus, target).</param>
public sealed record TaskBriefStep(string Id, string? Tool, string When, string Why, IReadOnlyDictionary<string, string>? Args = null);

public sealed record TaskBriefPlan(IReadOnlyList<TaskBriefStep> Steps, IReadOnlyList<string> Required, IReadOnlyList<string> Optional);

/// <summary>Um trecho do índice sobre o assunto: onde olhar, sem o texto (o agente abre o arquivo; texto do projeto é dado, nunca instrução).</summary>
public sealed record TaskBriefEvidence(string Path, int StartLine, string? Heading);

/// <param name="Tool">Como pegar o pacote completo: spock_context_bootstrap com estes argumentos.</param>
public sealed record TaskBriefContext(string Tool, string Intent, string? Focus, IReadOnlyList<TaskBriefEvidence> Evidence);

/// <summary>
/// O que <c>spock_boot</c> entrega ao agente quando o pedido é de mudança (ficha <see cref="TaskBrief.Capability"/>): tipo e risco da tarefa,
/// o contexto por onde começar, o que o Harness exige e um plano mínimo que se adapta ao que o pedido toca. É uma leitura: nada aqui executa
/// nem altera o projeto, e nada aqui é escrito por modelo.
/// </summary>
public sealed record TaskBrief(
    string Kind,
    string Risk,
    IReadOnlyList<string> Signals,
    TaskBriefContext Context,
    IReadOnlyList<string> Constraints,
    TaskBriefPlan Plan,
    IReadOnlyList<string> Approvals,
    IReadOnlyList<string> Limitations)
{
    public const string Capability = "agent.task_brief";
}

/// <summary>O que o pedido diz por si, sem tocar em disco nem em índice: tipo, risco e os sinais de onde eles saíram.</summary>
public sealed record TaskSignals(string Kind, string Risk, IReadOnlyList<string> Signals, IReadOnlyList<string> CitedPaths, bool ReadOnly, bool Manifest,
    bool PublicContract, bool Sensitive, bool Broad, IReadOnlyList<string> IgnoredPaths);

/// <summary>
/// Os sinais que só o projeto sabe: os arquivos citados que existem e os módulos que o índice liga ao assunto.
/// <paramref name="PendingAgentProposals"/> é quantos candidatos de conhecimento sugeridos por agentes esperam a pessoa (nulo quando não se leu a fila).
/// </summary>
public sealed record TaskBriefSources(
    IReadOnlyList<string> ExistingPaths,
    IReadOnlyList<TaskBriefEvidence>? Evidence,
    IReadOnlyList<string> Constraints,
    IReadOnlyList<string> Limitations,
    int? PendingAgentProposals = null);

/// <summary>
/// A leitura determinística do pedido: palavras (sem acento, com o mesmo léxico de prefixo do reconhecedor de intenção), caminhos citados,
/// manifestos e tamanho. O texto do pedido nunca sai daqui: só vocabulário fechado de sinais.
/// </summary>
public static partial class TaskSignalReader
{
    public const int MaxCitedPaths = 10;

    private static readonly string[] ReadOnlyPhrases =
    [
        "sem alterar", "sem mudar", "sem modificar", "sem editar", "sem tocar", "sem codar", "somente leitura", "so leitura", "apenas ler", "apenas investig*",
        "apenas entend*", "nao alter*", "nao mude*", "nao modifi*", "nao edit*", "nada alterado", "read only", "without changing", "without modifying"
    ];

    private static readonly string[] InvestigationWords =
    [
        "investig*", "diagnostic*", "descobr*", "entend*", "analis*", "por que", "porque", "causa", "origem", "investigate", "diagnose", "root cause", "why"
    ];

    private static readonly string[] SecurityWords =
    [
        "seguranca", "vulnerab*", "inseguro", "insegura", "injecao", "sql injection", "xss", "csrf", "ssrf", "owasp", "cve", "exploit*", "pentest", "hardening",
        "security", "vulnerability", "injection"
    ];

    // Onde uma mudança vira risco por si: o que decide quem pode entrar, o que guarda segredo, o que recebe dado de fora.
    private static readonly (string Signal, string[] Words)[] Sensitive =
    [
        ("security:auth", ["autentic*", "autoriz*", "login", "logout", "senha", "senhas", "password", "sessao", "sessoes", "jwt", "oauth", "sso", "permissao", "permissoes",
            "permission*", "rbac", "auth", "perfil de acesso", "papeis de acesso"]),
        ("security:secret", ["segredo", "segredos", "credencial", "credenciais", "secret", "secrets", "token", "tokens", "chave de api", "api key", "criptograf*", "certificado",
            "certificados", "cofre", "vault"]),
        ("security:sql", ["sql", "query", "queries", "consulta ao banco", "stored procedure", "procedure"]),
        ("security:upload", ["upload", "uploads", "anexo", "anexos", "envio de arquivo", "multipart"]),
        ("security:deserialization", ["desserializ*", "deserializ*", "serializ*", "pickle", "binaryformatter"]),
        ("security:iac", ["terraform", "opentofu", "tofu", "iac", "infraestrutura", "iam", "kubernetes", "k8s", "helm", "cloudformation", "pulumi"])
    ];

    private static readonly string[] ContractWords =
    [
        "api publica", "endpoint", "endpoints", "contrato", "contratos", "schema", "breaking", "rota", "rotas", "versao da api", "api rest", "grpc", "openapi", "swagger",
        "retrocompat*", "backward"
    ];

    private static readonly string[] MigrationWords = ["migracao", "migration", "migrations", "esquema do banco", "schema do banco", "alterar tabela", "coluna", "colunas"];

    private static readonly string[] DependencyWords =
    [
        "dependencia", "dependencias", "pacote", "pacotes", "nuget", "npm", "pnpm", "yarn", "pip", "poetry", "cargo", "upgrade", "atualizar versao", "atualizar a versao",
        "subir versao", "bump", "package"
    ];

    private static readonly string[] BroadWords =
    [
        "todos os modulos", "varios modulos", "multiplos modulos", "varias camadas", "todas as camadas", "projeto inteiro", "em todo o projeto", "no projeto todo", "todo o sistema",
        "em todo o sistema", "tudo", "entre modulos", "ponta a ponta"
    ];

    private static readonly string[] RefactorWords =
    [
        "refator*", "refactor*", "reestrutur*", "reorganiz*", "extrair", "extraia", "renomear", "renomeie", "simplific*", "limpar", "limpeza", "desacopl*", "modulariz*",
        "dividir", "separar", "reduzir complexidade"
    ];

    // Verbos que pedem a correção; os substantivos (bug, erro, falha) sozinhos também descrevem o assunto de uma investigação.
    private static readonly string[] FixWords = ["corrig*", "conserta*", "arrum*", "resolv*", "fix", "fixar", "consert*"];

    private static readonly string[] BugWords =
    [
        "bug", "bugs", "erro", "erros", "falha", "falhas", "quebrad*", "quebrou", "nao funciona", "nao esta funcionando", "crash", "regressao",
        "exception", "excecao", "travando", "trava", "defeito"
    ];

    private static readonly string[] FeatureWords =
    [
        "implement*", "criar", "crie", "criacao", "adicion*", "nova", "novo", "novas", "novos", "funcionalidade", "feature", "suporte a", "permitir", "habilitar", "incluir",
        "inclua", "acrescent*", "alterar", "altere", "alteracao", "mudar", "mude", "mudanca", "modificar", "modifique", "atualizar", "atualize", "melhorar", "melhore",
        "ajustar", "ajuste", "trocar", "troque", "exibir", "exiba", "mostrar", "mostre", "remover", "remova", "excluir", "exclua", "apagar", "apague",
        // Integrar pagamento / fornecedor no projeto (não confundir com a tela de conexões: integrações/conexão).
        "integrar", "integre"
    ];

    private static readonly HashSet<string> ManifestFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "package.json", "package-lock.json", "pnpm-lock.yaml", "yarn.lock", "directory.packages.props", "directory.build.props", "global.json", "pyproject.toml",
        "requirements.txt", "poetry.lock", "uv.lock", "cargo.toml", "cargo.lock", "go.mod", "go.sum", "pom.xml", "build.gradle", "build.gradle.kts", "gemfile", "gemfile.lock",
        "composer.json", "composer.lock", "pipfile", "pipfile.lock", "mix.exs", "nuget.config"
    };

    public static TaskSignals Read(string? request)
    {
        var tokens = IntentRecognizer.Tokens(request);
        var signals = new List<string>();
        var (cited, ignored) = Paths(request);

        var readOnly = Any(ReadOnlyPhrases, tokens);
        var investigates = Any(InvestigationWords, tokens);
        var security = Any(SecurityWords, tokens);
        var refactor = Any(RefactorWords, tokens);
        var fix = Any(FixWords, tokens);
        var bug = fix || Any(BugWords, tokens);
        var feature = Any(FeatureWords, tokens);

        var manifests = cited.Select(Path.GetFileName).Where(name => name is not null && (ManifestFiles.Contains(name) || name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            || name.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var name in manifests.Take(3)) signals.Add($"manifest:{name!.ToLowerInvariant()}");
        var dependencies = Any(DependencyWords, tokens);
        if (dependencies && manifests.Count == 0) signals.Add("manifest:dependencies");

        var sensitive = false;
        foreach (var (signal, words) in Sensitive)
        {
            if (!Any(words, tokens)) continue;
            signals.Add(signal);
            sensitive = true;
        }
        if (security && !sensitive)
        {
            signals.Add("security:general");
            sensitive = true;
        }

        var contract = Any(ContractWords, tokens);
        if (contract) signals.Add("contract:public");
        if (Any(MigrationWords, tokens)) signals.Add("data:migration");
        var broad = Any(BroadWords, tokens);
        if (broad) signals.Add("scope:broad");
        if (cited.Count > 0) signals.Add($"size:cited_files={cited.Count}");
        if (readOnly) signals.Add("intent:read_only");

        // Investigar sem alterar vence qualquer outro verbo: o que muda o plano é o pedido de não mexer (nenhum passo de verificação).
        // "Investigar" sozinho, junto de um verbo de mudança, é só o começo de uma tarefa de mudança.
        var kind = readOnly || (investigates && !fix && !feature && !refactor && !security)
            ? TaskKinds.Investigation
            : security ? TaskKinds.Security
            : refactor ? TaskKinds.Refactor
            : bug ? TaskKinds.Bugfix
            : feature ? TaskKinds.Feature
            : TaskKinds.Other;

        var manifest = manifests.Count > 0 || dependencies;
        var risk = RiskOf(kind, sensitive, contract, manifest, broad, cited.Count);
        return new TaskSignals(kind, risk, signals, cited, readOnly, manifest, contract, sensitive, broad, ignored);
    }

    /// <summary>O risco antes de o índice dizer quantos módulos a tarefa toca; <see cref="TaskBriefComposer"/> o reavalia com eles.</summary>
    public static string RiskOf(string kind, bool sensitive, bool contract, bool manifest, bool broad, int citedFiles, int modules = 0)
    {
        var multi = broad || modules >= 2;
        var big = modules >= 3 || citedFiles >= 5;
        return kind switch
        {
            TaskKinds.Investigation => sensitive ? TaskRisks.Medium : TaskRisks.Low,
            TaskKinds.Security => TaskRisks.High,
            TaskKinds.Bugfix => sensitive || (contract && multi) ? TaskRisks.High : multi || contract || manifest ? TaskRisks.Medium : TaskRisks.Low,
            TaskKinds.Feature => sensitive || big || (contract && multi) ? TaskRisks.High : TaskRisks.Medium,
            TaskKinds.Refactor => sensitive || big ? TaskRisks.High : TaskRisks.Medium,
            _ => TaskRisks.Low
        };
    }

    // Só caminho relativo ao projeto, sem '..' e sem unidade: o que o agente cita fora disso é descartado sem voltar na resposta.
    private static (IReadOnlyList<string> Cited, IReadOnlyList<string> Ignored) Paths(string? request)
    {
        var cited = new List<string>();
        var ignored = new List<string>();
        if (string.IsNullOrWhiteSpace(request)) return (cited, ignored);
        foreach (Match match in PathLike().Matches(request))
        {
            var raw = match.Value.Trim().TrimEnd('.', ',', ';', ':', ')', ']', '"', '\'').TrimStart('(', '[', '"', '\'');
            if (raw.Length < 3) continue;
            var path = raw.Replace('\\', '/');
            if (path.StartsWith('/') || path.StartsWith('~') || Regex.IsMatch(path, @"^[A-Za-z]:") || path.Contains("//", StringComparison.Ordinal)
                || path.Split('/').Any(part => part is ".." or ""))
            {
                ignored.Add("path");
                continue;
            }
            if (path.StartsWith("./", StringComparison.Ordinal)) path = path[2..];
            if (!cited.Contains(path, StringComparer.Ordinal) && cited.Count < MaxCitedPaths) cited.Add(path);
        }
        return (cited, ignored);
    }

    private static bool Any(string[] phrases, IReadOnlyList<string> tokens) => phrases.Any(phrase => IntentRecognizer.Matches(phrase, tokens));

    // Um caminho com '/' (ou '\'), ou um nome de arquivo com extensão conhecida. "e.g." e "3.5" não casam.
    [GeneratedRegex(@"(?<![\w@])(?:[A-Za-z]:)?[\w.\-]*[\\/](?:[\w.\-]+[\\/])*[\w.\-]+|(?<![\w@/\\.])[\w\-]+\.(?:cs|csproj|sln|slnx|props|ts|tsx|js|jsx|mjs|py|json|yaml|yml|toml|lock|md|tf|rs|go|java|kt|sql|sh|ps1|xml|html|css|scss|txt|gradle|mod|sum)\b",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex PathLike();
}
