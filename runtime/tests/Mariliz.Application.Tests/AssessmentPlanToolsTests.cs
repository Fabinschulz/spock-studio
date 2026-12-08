using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.Quality.Assessment;
using Mariliz.Application.Tests.Support;
using Mariliz.Application.Workspace;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// T4 no modo Sessão: o agente escreve o plano de testes, o motor só confere e a pessoa aprova na tela. Nada daqui executa.
public sealed class AssessmentPlanToolsTests : IDisposable
{
    private const string PlanFile = ".spock/assessment-plan.json";
    private readonly TempProject _project = new();
    private readonly WorkspaceAuthorizer _workspace;
    private readonly string _projectId;

    public AssessmentPlanToolsTests()
    {
        _workspace = new WorkspaceAuthorizer(new LocalWorkspaceFileSystem(), new FileWorkspaceRegistry(_project.DataDir));
        _projectId = _workspace.Authorize(_project.Root).Project!.ProjectId;
    }

    public void Dispose() => _project.Dispose();

    private AssessmentPlanTools Tools() =>
        new(() => _workspace, new TestFilesFactory(), _project.Root, McpScope.Of(_projectId));

    private McpTool Tool(string name) => Tools().Tools().Single(tool => tool.Info.Name == name);

    private static Task<McpReply> Call(McpTool tool) => McpContracts.ReplyAsync(tool, new McpCall([], "teste", CancellationToken.None));

    private const string Valid = """
        {
          "contract": "quality.plan.v1",
          "scenarios": [
            {
              "id": "abrir-painel",
              "title": "Abrir o painel",
              "steps": [
                { "kind": "open", "path": "/" },
                { "kind": "wait_visible", "target": { "by": "role", "role": "heading", "value": "Painel" } }
              ],
              "writes": []
            }
          ]
        }
        """;

    [Fact]
    public async Task Preparar_entrega_o_vocabulario_e_onde_gravar_sem_gravar_nem_executar_nada()
    {
        var reply = await Call(Tool(AssessmentPlanTools.PrepareTool));

        Assert.Contains(Path.Combine(_project.Root, ".spock", "assessment-plan.json"), reply.Text);
        Assert.Contains("wait_visible", reply.Text);
        Assert.Contains("nunca escreva usuário nem senha", reply.Text);
        Assert.DoesNotContain("Já existe um plano", reply.Text);
        Assert.False(File.Exists(Path.Combine(_project.Root, ".spock", "assessment-plan.json")));
        Assert.Equal(StepKinds.All, reply.Structured!["stepKinds"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.All(Tools().Tools(), tool => Assert.False(tool.Info.OpenWorld));
    }

    // O exemplo do guia é o primeiro que o agente copia: se o motor o recusasse, o guia estaria mentindo.
    [Fact]
    public async Task O_exemplo_do_guia_passa_na_conferencia()
    {
        var guide = (await Call(Tool(AssessmentPlanTools.PrepareTool))).Structured!["guide"]!.GetValue<string>();
        var start = guide.IndexOf("```json", StringComparison.Ordinal) + "```json".Length;
        var example = guide[start..guide.IndexOf("```", start, StringComparison.Ordinal)];
        _project.Write(PlanFile, example);

        var reply = await Call(Tool(AssessmentPlanTools.CheckTool));

        Assert.True(reply.Structured!["valid"]!.GetValue<bool>(), reply.Text);
    }

    [Fact]
    public async Task Conferir_diz_o_que_falta_cada_problema_e_depois_aponta_a_tela()
    {
        var nothing = await Call(Tool(AssessmentPlanTools.CheckTool));
        _project.Write(PlanFile, """{ "contract": "quality.plan.v1", "scenarios": [ { "id": "a", "title": "A", "steps": [ { "kind": "open", "path": "/" } ] } ] }""");
        var failing = await Call(Tool(AssessmentPlanTools.CheckTool));
        _project.Write(PlanFile, Valid);
        var passing = await Call(Tool(AssessmentPlanTools.CheckTool));

        Assert.Contains("Nenhum plano gravado em", nothing.Text);
        Assert.False(nothing.Structured!["found"]!.GetValue<bool>());
        Assert.False(failing.Structured!["valid"]!.GetValue<bool>());
        Assert.Contains("scenarios[0]", failing.Text);
        Assert.Equal(PlanProblems.NoExpectation, failing.Structured["problems"]![0]!["code"]!.GetValue<string>());
        Assert.True(passing.Structured!["valid"]!.GetValue<bool>());
        Assert.Equal(1, passing.Structured["scenarios"]!.GetValue<int>());
        Assert.Equal(2, passing.Structured["steps"]!.GetValue<int>());
        Assert.Contains("tela Qualidade", passing.Text);
    }

    [Fact]
    public async Task Arquivo_que_nao_segue_o_formato_volta_como_problema_sem_citar_o_conteudo()
    {
        _project.Write(PlanFile, """{ "contract": "quality.plan.v1", "scenarios": [], "segredo-do-cliente": "hunter2" }""");

        var reply = await Call(Tool(AssessmentPlanTools.CheckTool));

        Assert.False(reply.Structured!["valid"]!.GetValue<bool>());
        Assert.Equal(PlanProblems.Unreadable, reply.Structured["problems"]![0]!["code"]!.GetValue<string>());
        Assert.DoesNotContain("hunter2", reply.Text);
    }

    [Fact]
    public void A_proposta_e_o_plano_normalizado_com_o_mesmo_hash_que_a_tela_vai_aprovar()
    {
        _project.Write(PlanFile, Valid);

        var proposal = AssessmentPlanProposals.Read(new TestFilesFactory().Open(_project.Root))!;

        Assert.True(proposal.Valid);
        Assert.Equal(PlanHash.Of(proposal.Plan!), proposal.Hash);
    }
}
