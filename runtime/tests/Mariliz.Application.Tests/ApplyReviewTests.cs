using System.Text.Json.Nodes;
using Mariliz.Application.Tests.Support;

namespace Mariliz.Application.Tests;

// A revisão simples entra no fim do apply: o veredito fica no resultado e um achado grave não desfaz o que foi gravado.
public class ApplyReviewTests
{
    private static readonly string Token = "ghp_" + new string('q', 36);

    [Fact]
    public async Task Credencial_nas_alteracoes_reprova_dentro_do_apply_sem_desfazer_o_harness()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        project.Git("init", "-b", "main");
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-m", "inicio");
        project.Write("src/segredo.cs", "class Segredo { string Token = \"" + Token + "\"; }\n");

        var journey = new Journey(project, review: true);
        var result = await journey.ApplyAsync(await journey.PlanAsync());

        Assert.Equal("rejected", result["review"]!["verdict"]!.GetValue<string>());
        Assert.True(result["review"]!["blocking"]!.GetValue<int>() >= 1);
        Assert.Equal("completed_with_limitations", result["outcome"]!.GetValue<string>());
        Assert.False(result["rolledBack"]!.GetValue<bool>());
        Assert.True(result["lockWritten"]!.GetValue<bool>());
        Assert.Contains(result["pending"]!.AsArray().Select(item => item!.GetValue<string>()), text => text.StartsWith("Revisão de código reprovou:", StringComparison.Ordinal));
        Assert.Contains("review", result["steps"]!.AsArray().Select(step => step!["id"]!.GetValue<string>()));
        Assert.DoesNotContain(Token, result.ToJsonString());
        Assert.Contains("spock_review_changes", project.Read(".claude/skills/spock-harness-contract/SKILL.md"));
    }

    [Fact]
    public async Task Sem_repositorio_git_a_revisao_nao_roda_e_o_harness_permanece()
    {
        using var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project, review: true);

        var result = await journey.ApplyAsync(await journey.PlanAsync());

        Assert.Equal("not_run", result["review"]!["verdict"]!.GetValue<string>());
        Assert.Equal("REVIEW_NOT_A_REPOSITORY", result["review"]!["error"]!.GetValue<string>());
        Assert.NotEqual("failed", result["outcome"]!.GetValue<string>());
        Assert.False(result["rolledBack"]!.GetValue<bool>());
        Assert.True(result["lockWritten"]!.GetValue<bool>());
    }
}
