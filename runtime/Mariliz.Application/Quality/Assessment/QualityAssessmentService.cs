using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Application.Quality.Git;
using Mariliz.Application.Workspace;
using Mariliz.Core.Policy;

namespace Mariliz.Application.Quality.Assessment;

public sealed record AssessmentView(AssessmentRecord Assessment, CredentialStatus Credentials);

/// <summary>
/// A avaliação do sistema em execução: o ambiente autorizado, a versão do código, as etapas e o que a conferência do ambiente
/// encontrou. Tudo fica na pasta de dados do Spock; nada é escrito no projeto. As credenciais de teste passam por aqui e ficam
/// só na memória (<see cref="AssessmentSecrets"/>): não entram no registro, na auditoria nem em resposta nenhuma.
/// </summary>
public sealed class QualityAssessmentService(
    WorkspaceAuthorizer workspace,
    GitRepositoryReader git,
    IAssessmentStore store,
    EnvironmentPolicy policy,
    EnvironmentChecker checker,
    AssessmentSecrets secrets,
    IClock clock,
    IAuditLog audit)
{
    public const int MaxStored = 20;
    public const int MaxUsernameLength = 320;
    public const int MaxPasswordLength = 1024;

    // Ler, mudar e gravar um registro é uma operação só: a conferência demora e roda fora do laço do protocolo, e sem isto ela
    // regravaria como aberta uma avaliação cancelada ou apagada no meio do caminho.
    private readonly object _gate = new();

    public async Task<AssessmentView> CreateAsync(string projectId, EnvironmentInput input, CancellationToken ct)
    {
        var root = RequireRoot(projectId);
        // Uma recusa de regra encerra aqui: nada é gravado e nenhuma conexão é aberta.
        var environment = await policy.BuildAsync(input, ct);
        var source = await ReadSourceAsync(root, ct);
        var check = await checker.CheckAsync(environment, ct);
        var now = clock.UtcNow;
        var record = new AssessmentRecord(AssessmentContract.Version, AssessmentIds.New(), projectId, now, now, AssessmentStates.Open,
            environment, source, check, Stages(check), Limitations(environment, source));
        lock (_gate)
        {
            store.Save(record);
            Prune(projectId);
        }
        Record(AuditActions.QualityAssessmentCreated, record);
        return View(record);
    }

    public async Task<AssessmentView> RecheckAsync(string projectId, string assessmentId, CancellationToken ct)
    {
        var record = RequireOpen(projectId, assessmentId);
        var check = await checker.CheckAsync(record.Environment, ct);
        AssessmentRecord updated;
        lock (_gate)
        {
            updated = RequireOpen(projectId, assessmentId) with { Check = check, Stages = Stages(check), UpdatedAt = clock.UtcNow };
            store.Save(updated);
        }
        Record(AuditActions.QualityAssessmentChecked, updated);
        return View(updated);
    }

    public AssessmentView SetCredentials(string projectId, string assessmentId, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || username.Length > MaxUsernameLength || username.Any(char.IsControl))
            throw new EngineException(AssessmentErrors.CredentialsInvalid, "O usuário de teste está vazio, longo demais ou tem caracteres de controle.");
        // Uma senha muito curta não pode ser trocada nas evidências sem destruir o texto ao redor.
        if (password.Length < ValueRedactor.MinLength)
            throw new EngineException(AssessmentErrors.SecretTooShort, $"A senha de teste precisa ter pelo menos {ValueRedactor.MinLength} caracteres para o Spock conseguir escondê-la das evidências.");
        if (password.Length > MaxPasswordLength)
            throw new EngineException(AssessmentErrors.CredentialsInvalid, "A senha de teste é longa demais.");
        AssessmentRecord record;
        lock (_gate)
        {
            record = RequireOpen(projectId, assessmentId);
            secrets.Set(record.Id, new AssessmentCredentials(username, password));
        }
        audit.Record(AuditActions.QualityAssessmentCredentialsSet, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id });
        return View(record);
    }

    public AssessmentView DiscardCredentials(string projectId, string assessmentId)
    {
        var record = Require(projectId, assessmentId);
        if (secrets.Discard(record.Id))
            audit.Record(AuditActions.QualityAssessmentCredentialsDiscarded, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id, ["reason"] = "requested" });
        return View(record);
    }

    public AssessmentView Cancel(string projectId, string assessmentId)
    {
        AssessmentRecord record, cancelled;
        lock (_gate)
        {
            record = Require(projectId, assessmentId);
            secrets.Discard(record.Id);
            if (record.State == AssessmentStates.Cancelled) return View(record);
            cancelled = record with { State = AssessmentStates.Cancelled, UpdatedAt = clock.UtcNow };
            store.Save(cancelled);
        }
        audit.Record(AuditActions.QualityAssessmentCancelled, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = record.Id });
        return View(cancelled);
    }

    public void Remove(string projectId, string assessmentId)
    {
        RequireRoot(projectId);
        if (!AssessmentIds.IsValid(assessmentId)) throw NotFound();
        // Linhas criadas no banco de teste e ainda não limpas: apagar a pasta levaria o inventário junto e deixaria o lixo sem dono.
        if (KeepWhen?.Invoke(projectId, assessmentId) == true)
            throw new EngineException("DATA_CLEANUP_PENDING", "Esta avaliação criou linhas no banco de teste que ainda não foram apagadas. Limpe os dados de teste antes de apagar a avaliação.");
        // Pelo id, sem ler o registro: uma avaliação com o registro ilegível também precisa poder ser apagada.
        secrets.Discard(assessmentId);
        lock (_gate)
            if (!store.Delete(projectId, assessmentId)) throw NotFound();
        audit.Record(AuditActions.QualityAssessmentRemoved, new JsonObject { ["projectId"] = projectId, ["assessmentId"] = assessmentId });
    }

    public IReadOnlyList<AssessmentRecord> List(string projectId, int limit)
    {
        RequireRoot(projectId);
        return [.. store.List(projectId).Take(Math.Clamp(limit, 1, MaxStored))];
    }

    public AssessmentView Detail(string projectId, string assessmentId) => View(Require(projectId, assessmentId));

    // As etapas depois da do ambiente são de quem as executa. Uma avaliação cancelada ou apagada no meio não é regravada.
    internal void SetStage(string projectId, string assessmentId, string stage, string state, string? reason)
    {
        lock (_gate)
        {
            if (!AssessmentIds.IsValid(assessmentId) || store.Find(projectId, assessmentId) is not { State: AssessmentStates.Open } record) return;
            store.Save(record with
            {
                UpdatedAt = clock.UtcNow,
                Stages = [.. record.Stages.Select(entry => entry.Name == stage ? new AssessmentStage(stage, state, reason) : entry)]
            });
        }
    }

    internal AssessmentRecord? Find(string projectId, string assessmentId) => AssessmentIds.IsValid(assessmentId) ? store.Find(projectId, assessmentId) : null;

    private AssessmentView View(AssessmentRecord record) => new(record, secrets.Status(record.Id));

    private AssessmentRecord Require(string projectId, string assessmentId)
    {
        RequireRoot(projectId);
        return (AssessmentIds.IsValid(assessmentId) ? store.Find(projectId, assessmentId) : null) ?? throw NotFound();
    }

    private static EngineException NotFound() => new(AssessmentErrors.NotFound, "Avaliação não encontrada.");

    internal AssessmentRecord RequireOpen(string projectId, string assessmentId)
    {
        var record = Require(projectId, assessmentId);
        return record.State == AssessmentStates.Open ? record : throw new EngineException(AssessmentErrors.Closed, "Esta avaliação foi cancelada. Crie uma nova.");
    }

    private string RequireRoot(string projectId) => workspace.TryGetRoot(projectId, out var root) ? root : throw EngineErrors.ProjectNotAuthorized();

    // Quem guarda algo que não pode se perder com a pasta (o inventário dos dados de teste) diz aqui se a avaliação deve ficar.
    internal Func<string, string, bool>? KeepWhen { get; set; }

    // As avaliações com execução em curso (id, projeto e execução). Quem executa preenche; a poda não apaga uma delas, porque
    // o navegador ficaria aberto até a próxima gravação falhar.
    internal System.Collections.Concurrent.ConcurrentDictionary<string, (string ProjectId, string RunId)> Running { get; } = new(StringComparer.Ordinal);

    // As mais antigas saem inteiras, com as credenciais que ainda estivessem na memória.
    private void Prune(string projectId)
    {
        foreach (var old in store.List(projectId).Skip(MaxStored))
        {
            if (Running.ContainsKey(old.Id) || KeepWhen?.Invoke(projectId, old.Id) == true) continue;
            secrets.Discard(old.Id);
            store.Delete(projectId, old.Id);
        }
    }

    private async Task<AssessmentSource> ReadSourceAsync(string root, CancellationToken ct)
    {
        try
        {
            var snapshot = await git.ReadAsync(root, null, ct);
            return new AssessmentSource(snapshot.State, snapshot.Branch, snapshot.Head, snapshot.Tree is { } tree ? !tree.Clean : null);
        }
        catch (EngineException)
        {
            return new AssessmentSource(GitStates.GitUnavailable, null, null, null);
        }
    }

    // Só a etapa do ambiente tem dono nesta fase; as outras nascem pendentes e cada fase passa a preencher a sua.
    private static IReadOnlyList<AssessmentStage> Stages(EnvironmentCheck check) =>
    [
        .. StageNames.All.Select(name => name != StageNames.Environment
            ? new AssessmentStage(name, StageStates.Pending, null)
            : check.ProblemCode is null
                ? new AssessmentStage(name, StageStates.Done, null)
                : new AssessmentStage(name, StageStates.Blocked, check.Problem))
    ];

    private static IReadOnlyList<string> Limitations(AssessmentEnvironment environment, AssessmentSource source)
    {
        var limitations = new List<string>();
        if (source.State != GitStates.Repository)
            limitations.Add("A versão do código não foi identificada: a pasta do projeto não é um repositório git ou o git não respondeu.");
        else if (source.Dirty == true)
            limitations.Add("Há alterações locais sem commit: o commit registrado não descreve tudo o que está na pasta.");
        if (environment.Kind == EnvironmentKinds.Local)
            limitations.Add("O Spock não confere se a aplicação em execução foi iniciada a partir desta pasta.");
        else
        {
            limitations.Add("O commit registrado é o da pasta do projeto neste computador. O Spock não confere qual versão está publicada no ambiente.");
            limitations.Add("O tipo do ambiente é o que foi declarado. O Spock não tem como confirmar que o endereço não é de produção.");
        }
        return limitations;
    }

    private void Record(string action, AssessmentRecord record) => audit.Record(action, new JsonObject
    {
        ["projectId"] = record.ProjectId,
        ["assessmentId"] = record.Id,
        ["kind"] = record.Environment.Kind,
        ["origins"] = record.Environment.AllowedOrigins.Count + record.Environment.ReadOnlyOrigins.Count,
        ["reachable"] = record.Check.Reachable,
        ["problem"] = record.Check.ProblemCode
    });
}
