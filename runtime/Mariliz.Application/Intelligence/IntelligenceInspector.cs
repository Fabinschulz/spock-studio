using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Intelligence;

public static class IntelligenceStates
{
    public const string NotApplied = "not_applied";
    /// <summary>O manifesto está íntegro e nada pede atenção; o que sobra é só configuração desta máquina.</summary>
    public const string Ready = "ready";
    public const string Attention = "attention";
}

public static class CheckStatuses
{
    /// <summary>Conferido agora e em ordem.</summary>
    public const string Ok = "ok";
    /// <summary>Falta algo que só a pessoa faz, nesta máquina.</summary>
    public const string Pending = "pending";
    /// <summary>O repositório traz algo que pede revisão.</summary>
    public const string Attention = "attention";
}

/// <param name="Total">Arquivos (ou trechos) da categoria que o manifesto lista.</param>
/// <param name="Intact">Os que estão como o Spock os gravou.</param>
public sealed record IntelligenceAsset(string Category, string Label, int Total, int Intact, int Attention);

/// <summary>Uma conferência que o Spock faz sem executar código do projeto: o que ela olhou, o resultado e, se não está em ordem, o próximo passo.</summary>
public sealed record IntelligenceCheck(string Id, string Label, string Status, string Detail, string? NextStep);

/// <summary>O que dá para saber desta máquina sem rodar nada do projeto: se um comando está no PATH e se uma variável de ambiente está definida (nunca o valor).</summary>
public sealed record MachineProbe(Func<string, bool> HasCommand, Func<string, bool> HasVariable)
{
    public static MachineProbe System(IExecutableLocator locator) =>
        new(command => locator.Find(command) is not null, name => Environment.GetEnvironmentVariable(name) is { Length: > 0 });
}

/// <param name="Recovered">Arquivos (ou trechos) que o repositório trouxe e que estão como o Spock os gravou: o que um clone novo recupera sem refazer nada.</param>
/// <param name="Pending">O que a pessoa precisa fazer nesta máquina e que o repositório não guarda (credenciais, o comando <c>spock</c>).</param>
/// <param name="Attention">O que está no repositório e precisa de revisão: arquivo editado à mão, ausente, ou com segredo.</param>
/// <param name="Checks">As conferências feitas e o resultado de cada uma; vazio sem Harness.</param>
/// <param name="NextStep">O que fazer agora, numa frase; nulo sem Harness.</param>
public sealed record IntelligenceInspection(
    string State, string? Engine, string? SpecificationVersion, IReadOnlyList<IntelligenceAsset> Assets, IReadOnlyList<string> Pending, IReadOnlyList<string> Attention,
    int Recovered, IReadOnlyList<IntelligenceCheck> Checks, string? NextStep);

/// <summary>
/// O que o repositório já traz de inteligência do Spock e o que falta nesta máquina, lido do manifesto (<c>spock.lock</c>) e da declaração
/// que vieram no clone. Só leitura e sem executar código do projeto: confere hashes, segredo, o comando <c>spock</c> no PATH e as variáveis
/// de ambiente dos bancos declarados (só se existem, nunca o valor). Autorizar a pasta e aplicar o Harness continuam sendo ações da pessoa.
/// </summary>
public static class IntelligenceInspector
{
    private static readonly (string Category, string Label)[] Labels =
    [
        (IntelligenceCategories.Declaration, "Declaração e lock do Harness"),
        (IntelligenceCategories.Harness, "Regras, skills e agentes"),
        (IntelligenceCategories.Integration, "Integração com as IDEs e o MCP"),
        (IntelligenceCategories.Knowledge, "Conhecimento e decisões")
    ];

    private const string SpockCommand = "spock";
    private const string SpockCommandStep = "Instale o Spock Studio e abra o projeto nele: o MCP e os hooks chamam o comando `spock`, que vem com o aplicativo.";

    /// <param name="machine">O que se sabe desta máquina; nulo quando o motor não olha para ela (as conferências de máquina ficam pendentes, sem afirmar nada).</param>
    public static IntelligenceInspection Inspect(IProjectFiles project, MachineProbe? machine = null)
    {
        var lockFile = project.FileExists(project.Naming().Lock) ? ManagedLockFile.Read(project) : null;
        if (lockFile is null)
            return new IntelligenceInspection(IntelligenceStates.NotApplied, null, null, [], [], [], 0, [], null);

        var attention = new List<string>();
        var unsafeFiles = 0;
        var perCategory = new Dictionary<string, (int Total, int Intact, int Attention)>();
        foreach (var entry in lockFile.ManagedFiles)
        {
            var category = IntelligencePolicy.Classify(entry.Path);
            if (!IntelligencePolicy.IsShareable(category)) continue;
            var status = HarnessStatusService.FileStatus(project, entry);
            var unsafeReason = status.State is "modified" or "missing" or "outOfScope" ? null
                : project.ReadText(status.Path) is { } text ? IntelligencePolicy.UnsafeReason(text) : null;
            var problem = status.State switch
            {
                "modified" => "editado depois do Spock",
                "missing" => "não está na pasta",
                "outOfScope" => "fora do escopo que o Spock gerencia",
                _ => unsafeReason
            };
            var (total, intact, needs) = perCategory.GetValueOrDefault(category);
            perCategory[category] = (total + 1, intact + (problem is null ? 1 : 0), needs + (problem is null ? 0 : 1));
            if (problem is not null) attention.Add($"{status.Path}: {problem}");
            if (unsafeReason is not null) unsafeFiles++;
        }

        var assets = Labels.Where(label => perCategory.ContainsKey(label.Category))
            .Select(label => new IntelligenceAsset(label.Category, label.Label, perCategory[label.Category].Total, perCategory[label.Category].Intact, perCategory[label.Category].Attention))
            .ToList();
        var hasIntegration = perCategory.ContainsKey(IntelligenceCategories.Integration);
        var checks = Checks(project, hasIntegration, attention.Count, unsafeFiles, machine);
        // Com a máquina conferida, pendente é só o que de fato falta; sem ela, o motor não afirma nada e lista o que a pessoa costuma fazer.
        var pending = machine is null
            ? LocalSetup(project, hasIntegration)
            : [.. checks.Where(check => check.Status == CheckStatuses.Pending).Select(check => $"{check.Label}: {check.Detail} {check.NextStep}".TrimEnd())];
        var state = attention.Count == 0 ? IntelligenceStates.Ready : IntelligenceStates.Attention;
        return new IntelligenceInspection(state, NullIfEmpty(lockFile.Engine), NullIfEmpty(lockFile.Specification.Version), assets, pending, attention,
            perCategory.Values.Sum(value => value.Intact), checks, NextStepOf(state, checks));
    }

    /// <summary>O que a pessoa faz nesta máquina e que o repositório não pode guardar: o comando do Spock e as variáveis de conexão dos bancos declarados.</summary>
    public static IReadOnlyList<string> LocalSetup(IProjectFiles project, bool hasIntegration)
    {
        var steps = new List<string>();
        if (hasIntegration) steps.Add(SpockCommandStep);
        foreach (var database in DeclaredConfig.TryRead(project).Config?.Databases ?? [])
            steps.Add($"Banco `{database.Id}`: defina as variáveis de ambiente de conexão (os nomes estão em `.spock/dbhub.toml`) no seu computador. Senha e usuário nunca vão ao repositório.");
        return steps;
    }

    private static List<IntelligenceCheck> Checks(IProjectFiles project, bool hasIntegration, int attentionCount, int unsafeCount, MachineProbe? machine)
    {
        var edited = attentionCount - unsafeCount;
        var checks = new List<IntelligenceCheck>
        {
            edited == 0
                ? new("integrity", "Arquivos como o Spock os gravou", CheckStatuses.Ok, "Os hashes do manifesto batem com os arquivos do repositório.", null)
                : new("integrity", "Arquivos como o Spock os gravou", CheckStatuses.Attention, $"{edited} arquivo(s) editado(s), ausente(s) ou fora do escopo.",
                    "Revise os arquivos listados; para voltar a gerenciá-los, aplique o Harness de novo pelo Configurar."),
            unsafeCount == 0
                ? new("safety", "Sem segredo nem caminho desta máquina", CheckStatuses.Ok, "Nenhum arquivo versionado tem segredo ou caminho absoluto.", null)
                : new("safety", "Sem segredo nem caminho desta máquina", CheckStatuses.Attention, $"{unsafeCount} arquivo(s) com segredo ou caminho absoluto.",
                    "Tire o segredo ou o caminho do arquivo antes de commitar; use variável de ambiente ou caminho relativo.")
        };

        if (hasIntegration)
            checks.Add(machine is null
                ? new("command", "Comando `spock` no PATH", CheckStatuses.Pending, "O Spock não conferiu este computador.", "Instale o Spock Studio e abra o projeto nele.")
                : machine.HasCommand(SpockCommand)
                    ? new("command", "Comando `spock` no PATH", CheckStatuses.Ok, "O comando `spock` foi encontrado neste computador.", null)
                    : new("command", "Comando `spock` no PATH", CheckStatuses.Pending, "O comando `spock` não está no PATH deste computador; o MCP e os hooks vão falhar.",
                        "Instale o Spock Studio e abra o projeto nele: o comando vem com o aplicativo."));

        foreach (var database in DeclaredConfig.TryRead(project).Config?.Databases ?? [])
            checks.Add(DatabaseCheck(project, database, machine));
        return checks;
    }

    // Só os nomes das variáveis e se existem; o valor nunca é lido para fora do processo. SQLite é um arquivo: confere se está na pasta.
    private static IntelligenceCheck DatabaseCheck(IProjectFiles project, DatabaseDeclaration database, MachineProbe? machine)
    {
        var id = $"database:{database.Id}";
        var label = $"Banco `{database.Id}`";
        if (!DatabaseEngines.IsNetwork(database.Engine))
        {
            var path = database.Path ?? "";
            return path.Length > 0 && project.FileExists(path)
                ? new(id, label, CheckStatuses.Ok, $"O arquivo `{path}` está na pasta do projeto.", null)
                : new(id, label, CheckStatuses.Pending, $"O arquivo `{path}` não está nesta pasta.", "Coloque o arquivo do banco no caminho declarado em `spock.yaml`.");
        }
        if (machine is null) return new(id, label, CheckStatuses.Pending, "O Spock não conferiu este computador.", "Defina as variáveis de conexão neste computador.");

        var missing = database.Variables.Where(name => !machine.HasVariable(name)).ToList();
        return missing.Count == 0
            ? new(id, label, CheckStatuses.Ok, "As variáveis de conexão estão definidas neste computador.", null)
            : new(id, label, CheckStatuses.Pending, $"Faltam as variáveis de ambiente: {string.Join(", ", missing.Select(name => $"`{name}`"))}.",
                "Defina-as no seu computador (usuário e senha nunca vão ao repositório) e abra o aplicativo de novo.");
    }

    private static string NextStepOf(string state, IReadOnlyList<IntelligenceCheck> checks)
    {
        if (state == IntelligenceStates.Attention || checks.Any(check => check.Status == CheckStatuses.Attention))
            return "Revise os arquivos de \"O que revisar\" antes de trabalhar: o Spock não os altera. Depois, se quiser voltar a gerenciá-los, aplique o Harness de novo pelo Configurar.";
        var pending = checks.Where(check => check.Status == CheckStatuses.Pending).ToList();
        return pending.Count > 0
            ? $"Falta só preparar este computador: {string.Join("; ", pending.Select(check => check.Label.Replace("`", "")))}. O índice do projeto é reconstruído na primeira busca."
            : "Nada a fazer: o projeto já está pronto neste computador. O índice do projeto é reconstruído na primeira busca.";
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
