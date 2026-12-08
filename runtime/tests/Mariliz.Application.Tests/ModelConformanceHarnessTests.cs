using Mariliz.Application.Engineering;
using Mariliz.Application.Harness;
using Mariliz.Application.Models;
using Mariliz.Application.Quality;
using Mariliz.Application.Quality.Conformance;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Tests.Support;
using Mariliz.Core.Policy;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// Com o Harness aplicado de verdade: o texto que vai ao modelo é o que o plano gravou no projeto, e a regra que a pessoa editou fica de fora.
public sealed class ModelConformanceHarnessTests
{
    private const string Violation = "backend/src/App/Servico.cs";

    private static async Task<(TempProject Project, LocalEngine Engine, string ProjectId)> AppliedProjectAsync()
    {
        var project = TempProject.Dotnet();
        SpecificationFixture.Install(project);
        var journey = new Journey(project);
        await journey.ApplyAsync(await journey.PlanAsync());
        project.Git("init", "-b", "main");
        project.Git("add", "-A");
        project.Git("-c", "commit.gpgsign=false", "commit", "-m", "harness");
        var engine = LocalEngine.Create(project.DataDir, (_, _, _, _, _) => { }, rememberWorkspaces: false);
        return (project, engine, engine.Workspace.Authorize(project.Root).Project!.ProjectId);
    }

    private static CodeReviewService Service(TempProject project, LocalEngine engine, ScriptedIntentChat chat)
    {
        var files = new TestFilesFactory();
        var gateway = new ModelGateway(new FakeModelSettings(true), new UnusedModelTransport(), chat: chat);
        return new CodeReviewService(engine.Workspace, new GitChangeReader(new SystemProcessRunner(), files), new FileReviewStore(project.DataDir), new FakeClock(), files, new MemoryAudit(),
            harness: new HarnessStatusService(engine.Workspace, files, new FakeClock()), modelReviewer: new ModelReviewer(gateway));
    }

    private static bool IsConformance(ChatRequest request) =>
        request.Messages.Single(message => message.Role == "system").Content.Contains("regras e skills do projeto", StringComparison.Ordinal);

    [Fact]
    public async Task O_texto_das_regras_gravadas_pelo_harness_vai_ao_modelo_e_a_quebra_citada_e_conferida()
    {
        var (project, engine, projectId) = await AppliedProjectAsync();
        using var _ = project;
        project.Write(Violation, "class Servico\n{\n    int Total() => repositorio.ObterAsync().Result;\n}\n");
        var chat = new ScriptedIntentChat
        {
            Reply = request => IsConformance(request)
                ? """{"findings":[{"rule":"mariliz.rule.stack-dotnet","quote":"Do not block on tasks","file":"backend/src/App/Servico.cs","line":3,"title":"Bloqueio em Task","explanation":"A linha usa .Result em vez de await.","excerpt":"repositorio.ObterAsync().Result"}]}"""
                : """{"findings":[]}"""
        };

        var review = await Service(project, engine, chat).ReviewWorkingTreeAsync(projectId, new ReviewOptions(UseModel: true, CheckConformance: true), CancellationToken.None);

        var sent = chat.Seen.Single(IsConformance).Messages.Single(message => message.Role == "user").Content;
        Assert.Contains("### mariliz.rule.stack-dotnet (regra do Harness)", sent, StringComparison.Ordinal);
        Assert.Contains("Do not block on tasks", sent, StringComparison.Ordinal);
        Assert.Contains("### mariliz.rule.general (regra do Harness)", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", sent, StringComparison.Ordinal);
        Assert.DoesNotContain("mariliz.rule.repo-commands", sent, StringComparison.Ordinal);

        var report = review.Conformance!;
        Assert.Equal(ModelRunStates.Used, report.Run.State);
        Assert.Equal("mariliz.rule.stack-dotnet", Assert.Single(report.Findings).RuleId);
        Assert.Contains("mariliz.rule.stack-dotnet", report.RulesSent);
        Assert.Empty(report.Omissions);
        var finding = Assert.Single(review.Findings, item => item.RuleId == ReviewRules.Conformance);
        Assert.False(ReviewJudges.IsBlocking(finding));
    }

    [Fact]
    public async Task Regra_do_harness_que_a_pessoa_editou_nao_vai_ao_modelo_e_o_relatorio_diz_qual_ficou_fora()
    {
        var (project, engine, projectId) = await AppliedProjectAsync();
        using var _ = project;
        project.Write(HarnessNaming.Spock.RuleGeneral, project.Read(HarnessNaming.Spock.RuleGeneral) + "\n- regra minha, nao do harness\n");
        project.Write(Violation, "class Servico { }\n");
        var chat = new ScriptedIntentChat { Reply = _ => """{"findings":[]}""" };

        var review = await Service(project, engine, chat).ReviewWorkingTreeAsync(projectId, new ReviewOptions(UseModel: true, CheckConformance: true), CancellationToken.None);

        var sent = chat.Seen.Single(IsConformance).Messages.Single(message => message.Role == "user").Content;
        var rubric = sent[..sent.IndexOf("</rubrica>", StringComparison.Ordinal)];
        Assert.DoesNotContain("regra minha", rubric, StringComparison.Ordinal);
        Assert.DoesNotContain("### mariliz.rule.general", rubric, StringComparison.Ordinal);
        Assert.DoesNotContain(Catalog.RuleGeneral, review.Conformance!.RulesSent);
        var omission = Assert.Single(review.Conformance.Omissions);
        Assert.Equal((Catalog.RuleGeneral, RubricOmissionReasons.Modified), (omission.Id, omission.Reason));
    }

    [Fact]
    public async Task Regra_de_stack_cujo_paths_nao_casa_com_a_alteracao_nao_vai_ao_modelo()
    {
        var (project, engine, projectId) = await AppliedProjectAsync();
        using var _ = project;
        project.Write("backend/README.md", "# api\n");
        var chat = new ScriptedIntentChat { Reply = _ => """{"findings":[]}""" };

        var review = await Service(project, engine, chat).ReviewWorkingTreeAsync(projectId, new ReviewOptions(UseModel: true, CheckConformance: true), CancellationToken.None);

        var report = review.Conformance!;
        Assert.DoesNotContain(Catalog.RuleStackDotnet, report.RulesSent);
        Assert.True(report.RulesNotApplicable >= 1);
        var sent = chat.Seen.SingleOrDefault(IsConformance)?.Messages.Single(message => message.Role == "user").Content ?? "";
        Assert.DoesNotContain("### mariliz.rule.stack-dotnet", sent, StringComparison.Ordinal);
    }
}
