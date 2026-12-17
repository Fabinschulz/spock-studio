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

/// <param name="Total">Arquivos (ou trechos) da categoria que o manifesto lista.</param>
/// <param name="Intact">Os que estão como o Spock os gravou.</param>
public sealed record IntelligenceAsset(string Category, string Label, int Total, int Intact, int Attention);

/// <param name="Pending">O que a pessoa precisa fazer nesta máquina e que o repositório não guarda (credenciais, o comando <c>spock</c>).</param>
/// <param name="Attention">O que está no repositório e precisa de revisão: arquivo editado à mão, ausente, ou com segredo.</param>
public sealed record IntelligenceInspection(
    string State, string? Engine, string? SpecificationVersion, IReadOnlyList<IntelligenceAsset> Assets, IReadOnlyList<string> Pending, IReadOnlyList<string> Attention);

/// <summary>
/// O que o repositório já traz de inteligência do Spock e o que falta nesta máquina, lido do manifesto (<c>spock.lock</c>) e da declaração
/// que vieram no clone. Só leitura: autorizar a pasta e aplicar o Harness continuam sendo ações da pessoa.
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

    public static IntelligenceInspection Inspect(IProjectFiles project)
    {
        var lockFile = project.FileExists(project.Naming().Lock) ? ManagedLockFile.Read(project) : null;
        if (lockFile is null)
            return new IntelligenceInspection(IntelligenceStates.NotApplied, null, null, [], [], []);

        var attention = new List<string>();
        var perCategory = new Dictionary<string, (int Total, int Intact, int Attention)>();
        foreach (var entry in lockFile.ManagedFiles)
        {
            var category = IntelligencePolicy.Classify(entry.Path);
            if (!IntelligencePolicy.IsShareable(category)) continue;
            var status = HarnessStatusService.FileStatus(project, entry);
            var problem = status.State switch
            {
                "modified" => "editado depois do Spock",
                "missing" => "não está na pasta",
                "outOfScope" => "fora do escopo que o Spock gerencia",
                _ => project.ReadText(status.Path) is { } text ? IntelligencePolicy.UnsafeReason(text) : null
            };
            var (total, intact, needs) = perCategory.GetValueOrDefault(category);
            perCategory[category] = (total + 1, intact + (problem is null ? 1 : 0), needs + (problem is null ? 0 : 1));
            if (problem is not null) attention.Add($"{status.Path}: {problem}");
        }

        var assets = Labels.Where(label => perCategory.ContainsKey(label.Category))
            .Select(label => new IntelligenceAsset(label.Category, label.Label, perCategory[label.Category].Total, perCategory[label.Category].Intact, perCategory[label.Category].Attention))
            .ToList();
        var pending = LocalSetup(project, perCategory.ContainsKey(IntelligenceCategories.Integration));
        return new IntelligenceInspection(attention.Count == 0 ? IntelligenceStates.Ready : IntelligenceStates.Attention,
            NullIfEmpty(lockFile.Engine), NullIfEmpty(lockFile.Specification.Version), assets, pending, attention);
    }

    /// <summary>O que a pessoa faz nesta máquina e que o repositório não pode guardar: o comando do Spock e as variáveis de conexão dos bancos declarados.</summary>
    public static IReadOnlyList<string> LocalSetup(IProjectFiles project, bool hasIntegration)
    {
        var steps = new List<string>();
        if (hasIntegration)
            steps.Add("Instale o Spock Studio e abra o projeto nele: o MCP e os hooks chamam o comando `spock`, que vem com o aplicativo.");
        foreach (var database in DeclaredConfig.TryRead(project).Config?.Databases ?? [])
            steps.Add($"Banco `{database.Id}`: defina as variáveis de ambiente de conexão (os nomes estão em `.spock/dbhub.toml`) no seu computador. Senha e usuário nunca vão ao repositório.");
        return steps;
    }

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;
}
