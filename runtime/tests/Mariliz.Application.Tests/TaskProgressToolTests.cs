using System.Text.Json.Nodes;
using Mariliz.Application.Mcp;
using Mariliz.Application.TaskEnvironments;
using Mariliz.Application.Tests.Support;
using Mariliz.Infrastructure;
using Mariliz.Infrastructure.Mcp;

namespace Mariliz.Application.Tests;

// spock_task_progress pelo servidor MCP de verdade: o agente avisa o andamento na pasta do ambiente da tarefa (ou diz a branch) e o aviso vale como o contrato manda.
// A chamada de qualquer outra ferramenta nessa pasta renova o sinal de vida.
public sealed class TaskProgressToolTests : IDisposable
{
    private const string Branch = "spock/feat/APP-1-painel";
    private readonly RepositoryRig _rig = new();
    private string _worktree = "";

    public void Dispose() => _rig.Dispose();

    private async Task PrepareAsync()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();
        var outcome = await _rig.PrepareAsync(Branch);
        _worktree = outcome.Workspace!.WorkingDirectory;
    }

    private AgentActivityService Activity() => new(_rig.Tasks, _rig.Runner, new LocalFileSystem(), _rig.Project.DataDir, _rig.Clock);

    private JsonObject Call(string workingDirectory, JsonObject arguments)
    {
        var tool = new TaskProgressTool(() => _rig.Workspace, Activity(), workingDirectory, McpScope.For(_rig.Project.Root), _rig.Audit);
        var server = new McpServer("1.2.3", tool.Tools(), _rig.Audit);
        return McpWire.Exchange(server, McpWire.Initialize(client: "claude-code"), McpWire.Initialized,
            McpWire.Request(1, "tools/call", new JsonObject { ["name"] = TaskProgressTool.Name, ["arguments"] = arguments }))[^1]["result"]!.AsObject();
    }

    private static bool IsError(JsonObject result) => result["isError"]?.GetValue<bool>() == true;

    [Fact]
    public async Task Na_pasta_do_ambiente_a_tarefa_se_identifica_sozinha_e_o_aviso_vale_pelo_contrato()
    {
        await PrepareAsync();

        var result = Call(_worktree, new JsonObject { ["phase"] = "started", ["note"] = "Lendo o ticket" });

        Assert.False(IsError(result));
        var structured = result["structuredContent"]!.AsObject();
        McpContracts.AssertValid(TaskProgressTool.Name, structured);
        Assert.Equal((Branch, "started"), (structured["branch"]!.GetValue<string>(), structured["phase"]!.GetValue<string>()));
        var record = Activity().RecordOf(_rig.ProjectId, Branch)!;
        Assert.Equal(("Lendo o ticket", "claude-code"), (record.Milestones[0].Note, record.Agent));
        Assert.Equal(AgentSignalSources.Agent, record.Milestones[0].Source);
    }

    [Fact]
    public async Task Terminar_com_o_pull_request_guarda_numero_e_endereco_e_a_tarefa_fica_concluida()
    {
        await PrepareAsync();

        var result = Call(_worktree, new JsonObject { ["phase"] = "done", ["note"] = "Abri o PR", ["prNumber"] = 31, ["prUrl"] = "https://example.test/pr/31" });

        Assert.False(IsError(result));
        var activity = await Activity().ReadAsync(_rig.ProjectId, Branch, CancellationToken.None);
        Assert.Equal((AgentStatuses.Completed, 31), (activity.Status, activity.PullRequest!.Number));
    }

    [Fact]
    public async Task Fora_da_pasta_do_ambiente_precisa_da_branch_e_o_endereco_http_e_recusado()
    {
        await PrepareAsync();

        var withoutBranch = Call(_rig.Project.Root, new JsonObject { ["phase"] = "started" });
        var withBranch = Call(_rig.Project.Root, new JsonObject { ["phase"] = "progress", ["branch"] = Branch, ["note"] = "No terminal" });
        var insecure = Call(_worktree, new JsonObject { ["phase"] = "done", ["prNumber"] = 1, ["prUrl"] = "http://example.test/pr/1" });

        Assert.True(IsError(withoutBranch));
        Assert.Contains("não é o ambiente", withoutBranch["content"]![0]!["text"]!.GetValue<string>());
        Assert.False(IsError(withBranch));
        Assert.True(IsError(insecure));
    }

    [Fact]
    public async Task Segredo_na_nota_e_recusado_e_nada_e_gravado()
    {
        await PrepareAsync();

        var result = Call(_worktree, new JsonObject { ["phase"] = "progress", ["note"] = "token ghp_abcdefghijklmnopqrstuvwxyz0123456789" });

        Assert.True(IsError(result));
        Assert.Null(Activity().RecordOf(_rig.ProjectId, Branch));
    }

    [Fact]
    public void Sem_ambiente_preparado_a_ferramenta_diz_que_nao_achou_onde_guardar()
    {
        _rig.Lab.InitWithOrigin(_rig.Project.Root, "develop");
        _rig.Authorize();

        var result = Call(_rig.Project.Root, new JsonObject { ["phase"] = "started", ["branch"] = Branch });

        Assert.True(IsError(result));
        Assert.Contains("ambiente isolado", result["content"]![0]!["text"]!.GetValue<string>());
    }

    [Fact]
    public void O_catalogo_oferece_a_ferramenta_como_gravadora_e_o_nome_do_guia_confere()
    {
        Assert.Contains(McpCatalog.Fixed, info => info.Name == TaskProgressTool.Name && !info.ReadOnly);
        Assert.Contains(McpToolGuide.Entries, entry => entry.Name == TaskProgressTool.Name);
    }
}
