using Mariliz.Application.Integrations;

namespace Mariliz.Application.Preflight;

internal sealed record CapabilityInfo(string Id, string Group, string Label);

// Quais capacidades cada propósito pede e se a falta de cada uma impede o propósito. Só entra o que é relevante: a lista de quem vai
// apenas ler tarefas não tem nada de GitHub.
internal static class PreflightCatalog
{
    public static readonly IReadOnlyList<CapabilityInfo> Capabilities =
    [
        new(PreflightCapabilities.JiraConnected, "jira", "Jira conectado"),
        new(PreflightCapabilities.JiraReadItem, "jira", "Ler a tarefa no Jira"),
        new(PreflightCapabilities.JiraReadComments, "jira", "Ler os comentários da tarefa"),
        new(PreflightCapabilities.JiraReadAttachments, "jira", "Ler e baixar os anexos da tarefa"),
        new(PreflightCapabilities.GitConnected, "git", "GitHub conectado"),
        new(PreflightCapabilities.GitRepositoryAccess, "git", "Acesso ao repositório do projeto"),
        new(PreflightCapabilities.GitPush, "git", "Criar branch e enviar commits"),
        new(PreflightCapabilities.GitOpenPullRequest, "git", "Abrir pull request"),
        new(PreflightCapabilities.GitApprovePullRequest, "git", "Aprovar pull request"),
        new(PreflightCapabilities.ModelWorkflow, "model", "Modelo para os fluxos de engenharia"),
        new(PreflightCapabilities.ModelJudge, "model", "Modelo para o juiz"),
        new(PreflightCapabilities.AgentMcp, "agent", "Spock registrado no agente (MCP)"),
        new(PreflightCapabilities.AgentCli, "agent", "Agente instalado neste computador"),
        new(PreflightCapabilities.HarnessPolicyHook, "harness", "Hook de política (o agente não dá merge)"),
        new(PreflightCapabilities.HarnessVersioned, "harness", "Harness do Spock na base da tarefa")
    ];

    // true: a falta impede; false: só avisa.
    private static readonly Dictionary<string, Dictionary<string, bool>> ByPurpose = new(StringComparer.Ordinal)
    {
        [PreflightPurposes.ReadTasks] = new(StringComparer.Ordinal)
        {
            [PreflightCapabilities.JiraConnected] = true,
            [PreflightCapabilities.JiraReadItem] = true,
            [PreflightCapabilities.JiraReadComments] = false,
            [PreflightCapabilities.JiraReadAttachments] = false
        },
        // A regra do dono: a tarefa é lida inteira (descrição, comentários e anexos) antes de qualquer desenvolvimento.
        [PreflightPurposes.Implement] = new(StringComparer.Ordinal)
        {
            [PreflightCapabilities.JiraConnected] = true,
            [PreflightCapabilities.JiraReadItem] = true,
            [PreflightCapabilities.JiraReadComments] = true,
            [PreflightCapabilities.JiraReadAttachments] = true,
            [PreflightCapabilities.GitConnected] = true,
            [PreflightCapabilities.GitRepositoryAccess] = true,
            [PreflightCapabilities.ModelWorkflow] = false,
            [PreflightCapabilities.AgentMcp] = true,
            [PreflightCapabilities.AgentCli] = true,
            [PreflightCapabilities.HarnessPolicyHook] = false,
            // Só avisa: o ambiente é criado e o agente pode trabalhar, mas sem o MCP e os hooks do Spock até a pessoa commitar o Harness.
            [PreflightCapabilities.HarnessVersioned] = false
        },
        [PreflightPurposes.DeliverPr] = new(StringComparer.Ordinal)
        {
            [PreflightCapabilities.GitConnected] = true,
            [PreflightCapabilities.GitRepositoryAccess] = true,
            [PreflightCapabilities.GitPush] = true,
            [PreflightCapabilities.GitOpenPullRequest] = true,
            [PreflightCapabilities.GitApprovePullRequest] = false,
            [PreflightCapabilities.HarnessPolicyHook] = true
        },
        [PreflightPurposes.Qa] = new(StringComparer.Ordinal)
        {
            [PreflightCapabilities.JiraConnected] = true,
            [PreflightCapabilities.JiraReadItem] = true,
            [PreflightCapabilities.JiraReadComments] = false,
            [PreflightCapabilities.JiraReadAttachments] = false,
            [PreflightCapabilities.ModelJudge] = true,
            [PreflightCapabilities.AgentMcp] = false
        }
    };

    /// <summary>A união dos propósitos: uma capacidade é obrigatória se algum propósito pedido a exige.</summary>
    public static Dictionary<string, bool> Requirements(IEnumerable<string> purposes)
    {
        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var purpose in purposes)
        {
            foreach (var (capability, required) in ByPurpose[purpose])
                result[capability] = result.GetValueOrDefault(capability) || required;
        }
        return result;
    }
}
