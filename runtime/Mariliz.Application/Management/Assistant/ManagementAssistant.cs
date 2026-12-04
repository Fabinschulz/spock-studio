using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Application.Audit;
using Mariliz.Application.Settings;

namespace Mariliz.Application.Management.Assistant;

// Uma pergunta é uma chamada só, pelo proxy de modelo do motor: a chave não sai daqui.
public sealed class ManagementAssistant(
    ManagementService management,
    IntegrationHub hub,
    WorkspaceAuthorizer workspace,
    ModelGateway models,
    IClock clock,
    IRunStore? runs = null,
    ILocalePreferenceStore? locales = null)
{
    public const int MinQuestion = 3;
    public const int MaxQuestion = 500;
    public const int MaxAnswerTokens = 1200;

    private const string Instructions = """
        Você é o assistente gerencial do Spock Studio. Responda em português do Brasil, com frases curtas e diretas.
        Use SOMENTE os fatos fornecidos, cada um com um id entre colchetes. Não use conhecimento externo sobre o projeto.
        Não faça contas novas: todo número que você escrever precisa aparecer nos fatos que você citar.
        Separe a resposta assim:
        - observed: o que os dados sincronizados mostram (contagens, situação, datas de leitura);
        - calculations: o que o sistema calculou (indicadores de fluxo, previsão, riscos por regra);
        - inferences: interpretações suas a partir dos fatos, com linguagem de hipótese ("pode indicar", "sugere");
        - recommendations: ações possíveis, ligadas aos fatos;
        - unavailable: o que a pergunta pede e os fatos não têm. Diga isso em vez de supor.
        Cada item de observed, calculations, inferences e recommendations cita em "evidence" os ids dos fatos que o sustentam.
        Responda apenas com JSON neste formato:
        {"summary": {"text": "uma ou duas frases", "evidence": ["id"]}, "observed": [{"text": "...", "evidence": ["id"]}], "calculations": [...],
         "inferences": [...], "recommendations": [...], "unavailable": [{"text": "..."}]}
        """;

    public static string CleanQuestion(string question)
    {
        var clean = question.Trim();
        if (clean.Length is < MinQuestion or > MaxQuestion)
            throw new ParamException($"A pergunta precisa ter entre {MinQuestion} e {MaxQuestion} caracteres.");
        return clean;
    }

    public EvidencePack Evidence(string projectId)
    {
        var integrations = hub.Projects.List(projectId);
        var name = workspace.DisplayNameOf(projectId);
        return EvidenceBuilder.Build(projectId, name, clock.UtcNow, integrations, management.Metrics(projectId, null),
            management.Forecast(projectId), management.Risks(projectId), management.Milestones(projectId));
    }

    // A pergunta inválida é recusada antes e não vira execução; a que o modelo não conseguiu responder vira uma execução que falhou, com o código do motivo.
    public async Task<AssistantAnswer> AskAsync(string projectId, string question, CancellationToken ct)
    {
        var cleanQuestion = CleanQuestion(question);
        var startedAt = clock.UtcNow;
        try
        {
            var answered = await AnswerAsync(projectId, cleanQuestion, ct);
            RecordRun(projectId, startedAt, answered, error: null);
            return answered.Answer;
        }
        catch (EngineException ex)
        {
            RecordRun(projectId, startedAt, answered: null, ex.Code);
            throw;
        }
    }

    private async Task<ModelAnswer> AnswerAsync(string projectId, string cleanQuestion, CancellationToken ct)
    {

        var pack = Evidence(projectId);
        var facts = string.Join("\n", pack.Facts.Select(fact => $"[{fact.Id}] {fact.Text}"));
        var request = new ChatRequest(
            [
                new ChatMessage("system", AgentLocale.Apply(Instructions, locales?.Get().AgentsLocale)),
                new ChatMessage("user", $"Projeto: {pack.ProjectName}\n\nFatos:\n{facts}\n\nPergunta: {cleanQuestion}")
            ],
            MaxAnswerTokens,
            JsonObject: true);

        var completion = await models.ChatAsync(request, ct, ModelPurposes.Assistant);
        var verified = AnswerVerifier.Verify(completion.Text, pack);

        hub.Audit.Record(AuditActions.AssistantAnswered, new JsonObject
        {
            ["projectId"] = projectId,
            ["facts"] = pack.Facts.Count,
            ["cited"] = verified.Cited.Count,
            ["rejected"] = verified.Rejected.Count,
            ["inputTokens"] = completion.InputTokens,
            ["outputTokens"] = completion.OutputTokens,
            ["promptHash"] = completion.PromptHash
        });

        return new ModelAnswer(
            verified.ToAnswer(projectId, clock.UtcNow, pack.Facts, completion.ModelVersion, completion.InputTokens, completion.OutputTokens), completion.Model);
    }

    // Nunca guarda o texto da pergunta nem o da resposta. Não passa pelo rastreador: uma pergunta não escreve no projeto e não pode bloquear a execução que estiver andando nele. Uma falha ao gravar nunca atrapalha a resposta.
    internal void RecordRun(string projectId, DateTimeOffset startedAt, ModelAnswer? answered, string? error, int coveredProjects = 1, string? sharedGroup = null)
    {
        if (runs is null || !workspace.IsAuthorized(projectId)) return;

        var journal = new RunJournal
        {
            RunId = "ask-" + Guid.NewGuid().ToString("N")[..12],
            ProjectId = projectId,
            Kind = RunKinds.Assistant,
            StartedAt = startedAt,
            FinishedAt = clock.UtcNow
        };
        if (answered is null)
        {
            journal.State = RunStates.Failed;
            journal.Error = error;
        }
        else
        {
            var answer = answered.Answer;
            var accepted = answer.Observed.Count + answer.Calculations.Count + answer.Inferences.Count + answer.Recommendations.Count;
            journal.State = answer.Rejected.Count > 0 ? RunStates.CompletedWithLimitations : RunStates.Completed;
            // Uma pergunta ao portfólio grava o mesmo uso no diário de cada projeto que ela cobriu: cada um mostra o custo real da
            // pergunta que o envolveu, e este passo diz isso, para ninguém somar entre projetos e achar que custou várias vezes.
            if (coveredProjects > 1)
                journal.Steps.Add(new JournalStep
                {
                    Id = "portfolio",
                    Title = "Pergunta ao portfólio",
                    Status = StepStatus.Completed,
                    Detail = $"A pergunta cobriu {coveredProjects} projetos. O uso de modelo abaixo é o da pergunta inteira, repetido no diário de cada projeto."
                });
            journal.Steps.Add(new JournalStep { Id = "answer", Title = "Resposta escrita pelo modelo", Status = StepStatus.Completed });
            journal.Steps.Add(new JournalStep
            {
                Id = "verify",
                Title = "Conferência do motor",
                Status = StepStatus.Completed,
                Detail = $"{accepted} afirmações aceitas, {answer.Rejected.Count} descartadas, {answer.Evidence.Count} fatos citados"
            });
            if (answer.Rejected.Count > 0)
                journal.Pending.Add($"{answer.Rejected.Count} afirmações do modelo foram descartadas pela conferência do motor.");
            journal.ModelUsage = new JournalModelUsage { SharedGroup = sharedGroup };
            journal.ModelUsage.Add(ModelPurposes.Assistant, answered.Model, 1, answer.InputTokens, answer.OutputTokens);
        }

        try
        {
            runs.SaveJournal(journal);
        }
        catch (IOException)
        {
            // A resposta já foi dada; o registro é só histórico.
        }
    }
}
