using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Integrations;
using Mariliz.Application.Protocol;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;

namespace Mariliz.Application.Tests;

// taskenv.agent pelo manipulador do protocolo: a tela pergunta o andamento do agente e recebe o que o motor viu, em camelCase, com o formato que o Zod da interface espera.
public sealed class AgentActivityProtocolTests : IDisposable
{
    private const string Branch = "spock/feat/APP-1-painel";
    private readonly RepositoryRig _rig = new();

    public void Dispose() => _rig.Dispose();

    private TaskEnvironmentRequestHandler Handler() =>
        new(_rig.Tasks, new AgentActivityService(_rig.Tasks, _rig.Runner, new LocalFileSystem(), _rig.Project.DataDir, _rig.Clock));

    private static RequestParams Asked(string projectId, string branch) => new(new JsonObject { ["projectId"] = projectId, ["branch"] = branch });

    [Fact]
    public async Task A_tela_pergunta_e_recebe_o_estado_do_agente_no_formato_que_ela_valida()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        await _rig.PrepareAsync(Branch);

        var result = await Handler().HandleAsync(ProtocolMethods.TaskEnvironmentAgent, Asked(_rig.ProjectId, Branch), CancellationToken.None);

        var agent = result["agent"]!.AsObject();
        Assert.Equal(("none", true, Branch), (agent["status"]!.GetValue<string>(), agent["environmentReady"]!.GetValue<bool>(), agent["branch"]!.GetValue<string>()));
        Assert.Equal(0, agent["work"]!["commitsAhead"]!.GetValue<int>());
        Assert.Null(agent["pullRequest"]);
        Assert.Equal(20, agent["stallAfterMinutes"]!.GetValue<int>());
        Assert.NotEmpty(agent["limitations"]!.AsArray());
    }

    [Fact]
    public void O_metodo_e_da_pessoa_e_nunca_do_agente()
    {
        Assert.Contains(ProtocolMethods.TaskEnvironmentAgent, ProtocolMethods.TaskEnvironment);
        Assert.Equal(MethodRoles.Person, MethodRoles.Required(ProtocolMethods.TaskEnvironmentAgent));
    }

    [Fact]
    public void Fixture_de_contrato_do_andamento_do_agente()
    {
        var at = new DateTimeOffset(2026, 12, 18, 14, 0, 0, TimeSpan.Zero);
        var activity = new AgentActivity(
            "p-1", Branch, AgentStatuses.Completed, true, "claude-code", "Abri o PR da tarefa",
            at, at.AddMinutes(42), at.AddMinutes(42), 20, "spock/feat/APP-0-anterior", true,
            new AgentWork(true, 3, "a1b2c3d4e5f6", at.AddMinutes(40), 0, at.AddMinutes(40)),
            new AgentPullRequest(31, "https://example.test/pr/31", "open", "spock/feat/APP-0-anterior", Branch, "provider"),
            [new AgentMilestone(at, AgentPhases.Started, AgentSignalSources.Agent, "Lendo o ticket"), new AgentMilestone(at.AddMinutes(42), AgentPhases.Done, AgentSignalSources.Agent, "Abri o PR")],
            ["O Spock não vê o agente por dentro: só o git, o provedor e o que ele avisou."]);

        var text = new JsonObject { ["agent"] = IntegrationJson.Node(activity) }.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }).ReplaceLineEndings("\n");
        var path = ContractFiles.Path_("fixtures", "taskenv", "agent.json");
        if (Environment.GetEnvironmentVariable("MARILIZ_UPDATE_GOLDEN") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text + "\n");
            return;
        }

        Assert.True(text == File.ReadAllText(path).ReplaceLineEndings("\n").TrimEnd(),
            "taskenv.agent: a resposta mudou. Se foi deliberado, regenere com MARILIZ_UPDATE_GOLDEN=1 e ajuste o Zod da interface.");
    }
}
