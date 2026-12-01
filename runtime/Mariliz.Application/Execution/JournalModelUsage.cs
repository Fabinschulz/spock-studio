using System.Text.Json.Serialization;
using Mariliz.Application.Models;

namespace Mariliz.Application.Execution;

// Sem custo em dinheiro (D4). Os totais continuam sendo o que run.list, run.detail e a auditoria leem; Lines é o mesmo uso aberto por finalidade e modelo.
public sealed class JournalModelUsage
{
    public int Calls { get; set; }
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }

    // Vazio em diário de antes deste campo: o uso existe, mas não se sabe de qual modelo.
    public List<JournalModelLine> Lines { get; set; } = [];

    // Uma pergunta ao portfólio grava o mesmo uso no diário de cada projeto que cobriu, com a mesma marca. A soma entre projetos conta cada marca uma vez.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SharedGroup { get; set; }

    // O único caminho que soma: totais e linha andam juntos.
    public void Add(string purpose, string model, int calls, int inputTokens, int outputTokens)
    {
        Calls += calls;
        InputTokens += inputTokens;
        OutputTokens += outputTokens;

        var provider = ModelProviders.ByModel(model)?.Id;
        var line = Lines.FirstOrDefault(item => item.Purpose == purpose && item.Provider == provider && item.Model == model);
        if (line is null)
        {
            line = new JournalModelLine { Purpose = purpose, Provider = provider, Model = model };
            Lines.Add(line);
        }

        line.Calls += calls;
        line.InputTokens += inputTokens;
        line.OutputTokens += outputTokens;
    }

    // Uma chamada do proxy por registro, com a finalidade já na língua do motor.
    public void Add(IEnumerable<ModelCallRecord> calls)
    {
        foreach (var call in calls)
            Add(ModelPurposes.ForBrokerPurpose(call.Purpose), call.Model, 1, call.InputTokens, call.OutputTokens);
    }
}
