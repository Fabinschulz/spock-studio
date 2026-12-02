using Mariliz.Application.Execution;
using Mariliz.Application.Models;

namespace Mariliz.Application.Tests;

public class JournalModelUsageTests
{
    [Fact]
    public void Acumular_soma_os_totais_e_agrupa_a_linha_por_finalidade_provedor_e_modelo()
    {
        var usage = new JournalModelUsage();

        usage.Add(ModelPurposes.Workflow, "gpt-4o-mini", 1, 100, 10);
        usage.Add(ModelPurposes.Workflow, "gpt-4o-mini", 2, 300, 30);
        usage.Add(ModelPurposes.Judge, "gpt-4o-mini", 1, 50, 5);
        usage.Add(ModelPurposes.Judge, "claude-sonnet-5-5", 1, 70, 7);

        Assert.Equal((5, 520, 52), (usage.Calls, usage.InputTokens, usage.OutputTokens));
        Assert.Equal(
            [("workflow", "openai", "gpt-4o-mini", 3, 400, 40), ("judge", "openai", "gpt-4o-mini", 1, 50, 5), ("judge", "anthropic", "claude-sonnet-5-5", 1, 70, 7)],
            usage.Lines.Select(line => (line.Purpose, line.Provider, line.Model, line.Calls, line.InputTokens, line.OutputTokens)));
        Assert.Equal((usage.Calls, usage.InputTokens, usage.OutputTokens),
            (usage.Lines.Sum(line => line.Calls), usage.Lines.Sum(line => line.InputTokens), usage.Lines.Sum(line => line.OutputTokens)));
    }

    [Fact]
    public void Um_modelo_fora_da_lista_de_provedores_entra_com_o_provedor_nulo_em_vez_de_inventado()
    {
        var usage = new JournalModelUsage();

        usage.Add(ModelPurposes.Workflow, "modelo-que-nao-existe", 1, 10, 1);

        Assert.Null(Assert.Single(usage.Lines).Provider);
    }

    [Fact]
    public void As_chamadas_do_proxy_viram_uma_linha_por_finalidade_do_motor_e_nao_do_agente()
    {
        var usage = new JournalModelUsage();

        usage.Add(
        [
            new ModelCallRecord("planner", "plan", "gpt-4o-mini", "v", "h", 400, 100),
            new ModelCallRecord("planner", "architecture", "gpt-4o-mini", "v", "h", 200, 50),
            new ModelCallRecord("judge", "judge", "gpt-4o", "v", "h", 300, 60),
            new ModelCallRecord("investigator", "investigate", "gpt-4o-mini", "v", "h", 100, 20)
        ]);

        Assert.Equal((4, 1000, 230), (usage.Calls, usage.InputTokens, usage.OutputTokens));
        Assert.Equal(
            [("workflow", "gpt-4o-mini", 2, 600, 150), ("judge", "gpt-4o", 1, 300, 60), ("assistant", "gpt-4o-mini", 1, 100, 20)],
            usage.Lines.Select(line => (line.Purpose, line.Model, line.Calls, line.InputTokens, line.OutputTokens)));
    }
}
