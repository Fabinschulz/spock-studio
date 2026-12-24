using System.Text.RegularExpressions;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Intelligence;

public static class IntelligenceCategories
{
    /// <summary>A declaração e o lock do Harness (<c>spock.yaml</c>, <c>spock.lock</c>).</summary>
    public const string Declaration = "declaration";
    /// <summary>Regras, skills, agentes e esquemas que orientam o agente.</summary>
    public const string Harness = "harness";
    /// <summary>O que liga cada IDE ao Spock: MCP, hooks e os blocos do CLAUDE.md e do AGENTS.md.</summary>
    public const string Integration = "integration";
    /// <summary>Conhecimento, decisões e arquitetura que a equipe aprovou.</summary>
    public const string Knowledge = "knowledge";
    /// <summary>Estado da máquina ou rascunho: nunca é versionado.</summary>
    public const string Local = "local";
    /// <summary>Qualquer outro arquivo: é código do produto, não inteligência.</summary>
    public const string Product = "product";

    public static readonly IReadOnlyList<string> Shareable = [Declaration, Harness, Integration, Knowledge];
}

/// <summary>Os tipos de inteligência que a equipe cria durante uma tarefa (<see cref="IntelligencePolicy.ExecutionKind"/>).</summary>
public static class ExecutionKinds
{
    public const string Knowledge = "knowledge";
    public const string Decision = "decision";
    public const string Architecture = "architecture";
    public const string Skill = "skill";
    public const string Rule = "rule";
    public const string Agent = "agent";

    /// <summary>O contexto que o próximo agente lê: conhecimento, decisões e arquitetura.</summary>
    public static bool IsContext(string kind) => kind is Knowledge or Decision or Architecture;
}

/// <summary>
/// A política de o que da inteligência do Spock vai para o repositório. Uma tabela só, que o levar para a tarefa, o resumo do PR e o
/// bloco do <c>.gitignore</c> leem: um caminho nunca é compartilhável para um e local para outro.
/// </summary>
public static partial class IntelligencePolicy
{
    public const string IgnoreBlockId = "spock.local";
    public const string GitIgnorePath = ManagedScope.GitIgnore;

    // Arquivos de .spock que são rascunho de um fluxo: a proposta do Harness Engineer, os planos, as avaliações e os cenários ainda não aprovados.
    private static readonly string[] LocalStateFiles =
        ["proposal.json", "iac-proposal.json", "architecture-assessment.json", "modernization-plan.json", "assessment-plan.json", "parity-scenarios.json"];

    private static readonly string[] LocalPatterns =
    [
        ".claude/settings.local.json",
        ".claude/worktrees/",
        .. HarnessNaming.All.SelectMany(naming => LocalStateFiles.Select(file => $"{naming.StateDirectory}/{file}")),
        "*.spock-backup",
        ".spock-*.tmp",
        "*.mariliz-tmp"
    ];

    /// <summary>As linhas do bloco gerenciado do <c>.gitignore</c>: só o que a política classifica como local.</summary>
    public static IReadOnlyList<string> IgnoreLines => LocalPatterns;

    public static string Classify(string path)
    {
        var normalized = path.Replace('\\', '/');
        var name = normalized[(normalized.LastIndexOf('/') + 1)..];
        if (HarnessNaming.IsDeclaration(normalized) || HarnessNaming.IsLock(normalized)) return IntelligenceCategories.Declaration;
        if (IsLocal(normalized, name)) return IntelligenceCategories.Local;

        foreach (var naming in HarnessNaming.All)
        {
            var state = naming.StateDirectory + "/";
            if (!normalized.StartsWith(state, StringComparison.Ordinal)) continue;
            if (normalized == naming.DatabaseConfig) return IntelligenceCategories.Integration;
            if (normalized.StartsWith(state + "schemas/", StringComparison.Ordinal)) return IntelligenceCategories.Harness;
            return IntelligenceCategories.Knowledge;
        }

        if (normalized.StartsWith(".claude/", StringComparison.Ordinal))
            return normalized == Mariliz.Application.Harness.Catalog.PathSettings ? IntelligenceCategories.Integration : IntelligenceCategories.Harness;
        if (normalized.StartsWith(".agents/skills/", StringComparison.Ordinal) || normalized.StartsWith(".cursor/rules/", StringComparison.Ordinal))
            return IntelligenceCategories.Harness;
        if (normalized is "CLAUDE.md" or "AGENTS.md" or ".mcp.json" || normalized.StartsWith(".cursor/", StringComparison.Ordinal) || normalized.StartsWith(".codex/", StringComparison.Ordinal))
            return IntelligenceCategories.Integration;
        // Uma decisão registrada na pasta de ADRs do projeto é a mesma inteligência que a de .spock/decisions, em outro lugar.
        if (DecisionRecords.IsRecord(normalized)) return IntelligenceCategories.Knowledge;
        return IntelligenceCategories.Product;
    }

    public static bool IsShareable(string category) => IntelligenceCategories.Shareable.Contains(category, StringComparer.Ordinal);

    /// <summary>
    /// O que um arquivo é, quando é inteligência que a equipe cria durante o trabalho: conhecimento, decisão, arquitetura, skill, regra
    /// ou agente. Só as três pastas de conhecimento do <c>.spock/</c> e as pastas de ADR do projeto (<see cref="DecisionRecords"/>) contam
    /// (nunca a pasta inteira) e nada que a política classifica como estado local. Nulo para qualquer outro arquivo: código do produto,
    /// ou um arquivo do Spock que não é desta lista.
    /// </summary>
    public static string? ExecutionKind(string path)
    {
        var normalized = path.Replace('\\', '/');
        if (Classify(normalized) is IntelligenceCategories.Local or IntelligenceCategories.Product) return null;

        foreach (var naming in HarnessNaming.All)
        {
            if (normalized.StartsWith(naming.KnowledgeFolder + "/", StringComparison.Ordinal)) return ExecutionKinds.Knowledge;
            if (normalized.StartsWith(naming.DecisionsFolder + "/", StringComparison.Ordinal)) return ExecutionKinds.Decision;
            if (normalized.StartsWith(naming.ArchitectureFolder + "/", StringComparison.Ordinal)) return ExecutionKinds.Architecture;
        }
        if (DecisionRecords.IsRecord(normalized)) return ExecutionKinds.Decision;
        if (normalized.StartsWith(".claude/skills/", StringComparison.Ordinal) || normalized.StartsWith(".agents/skills/", StringComparison.Ordinal)) return ExecutionKinds.Skill;
        if (normalized.StartsWith(".claude/rules/", StringComparison.Ordinal) || normalized.StartsWith(".cursor/rules/", StringComparison.Ordinal)) return ExecutionKinds.Rule;
        if (normalized.StartsWith(".claude/agents/", StringComparison.Ordinal)) return ExecutionKinds.Agent;
        return null;
    }

    private static bool IsLocal(string path, string name)
    {
        if (path == ".claude/settings.local.json" || path.StartsWith(".claude/worktrees/", StringComparison.Ordinal)) return true;
        if (name.EndsWith(".spock-backup", StringComparison.Ordinal) || name.EndsWith(".mariliz-tmp", StringComparison.Ordinal)) return true;
        if (name.StartsWith(".spock-", StringComparison.Ordinal) && name.EndsWith(".tmp", StringComparison.Ordinal)) return true;
        return HarnessNaming.All.Any(naming => LocalStateFiles.Any(file => path == $"{naming.StateDirectory}/{file}"));
    }

    // Um caminho absoluto da máquina (a pasta do usuário, a unidade do Windows) num arquivo versionado quebra na máquina de outra pessoa
    // e entrega o nome de quem o gravou. Os arquivos do Spock usam o comando `spock`, caminho relativo ou a variável da IDE.
    [GeneratedRegex(@"(?:\b[A-Za-z]:[\\/](?:Users|Windows|Program Files|Documents and Settings)\b|(?<![\w.])/(?:Users|home)/[A-Za-z0-9._-]+/)", RegexOptions.IgnoreCase)]
    private static partial Regex MachinePath();

    [GeneratedRegex(@"(?:\b[A-Za-z]:[\\/](?:Users|Windows|Program Files|Documents and Settings)\b|(?<![\w.])/(?:Users|home)/[A-Za-z0-9._-]+/)[^\s""'<>|)\]]*", RegexOptions.IgnoreCase)]
    private static partial Regex MachinePathToEnd();

    /// <summary>Troca o caminho absoluto da máquina inteiro (inclusive o nome de quem o gravou) por um aviso. Para texto que vem de fora e vai a arquivo versionado ou ao ticket.</summary>
    public static string RedactMachinePaths(string content) => MachinePathToEnd().Replace(content, "[caminho da máquina removido]");

    /// <returns>O motivo de o conteúdo não poder ser versionado, ou nulo se pode.</returns>
    public static string? UnsafeReason(string content)
    {
        if (SecretScanner.Scan(content) is { Count: > 0 } secrets)
            return $"parece conter um segredo ({secrets[0].Rule}, linha {secrets[0].Line}); credenciais não são versionadas";
        if (MachinePath().IsMatch(content))
            return "contém um caminho absoluto desta máquina; arquivos versionados usam caminho relativo ou variável da IDE";
        return null;
    }
}
