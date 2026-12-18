using System.Text;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Intelligence;

public static class CarryStates
{
    /// <summary>O projeto não tem Harness aplicado (não há <c>spock.lock</c>): não há inteligência para levar.</summary>
    public const string NotApplied = "not_applied";
    /// <summary>Arquivos da inteligência foram gravados na branch da tarefa e commitados à parte.</summary>
    public const string Carried = "carried";
    /// <summary>Tudo o que o projeto tem já estava na branch da tarefa: nada a gravar, nenhum commit.</summary>
    public const string Reused = "reused";
    /// <summary>Gravados, mas sem o commit (o git recusou): ficam na pasta da tarefa e entram no próximo commit de quem a usar.</summary>
    public const string Uncommitted = "uncommitted";
    /// <summary>Nada foi gravado: a pasta da tarefa ficou como estava.</summary>
    public const string Failed = "failed";
}

public static class CarryActions
{
    /// <summary>O arquivo (ou trecho) não existia na tarefa e foi criado.</summary>
    public const string Carry = "carry";
    /// <summary>Existia na versão anterior do Spock, intacta, e foi atualizado.</summary>
    public const string Update = "update";
    /// <summary>Já estava igual na tarefa.</summary>
    public const string Reused = "reused";
    /// <summary>A pessoa ou a equipe escolheu manter a própria versão: o Spock não a troca.</summary>
    public const string Kept = "kept";
    /// <summary>O arquivo da tarefa foi editado à mão depois do Spock: a edição fica, o Spock não sobrescreve.</summary>
    public const string Conflict = "conflict";
    /// <summary>O arquivo na pasta do projeto foi editado à mão depois do Spock: não é mais conteúdo dele e não é levado.</summary>
    public const string Modified = "modified";
    /// <summary>O conteúdo tem segredo ou caminho desta máquina: nunca é versionado.</summary>
    public const string Blocked = "blocked";
    /// <summary>Estado local ou fora do escopo gerenciado.</summary>
    public const string Excluded = "excluded";

    public static bool NeedsAttention(string action) => action is Conflict or Modified or Blocked;
}

public sealed record CarryItem(string Path, string Category, string Component, string Action, string? Reason);

/// <param name="InPullRequest">Criados e atualizados que estão num commit da branch e, por isso, vão no PR; zero quando nada foi commitado.</param>
public sealed record CarryCounts(int Created, int Updated, int Reused, int Attention, int InPullRequest = 0)
{
    public static CarryCounts Of(IEnumerable<CarryItem> items)
    {
        int created = 0, updated = 0, reused = 0, attention = 0;
        foreach (var item in items)
        {
            if (item.Action == CarryActions.Carry) created++;
            else if (item.Action == CarryActions.Update) updated++;
            else if (item.Action == CarryActions.Reused) reused++;
            else if (CarryActions.NeedsAttention(item.Action)) attention++;
        }
        return new CarryCounts(created, updated, reused, attention);
    }
}

/// <summary>O que o Spock levou da pasta do projeto para a branch da tarefa, para a tela, o pedido ao agente e o PR.</summary>
/// <param name="Commit">O commit exclusivo da inteligência, só em <c>carried</c>.</param>
/// <param name="LocalSetup">O que a pessoa ainda precisa configurar nesta máquina (credenciais, o comando <c>spock</c>); nunca vai ao repositório.</param>
public sealed record IntelligenceCarry(string State, IReadOnlyList<CarryItem> Items, CarryCounts Counts, string? Commit, IReadOnlyList<string> LocalSetup, string Message)
{
    public static IntelligenceCarry NotApplied { get; } =
        new(CarryStates.NotApplied, [], new CarryCounts(0, 0, 0, 0), null, [], "O projeto não tem o Harness do Spock aplicado: não há inteligência para levar.");

    [System.Text.Json.Serialization.JsonIgnore]
    public bool ChangedBranch => State is CarryStates.Carried or CarryStates.Uncommitted;
}

/// <summary>A seção do PR e a linha do pedido ao agente, do mesmo registro: o PR diz o que é inteligência do projeto e o que é a tarefa.</summary>
public static class IntelligenceNarrative
{
    private static readonly (string Category, string Label)[] Labels =
    [
        (IntelligenceCategories.Declaration, "Declaração e lock do Harness"),
        (IntelligenceCategories.Harness, "Regras, skills e agentes"),
        (IntelligenceCategories.Integration, "Integração com as IDEs e o MCP"),
        (IntelligenceCategories.Knowledge, "Conhecimento e decisões"),
        (IntelligenceCategories.Local, "Arquivos locais fora do Git")
    ];

    private static readonly (string Kind, string Label)[] CreatedLabels =
    [
        (ExecutionKinds.Knowledge, "Conhecimento"),
        (ExecutionKinds.Decision, "Decisões"),
        (ExecutionKinds.Architecture, "Arquitetura"),
        (ExecutionKinds.Skill, "Skills"),
        (ExecutionKinds.Rule, "Regras"),
        (ExecutionKinds.Agent, "Agentes")
    ];

    /// <returns>Nulo quando não há nada a dizer (sem Harness, tudo já estava na base e nada de inteligência nasceu na tarefa).</returns>
    public static string? PullRequestSection(IntelligenceCarry? carry, ExecutionIntelligence? created = null)
    {
        var carried = carry is not null && (carry.ChangedBranch || carry.Counts.Attention > 0);
        if (!carried && created is not { HasContent: true }) return null;

        var text = new StringBuilder("## Inteligência do projeto (Spock)\n\n");
        if (carried)
        {
            text.Append(carry!.Commit is null
                ? "Estes arquivos foram gravados pelo Spock e **não** fazem parte da tarefa. Revise-os à parte.\n\n"
                : $"Estes arquivos vêm do commit `{carry.Commit[..Math.Min(10, carry.Commit.Length)]}`, feito só com a inteligência do projeto, à parte do código da tarefa. Revise-o à parte.\n\n");
            AppendCarried(text, carry);
        }
        if (created is { HasContent: true }) AppendCreated(text, created);

        // O que a pessoa precisa ter fora do repositório para a inteligência funcionar; só quando o Spock sabe de algo concreto.
        if (carry is { LocalSetup.Count: > 0 })
        {
            text.Append("\n**Dependências** (nada disso é gravado no repositório):\n");
            foreach (var step in carry.LocalSetup) text.Append("- ").Append(step).Append('\n');
        }
        return text.ToString().TrimEnd() + "\n";
    }

    private static void AppendCarried(StringBuilder text, IntelligenceCarry carry)
    {
        foreach (var (category, label) in Labels)
        {
            var entries = carry.Items.Where(item => item.Category == category && item.Action is CarryActions.Carry or CarryActions.Update).ToList();
            if (entries.Count == 0) continue;
            text.Append("- **").Append(label).Append("**: ")
                .Append(string.Join(", ", entries.Take(8).Select(item => $"`{item.Path}`" + (item.Action == CarryActions.Update ? " (atualizado)" : ""))))
                .Append(entries.Count > 8 ? $" e mais {entries.Count - 8}" : "").Append('\n');
        }
        if (carry.Counts.Reused > 0) text.Append($"- Já estavam na base e foram reaproveitados: {carry.Counts.Reused}\n");

        var attention = carry.Items.Where(item => CarryActions.NeedsAttention(item.Action)).ToList();
        if (attention.Count == 0) return;
        text.Append("\n**Precisam de atenção** (não foram alterados):\n");
        foreach (var item in attention.Take(10)) text.Append($"- `{item.Path}`: {item.Reason}\n");
    }

    // O que nasceu durante a tarefa, fora do lock: dividido entre o contexto que o próximo agente vai ler e o que orienta o agente.
    private static void AppendCreated(StringBuilder text, ExecutionIntelligence created)
    {
        var usable = created.Items.Where(item => !item.NeedsAttention).ToList();
        AppendKinds(text, "Contexto criado durante a tarefa", usable.Where(item => ExecutionKinds.IsContext(item.Kind)).ToList());
        AppendKinds(text, "Regras, skills e agentes criados durante a tarefa", usable.Where(item => !ExecutionKinds.IsContext(item.Kind)).ToList());
        if (created.Truncated) text.Append("\n_A lista passou do limite e foi cortada; o `git diff` mostra o resto._\n");

        var uncommitted = usable.Count(item => !item.Committed);
        if (uncommitted > 0)
            text.Append($"\nAinda sem commit: {uncommitted} arquivo(s). Eles só entram no PR depois de commitados.\n");

        var blocked = created.Items.Where(item => item.NeedsAttention).ToList();
        if (blocked.Count == 0) return;
        text.Append("\n**Não commite sem revisar** (o conteúdo não pode ser versionado):\n");
        foreach (var item in blocked.Take(10)) text.Append($"- `{item.Path}`: {item.Reason}\n");
    }

    private static void AppendKinds(StringBuilder text, string heading, IReadOnlyList<ExecutedIntelligenceItem> items)
    {
        if (items.Count == 0) return;
        text.Append("\n**").Append(heading).Append("**:\n");
        foreach (var (kind, label) in CreatedLabels)
        {
            var entries = items.Where(item => item.Kind == kind).ToList();
            if (entries.Count == 0) continue;
            text.Append("- ").Append(label).Append(": ")
                .Append(string.Join(", ", entries.Take(8).Select(item => $"`{item.Path}` ({ChangeLabel(item.Change)}, {OriginLabel(item.Origin)})")))
                .Append(entries.Count > 8 ? $" e mais {entries.Count - 8}" : "").Append('\n');
        }
    }

    public static string ChangeLabel(string change) => change switch
    {
        ExecutionChanges.Created => "criado",
        ExecutionChanges.Removed => "removido",
        _ => "alterado"
    };

    public static string OriginLabel(string origin) => origin switch
    {
        IntelligenceOrigins.Spock => "pelo Spock",
        IntelligenceOrigins.Agent => "pelo agente",
        _ => "por uma pessoa"
    };

    /// <summary>O que o agente precisa saber: a inteligência já está na branch, e o que fazer com ela.</summary>
    public static IEnumerable<string> ContractLines(IntelligenceCarry? carry)
    {
        if (carry is null || carry.State is CarryStates.NotApplied) yield break;
        if (carry.ChangedBranch)
        {
            yield return carry.Commit is null
                ? "- A inteligência do projeto (Harness, regras, MCP) foi gravada nesta pasta e não foi commitada. Não a apague e não a recrie: inclua-a num commit separado do código da tarefa."
                : $"- A inteligência do projeto (Harness, regras, MCP) já está nesta branch, no commit {carry.Commit[..Math.Min(10, carry.Commit.Length)]}, à parte do código da tarefa. Não a apague, não a recrie e não a misture ao código da tarefa nos seus commits.";
            yield return "- No corpo do PR, mantenha a seção \"Inteligência do projeto (Spock)\" abaixo e separe, no resto do texto, o que é da tarefa.";
            yield return "- Conhecimento, decisão, regra, skill ou agente que você criar: commite à parte do código; o Spock os lista no PR com a origem.";
            yield return "- " + DecisionRecords.Guidance;
            if (IntelligenceNarrative.PullRequestSection(carry) is { } section)
            {
                yield return "";
                foreach (var line in section.TrimEnd().Split('\n')) yield return "  " + line;
            }
        }
        foreach (var item in carry.Items.Where(item => CarryActions.NeedsAttention(item.Action)).Take(6))
            yield return $"- Não alterado pelo Spock: {item.Path} ({item.Reason}). Trate-o com a pessoa antes de depender dele.";
    }
}
