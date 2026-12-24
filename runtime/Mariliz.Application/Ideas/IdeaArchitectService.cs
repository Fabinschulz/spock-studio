using Mariliz.Application.Design;
using Mariliz.Application.Harness;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mariliz.Application.Execution;
using Mariliz.Application.Models;
using Mariliz.Application.Ports;
using Mariliz.Application.Protocol;
using Mariliz.Application.Workspace;
using Mariliz.Core.Text;

namespace Mariliz.Application.Ideas;

// Da ideia ao projeto em etapas: o modelo escreve, o motor confere e a pessoa aprova cada etapa antes da seguinte. Gravar os
// documentos segue o caminho do Harness: diferença, aprovação pelo id do plano, cópia, diário e reversão.
public sealed class IdeaArchitectService(
    WorkspaceAuthorizer workspace,
    ModelGateway models,
    IProjectFilesFactory filesFactory,
    IRunStore store,
    IClock clock,
    RunTracker tracker)
{
    public const int MinIdea = 20;
    public const int MaxIdea = 4000;
    // Cada recusa volta ao modelo com o motivo por escolha; com duas tentativas a arquitetura reprovava em rodadas reais quando faltavam os
    // fatores do frontend, e a terceira, já com o motivo exato, costuma fechar.
    public const int MaxAttempts = 3;

    // "Gerar de novo" refaz a mesma chamada. Sem memória, a nova geração repetia o mesmo erro (a rodada real reprovou duas vezes seguidas a mesma
    // arquitetura): o motor guarda, só na memória do processo, as verificações que a última geração dessa etapa e dessas entradas não passou, e a
    // primeira tentativa da seguinte já as recebe. Só texto do próprio motor; nada vem da interface. Uma geração que passa, ou entradas que mudam,
    // esquecem o que ficou para trás.
    private const int MaxRemembered = 32;
    private readonly Dictionary<string, IReadOnlyList<IdeaCheck>> _lastFailed = new(StringComparer.Ordinal);
    private readonly object _lastFailedLock = new();

    public async Task<IdeaDraft> DraftAsync(string projectId, string stage, IdeaArtifacts approved, CancellationToken ct)
    {
        var files = Open(projectId);
        if (!IdeaStages.All.Contains(stage)) throw new ParamException($"Etapa desconhecida: {stage}.");
        var artifacts = Clean(approved);
        RequireApproved(stage, artifacts);

        var contractResources = stage == IdeaStages.Architecture ? InterfaceSignalReader.ContractResources(files) : null;
        var startedAt = clock.UtcNow;
        var memoryKey = $"{projectId}|{stage}|{Fingerprint(artifacts)}";
        IReadOnlyList<IdeaCheck>? previous;
        lock (_lastFailedLock) previous = _lastFailed.GetValueOrDefault(memoryKey);
        IdeaDraft? draft = null;
        var usage = new JournalModelUsage();
        try
        {
            for (var attempt = 1; attempt <= MaxAttempts && draft is not { Valid: true }; attempt++)
            {
                var failed = draft is null ? previous : draft.Checks.Where(check => !check.Passed).ToList();
                var completion = await models.ChatAsync(IdeaPrompts.Request(stage, artifacts, failed, contractResources), ct);
                usage.Add(ModelPurposes.Workflow, completion.Model, 1, completion.InputTokens, completion.OutputTokens);
                var artifact = Parse(completion.Text, out var problem);
                if (stage == IdeaStages.Architecture) InterfaceAnalysis.DiscardThemeChoice(artifact);
                var checks = artifact is null ? [new IdeaCheck("json", "A resposta é um objeto JSON", false, problem)] : Check(stage, artifact, artifacts);
                draft = new IdeaDraft(stage, artifact, checks, checks.All(check => check.Passed), attempt, usage.InputTokens, usage.OutputTokens);
            }
        }
        catch (EngineException ex)
        {
            RecordDraft(projectId, stage, startedAt, usage, null, ex.Code);
            throw;
        }

        Remember(memoryKey, draft!);
        RecordDraft(projectId, stage, startedAt, usage, draft, null);
        // A análise do formato da interface roda sozinha: a pessoa vê o formato junto da etapa, sem ter pedido.
        return draft! with { Artifact = InterfaceAnalysis.Attach(draft!.Artifact, stage, artifacts, files) };
    }

    private void Remember(string key, IdeaDraft draft)
    {
        lock (_lastFailedLock)
        {
            if (draft.Valid)
            {
                _lastFailed.Remove(key);
                return;
            }
            if (_lastFailed.Count >= MaxRemembered && !_lastFailed.ContainsKey(key)) _lastFailed.Clear();
            _lastFailed[key] = draft.Checks.Where(check => !check.Passed).ToList();
        }
    }

    private static string Fingerprint(IdeaArtifacts artifacts)
    {
        var text = string.Join('\u0001', artifacts.Idea, artifacts.Specification?.ToJsonString(), artifacts.Architecture?.ToJsonString(), artifacts.Backlog?.ToJsonString(), artifacts.Scope?.ToJson().ToJsonString());
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }

    public IdeaPlan Plan(string projectId, IdeaArtifacts approved) => Prepare(projectId, Open(projectId), approved).Plan;

    // Modo Sessão: o que o agente da pessoa gravou, já conferido; a gravação dos documentos segue por Plan e StartSave.
    public ProjectDesign Design(string projectId) => ProjectDesigns.Read(Open(projectId));

    public RunHandle StartSave(string projectId, IdeaArtifacts approved, string planId)
    {
        var files = Open(projectId);
        var (plan, writes) = Prepare(projectId, files, approved);
        if (plan.PlanId != planId)
            throw EngineErrors.StalePlan("Os documentos ou o projeto mudaram desde a revisão. Revise de novo antes de aprovar.");

        return new ReviewedWriteRun(tracker, store, clock).Start(projectId, RunKinds.Idea, plan.PlanId, files, WriteScope.Managed, OpSources.Write, writes);
    }

    private static (IdeaPlan Plan, IReadOnlyList<ApprovedWrite> Writes) Prepare(string projectId, IProjectFiles files, IdeaArtifacts approved)
    {
        var artifacts = Clean(approved);
        if (artifacts.Backlog is null || !Check(IdeaStages.Backlog, artifacts.Backlog, artifacts).All(check => check.Passed))
            throw new ParamException("O backlog precisa estar aprovado e passar nas verificações antes de gravar.");
        RequireApproved(IdeaStages.Backlog, artifacts);

        var theme = InterfaceAnalysis.EffectiveTheme(artifacts, files);
        if (theme is null && InterfaceDecision.From(artifacts.Architecture!["designSystem"] as JsonObject) is { UsesKit: true })
            throw new ParamException("Escolha o tema do produto na etapa de Arquitetura antes de gravar: o Spock não decide cores, raio e densidade sozinho.");

        var prepared = IdeaDocuments.Render(artifacts, files.Naming(), InterfaceAnalysis.For(artifacts, files), theme).Select(document => ReviewedChanges.Prepare(files, document.Path, document.Content)).ToList();
        var changes = prepared.Select(item => item.Change).ToList();
        return (new IdeaPlan(ReviewedChanges.PlanId("idea-", changes), projectId, changes), prepared.Select(item => item.Write).ToList());
    }

    // O que vem da interface é revalidado: uma etapa só serve de base para a seguinte se ainda passa nas verificações dela.
    private static void RequireApproved(string stage, IdeaArtifacts artifacts)
    {
        if (stage == IdeaStages.Specification) return;
        if (artifacts.Specification is null || !IdeaChecks.Specification(artifacts.Specification).All(check => check.Passed))
            throw new ParamException("A especificação precisa estar aprovada e passar nas verificações antes desta etapa.");
        if (stage == IdeaStages.Architecture) return;
        if (artifacts.Architecture is null || !IdeaChecks.Architecture(artifacts.Architecture, artifacts.Specification, artifacts.Scope).All(check => check.Passed))
            throw new ParamException("A arquitetura precisa estar aprovada e passar nas verificações antes desta etapa.");
    }

    private static IReadOnlyList<IdeaCheck> Check(string stage, JsonObject artifact, IdeaArtifacts approved) => stage switch
    {
        IdeaStages.Specification => IdeaChecks.Specification(artifact),
        IdeaStages.Architecture => IdeaChecks.Architecture(artifact, approved.Specification!, approved.Scope),
        _ => IdeaChecks.Backlog(artifact, approved.Specification!)
    };

    private static IdeaArtifacts Clean(IdeaArtifacts approved)
    {
        var idea = approved.Idea.Trim();
        if (idea.Length is < MinIdea or > MaxIdea)
            throw new ParamException($"Descreva a ideia com {MinIdea} a {MaxIdea} caracteres.");
        return approved with { Idea = idea, Architecture = InterfaceAnalysis.Strip(approved.Architecture), Backlog = InterfaceAnalysis.Strip(approved.Backlog) };
    }

    // Sem o motivo, a recusa por JSON só dizia "não é um objeto", e a segunda tentativa repetia o mesmo erro sem saber onde ele estava. O motivo
    // é texto do motor (onde o JSON quebra e o tamanho da resposta), nunca o que o modelo escreveu.
    private static JsonObject? Parse(string text, out string? problem)
    {
        problem = null;
        try
        {
            if (JsonNode.Parse(text) is JsonObject artifact) return artifact;
            problem = "a resposta não é um objeto JSON";
            return null;
        }
        catch (JsonException ex)
        {
            problem = $"JSON inválido perto da linha {(ex.LineNumber ?? 0) + 1}, posição {ex.BytePositionInLine ?? 0}, numa resposta de {text.Length} caracteres; responda só com o objeto, sem texto antes ou depois e sem vírgula sobrando";
            return null;
        }
    }

    // Como no assistente: o diário guarda etapa, tentativas e tokens, nunca o texto da ideia nem o que o modelo escreveu.
    private void RecordDraft(string projectId, string stage, DateTimeOffset startedAt, JournalModelUsage usage, IdeaDraft? draft, string? error)
    {
        var journal = new RunJournal
        {
            RunId = Ids.New("idea-"),
            ProjectId = projectId,
            Kind = RunKinds.Idea,
            StartedAt = startedAt,
            FinishedAt = clock.UtcNow,
            State = draft is null ? RunStates.Failed : draft.Valid ? RunStates.Completed : RunStates.CompletedWithLimitations,
            Error = error,
            ModelUsage = usage.Calls > 0 ? usage : null
        };
        journal.Steps.Add(new JournalStep
        {
            Id = stage,
            Title = StageTitle(stage),
            Status = draft is { Valid: true } ? StepStatus.Completed : StepStatus.Failed,
            Detail = draft is null ? null : $"{draft.Checks.Count(check => check.Passed)} de {draft.Checks.Count} verificações em {draft.Attempts} tentativa(s)"
        });
        try
        {
            store.SaveJournal(journal);
        }
        catch (IOException)
        {
            // O registro é para consulta: falhar ao gravá-lo não tira da pessoa a etapa que o modelo já escreveu.
        }
    }

    private static string StageTitle(string stage) => stage switch
    {
        IdeaStages.Specification => "Especificação",
        IdeaStages.Architecture => "Arquitetura",
        _ => "Backlog"
    };

    private IProjectFiles Open(string projectId) =>
        filesFactory.Open(workspace.RequireRoot(projectId));
}
