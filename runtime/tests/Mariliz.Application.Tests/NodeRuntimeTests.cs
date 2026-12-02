using Mariliz.Application.Databases;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Tests;

// O DBHub 2.x exige Node.js 22.5 ou mais novo: o motor confere antes de iniciá-lo e a tela mostra o mesmo estado.
internal sealed class NodeFake(string output, int exitCode = 0, bool notFound = false, bool timedOut = false) : IProcessRunner
{
    public List<ProcessSpec> Calls { get; } = [];

    public Task<ProcessResult> RunAsync(ProcessSpec spec, CancellationToken ct)
    {
        Calls.Add(spec);
        return Task.FromResult(new ProcessResult(notFound ? -1 : exitCode, output, "", timedOut, notFound));
    }
}

public sealed class NodeRuntimeTests
{
    [Theory]
    [InlineData("v22.5.0\n", "22.5.0")]
    [InlineData("v24.1.0\r\n", "24.1.0")]
    [InlineData("22.12.3", "22.12.3")]
    [InlineData("(node:1) ExperimentalWarning: algo\nv22.5.1\n", "22.5.1")]
    [InlineData("v24.0.0-nightly20260101abc\n", "24.0.0")]
    public void A_versao_do_node_se_le_de_varios_formatos(string output, string expected) =>
        Assert.Equal(Version.Parse(expected), NodeRuntime.Parse(output));

    [Theory]
    [InlineData("")]
    [InlineData("   \n")]
    [InlineData("node: command not found")]
    [InlineData("v22.5")]
    [InlineData("v99999999999.1.1")]
    [InlineData("python 3.12.1")]
    public void Lixo_nao_vira_versao(string output) => Assert.Null(NodeRuntime.Parse(output));

    [Fact]
    public async Task Node_ausente_antigo_no_limite_e_novo_recebem_o_estado_certo()
    {
        var missing = await NodeRuntime.CheckAsync(new NodeFake("", notFound: true), ".", CancellationToken.None);
        var old = await NodeRuntime.CheckAsync(new NodeFake("v20.11.1\n"), ".", CancellationToken.None);
        var justBelow = await NodeRuntime.CheckAsync(new NodeFake("v22.4.9\n"), ".", CancellationToken.None);
        var limit = await NodeRuntime.CheckAsync(new NodeFake("v22.5.0\n"), ".", CancellationToken.None);
        var recent = await NodeRuntime.CheckAsync(new NodeFake("v24.1.0\n"), ".", CancellationToken.None);

        Assert.Equal((NodeState.Missing, null, false), (missing.State, missing.Version, missing.Usable));
        Assert.Equal("Node ausente: o DBHub exige Node.js 22.5.0 ou mais novo e o comando node não foi encontrado no PATH", missing.Message);
        Assert.Equal((NodeState.TooOld, "20.11.1"), (old.State, old.Version));
        Assert.Equal("Node 20.11.1: o DBHub exige 22.5.0 ou mais novo", old.Message);
        Assert.Equal(NodeState.TooOld, justBelow.State);
        Assert.Equal((NodeState.Ok, "22.5.0", true), (limit.State, limit.Version, limit.Usable));
        Assert.Equal("Node 24.1.0, ok", recent.Message);
    }

    [Fact]
    public async Task Saida_ilegivel_travada_ou_com_erro_nao_conta_como_node_bom()
    {
        foreach (var fake in new[] { new NodeFake("lixo"), new NodeFake("", timedOut: true), new NodeFake("v24.1.0\n", exitCode: 1) })
        {
            var status = await NodeRuntime.CheckAsync(fake, ".", CancellationToken.None);
            Assert.Equal(NodeState.Unreadable, status.State);
            Assert.False(status.Usable);
        }
    }

    // Só leitura: o executável do PATH, sem shell, sem variável extra e com prazo curto (o executor do motor já tira os segredos do ambiente).
    [Fact]
    public async Task A_consulta_so_pergunta_a_versao_com_prazo_curto_e_sem_segredos()
    {
        var fake = new NodeFake("v24.1.0\n");

        await NodeRuntime.CheckAsync(fake, "C:/projeto", CancellationToken.None);

        var spec = Assert.Single(fake.Calls);
        Assert.Equal("node", spec.Executable);
        Assert.Equal(["--version"], spec.Arguments);
        Assert.Equal("C:/projeto", spec.WorkingDirectory);
        Assert.True(spec.Timeout <= TimeSpan.FromSeconds(10));
        Assert.Null(spec.InheritedSecrets);
        Assert.Null(spec.Environment);
        Assert.Null(spec.StandardInput);
    }

    [Theory]
    [InlineData("", true, "Node ausente")]
    [InlineData("v20.11.1\n", false, "encontrei o Node 20.11.1 e ele exige 22.5.0 ou mais novo")]
    [InlineData("v22.4.0\n", false, "encontrei o Node 22.4.0")]
    public async Task O_spock_db_nao_inicia_o_dbhub_quando_o_node_nao_serve(string output, bool notFound, string expected)
    {
        var said = new List<string>();

        var exit = await NodeRuntime.RefuseUnlessUsableAsync(new NodeFake(output, notFound: notFound), ".", said.Add, CancellationToken.None);

        Assert.Equal(3, exit);
        var message = Assert.Single(said);
        Assert.StartsWith("O DBHub não foi iniciado:", message);
        Assert.Contains(expected, message);
    }

    [Theory]
    [InlineData("v22.5.0\n")]
    [InlineData("v24.1.0\n")]
    public async Task O_spock_db_segue_quando_o_node_serve_e_nao_escreve_nada(string output)
    {
        var said = new List<string>();

        Assert.Null(await NodeRuntime.RefuseUnlessUsableAsync(new NodeFake(output), ".", said.Add, CancellationToken.None));
        Assert.Empty(said);
    }
}
