using Mariliz.Application.Intelligence;
using Mariliz.Application.TaskEnvironments;

namespace Mariliz.Application.Repositories;

public static class PreparationStates
{
    /// <summary>O ambiente existe e pode ser entregue ao agente.</summary>
    public const string Ready = "ready";
    /// <summary>Falta uma decisão da pessoa (qual projeto, qual base); nada foi alterado além do que os passos dizem.</summary>
    public const string NeedsDecision = "needs_decision";
    /// <summary>Falta saber qual repositório: escolher no GitHub ou informar o endereço.</summary>
    public const string NeedsRepository = "needs_repository";
    /// <summary>Não é seguro continuar; o código e a mensagem dizem por quê e o que fazer.</summary>
    public const string Blocked = "blocked";
}

public static class StepStatuses
{
    public const string Done = "done";
    public const string Skipped = "skipped";
    public const string Warning = "warning";
    public const string Failed = "failed";
}

public sealed record PreparationStep(string Id, string Label, string Status, string? Detail);

public sealed record PreparationOption(string Value, string Label);

public sealed record PreparationDecision(string Code, string Question, IReadOnlyList<PreparationOption> Options);

/// <summary>O estado da pasta original quando a preparação começou; nunca é alterado por ela.</summary>
public sealed record OriginalTreeState(string? Branch, bool Clean, int Changed, int Untracked);

/// <summary>
/// O contrato entre o Spock e o agente: tudo que o agente precisa saber do ambiente, de uma vez. <see cref="WorkingDirectory"/> é o
/// único lugar em que ele deve trabalhar.
/// </summary>
/// <param name="WorkspaceId">Identifica o ambiente (a pasta dele na área de dados do Spock); estável entre repetições do preparo.</param>
/// <param name="Kind"><c>local</c> (worktree de um projeto da pessoa) ou <c>clone</c> (clone gerenciado pelo Spock).</param>
/// <param name="BaseRef">De onde a branch foi cortada: <c>origin/develop</c> (versão do servidor) ou <c>develop</c> (a local).</param>
/// <param name="Index">Se o índice do Spock para este projeto leu o commit-base; nulo quando a conferência não rodou.</param>
/// <param name="BaseFreshness"><c>fetched</c> (buscada agora), <c>offline</c> (a busca falhou: última versão conhecida), <c>skipped</c> (sem remoto ou sem busca pedida), <c>resumed</c> (ambiente já existente).</param>
public sealed record PreparedWorkspace(
    string WorkspaceId, string Kind, string ProjectId, string? RepositoryUrl, string BaseBranch, string BaseRef, string? BaseCommit,
    string WorkBranch, string WorkingDirectory, string BriefPath, bool Created, OriginalTreeState? OriginalTree, string BaseFreshness,
    ProjectHarness Harness, IReadOnlyList<string> Warnings, IndexFreshness? Index = null, IntelligenceCarry? Intelligence = null);

public sealed record PreparationOutcome(
    string State, PreparedWorkspace? Workspace, RepositoryResolution? Resolution, PreparationDecision? Decision, string? Code, string? Message,
    IReadOnlyList<PreparationStep> Steps);

public static class BaseSourceChoices
{
    public const string Remote = "remote";
    public const string Local = "local";
}

/// <param name="BaseBranch">Opcional: uma branch existente a usar como base no lugar de develop/master/main.</param>
/// <param name="BaseSource"><c>remote</c> ou <c>local</c>, para resolver o caso em que a base local tem commits que o servidor não tem.</param>
/// <param name="Fetch">Falso: não consulta o servidor (trabalha com o que já está no computador).</param>
/// <param name="Submodules">Verdadeiro: baixa os submódulos (só de github.com) na pasta da tarefa, depois de criá-la. Padrão: não baixa.</param>
/// <param name="Lfs">Verdadeiro: baixa os arquivos do Git LFS (até o limite de tamanho) na pasta da tarefa. Padrão: não baixa.</param>
/// <param name="PersistIntelligence">Falso: não leva o Harness, as regras e o MCP da pasta do projeto para a branch da tarefa. Padrão: leva, num commit só deles.</param>
public sealed record PrepareRequest(
    RepositoryRequest Target, string WorkBranch, string Brief, string? BaseBranch, string? BaseSource, bool Fetch, bool Submodules = false, bool Lfs = false,
    bool PersistIntelligence = true);

/// <summary>O texto que o Spock escreve no começo do pedido ao agente: o contrato em linguagem que o agente segue.</summary>
public static class WorkspaceContract
{
    public static string Render(PreparedWorkspace workspace, string projectName) =>
        string.Join('\n', Lines(workspace, projectName));

    private static IEnumerable<string> Lines(PreparedWorkspace workspace, string projectName)
    {
        yield return "# Ambiente desta tarefa (gerado pelo Spock; não edite)";
        yield return "";
        yield return $"- Projeto: {projectName} ({workspace.ProjectId})";
        yield return workspace.RepositoryUrl is null ? "- Repositório: local, sem remoto" : $"- Repositório: {workspace.RepositoryUrl}";
        yield return $"- Pasta de trabalho: {workspace.WorkingDirectory}";
        yield return $"- Branch de trabalho: {workspace.WorkBranch}";
        yield return $"- Branch-base: {workspace.BaseBranch} ({workspace.BaseRef}, commit {Short(workspace.BaseCommit)})";
        yield return $"- Destino do PR: abra o PR contra a branch {workspace.BaseBranch}, a base desta tarefa (não contra a branch principal do repositório).";
        yield return $"- Identificador do ambiente: {workspace.WorkspaceId}";
        foreach (var line in IndexLine(workspace.Index)) yield return line;
        yield return "";
        yield return "Regras deste ambiente:";
        yield return "- Trabalhe somente na pasta de trabalho acima. Não abra nem altere a pasta original do projeto nem outro projeto.";
        yield return "- Faça commits só na branch de trabalho. Não altere a branch-base e não use push --force.";
        yield return "- Não apague este ambiente; quando a entrega estiver publicada, a pessoa pede ao Spock que o limpe.";
        if (workspace.Intelligence is { State: not CarryStates.NotApplied })
            foreach (var line in IntelligenceNarrative.ContractLines(workspace.Intelligence)) yield return line;
        else if (workspace.Harness.Versioning is { IsMissing: true } missing)
            yield return $"- O Harness do Spock ({string.Join(", ", missing.MissingFiles.Take(6))}) não está versionado na base e não existe nesta pasta. Não o copie da pasta original nem o recrie: ele não deve entrar em commit. Se o seu trabalho depender dele, pare e avise a pessoa.";
        yield return "";
        yield return "---";
        yield return "";
    }

    // Só entra quando o índice não é de confiança: dizer "atual" em todo pedido seria ruído.
    private static IEnumerable<string> IndexLine(IndexFreshness? index) =>
        index is null or { State: IndexStates.Current } ? [] : [$"- Índice do Spock: {index.Message}"];

    private static string Short(string? commit) => commit is { Length: > 10 } ? commit[..10] : commit ?? "desconhecido";
}
