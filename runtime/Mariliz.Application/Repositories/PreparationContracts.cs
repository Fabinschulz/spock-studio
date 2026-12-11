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
/// <param name="BaseFreshness"><c>fetched</c> (buscada agora), <c>offline</c> (a busca falhou: última versão conhecida), <c>skipped</c> (sem remoto ou sem busca pedida), <c>resumed</c> (ambiente já existente).</param>
public sealed record PreparedWorkspace(
    string WorkspaceId, string Kind, string ProjectId, string? RepositoryUrl, string BaseBranch, string BaseRef, string? BaseCommit,
    string WorkBranch, string WorkingDirectory, string BriefPath, bool Created, OriginalTreeState? OriginalTree, string BaseFreshness,
    ProjectHarness Harness, IReadOnlyList<string> Warnings);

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
public sealed record PrepareRequest(RepositoryRequest Target, string WorkBranch, string Brief, string? BaseBranch, string? BaseSource, bool Fetch);

/// <summary>O texto que o Spock escreve no começo do pedido ao agente: o contrato em linguagem que o agente segue.</summary>
public static class WorkspaceContract
{
    public static string Render(PreparedWorkspace workspace, string projectName) =>
        string.Join('\n',
            "# Ambiente desta tarefa (gerado pelo Spock; não edite)",
            "",
            $"- Projeto: {projectName} ({workspace.ProjectId})",
            workspace.RepositoryUrl is null ? "- Repositório: local, sem remoto" : $"- Repositório: {workspace.RepositoryUrl}",
            $"- Pasta de trabalho: {workspace.WorkingDirectory}",
            $"- Branch de trabalho: {workspace.WorkBranch}",
            $"- Branch-base: {workspace.BaseBranch} ({workspace.BaseRef}, commit {Short(workspace.BaseCommit)})",
            $"- Identificador do ambiente: {workspace.WorkspaceId}",
            "",
            "Regras deste ambiente:",
            "- Trabalhe somente na pasta de trabalho acima. Não abra nem altere a pasta original do projeto nem outro projeto.",
            "- Faça commits só na branch de trabalho. Não altere a branch-base e não use push --force.",
            "- Não apague este ambiente; o Spock o limpa depois que a entrega estiver publicada.",
            "",
            "---",
            "");

    private static string Short(string? commit) => commit is { Length: > 10 } ? commit[..10] : commit ?? "desconhecido";
}
