using System.Text.Json;
using System.Text.Json.Serialization;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

public static class PlanJson
{
    // Campo desconhecido num plano é erro, e não "ignorado": um plano que o motor não entende por inteiro não é executado.
    public static readonly JsonSerializerOptions Strict = new(IntegrationJson.Options) { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
}

/// <param name="Path">Relativo ao projeto.</param>
/// <param name="Plan">O plano normalizado; nulo quando o arquivo não é aceito.</param>
/// <param name="Hash">Do plano normalizado; nulo junto com <paramref name="Plan"/>.</param>
public sealed record AssessmentPlanProposal(string Path, AssessmentPlan? Plan, string? Hash, IReadOnlyList<PlanProblem> Problems, bool Valid);

/// <summary>
/// O plano de testes que o agente da sessão gravou no projeto. O motor não chamou modelo: só confere com o mesmo validador que
/// confere o plano gravado e mostra na tela, onde a pessoa revisa, edita e aprova. Gravar o arquivo não executa nada.
/// </summary>
public static class AssessmentPlanProposals
{
    public const int MaxCharacters = 128_000;

    public static string PathIn(IProjectFiles files) => HarnessNaming.Detect(files.FileExists, files.DirectoryExists).AssessmentPlan;

    public static AssessmentPlanProposal? Read(IProjectFiles files)
    {
        var path = PathIn(files);
        var text = files.ReadText(path);
        if (text is null) return null;
        if (text.Length > MaxCharacters)
            return Rejected(path, PlanProblems.Unreadable, "plan", $"O arquivo passa de {MaxCharacters} caracteres.");

        AssessmentPlan? plan;
        try
        {
            plan = JsonSerializer.Deserialize<AssessmentPlan>(text, PlanJson.Strict);
        }
        catch (JsonException failure)
        {
            // Só o caminho do campo: o texto do erro pode trazer pedaços do arquivo.
            return Rejected(path, PlanProblems.Unreadable, failure.Path ?? "plan", "O arquivo não segue o formato do plano: JSON inválido, campo desconhecido, ausente ou de tipo errado.");
        }

        var check = PlanValidator.Check(plan);
        return new AssessmentPlanProposal(path, check.Plan, check.Hash, check.Problems, check.Accepted);
    }

    private static AssessmentPlanProposal Rejected(string path, string code, string where, string message) =>
        new(path, null, null, [new PlanProblem(code, where, message)], false);
}

/// <summary>Lê a proposta do projeto, para a tela mostrá-la.</summary>
public sealed class AssessmentPlanProposalService(WorkspaceAuthorizer workspace, IProjectFilesFactory files)
{
    public AssessmentPlanProposal? Read(string projectId) => AssessmentPlanProposals.Read(files.Open(workspace.RequireRoot(projectId)));
}
