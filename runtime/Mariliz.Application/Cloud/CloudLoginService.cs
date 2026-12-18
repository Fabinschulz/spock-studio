using System.Text.Json.Nodes;
using Mariliz.Application.Audit;
using Mariliz.Application.Execution;
using Mariliz.Application.Integrations;
using Mariliz.Application.Ports;
using Mariliz.Core.Text;

namespace Mariliz.Application.Cloud;

/// <param name="LoginId">Identifica este login nos avisos e no cancelamento.</param>
/// <param name="Command">O comando que o Spock está rodando, como a pessoa o digitaria.</param>
/// <param name="ExpiresAt">Depois disto o Spock desiste de esperar e encerra o CLI.</param>
public sealed record CloudLoginStart(string LoginId, string Command, DateTimeOffset ExpiresAt);

// Entrar na conta de nuvem pelo CLI oficial, a pedido da pessoa que clicou. Nunca por um agente: o método do protocolo é só da
// interface, e nenhuma leitura cloud chama este serviço. O CLI roda sem shell, o código e a página que ele mostra chegam à tela
// como aviso, e o término é outro aviso, depois de o motor conferir a conexão de novo. O que o CLI escreve no erro nunca chega à
// pessoa (pode citar o ambiente dela); só os textos do próprio Spock. Um login por conexão: começar outro cancela o anterior.
public sealed class CloudLoginService(
    CloudConnectionService connections, CloudProviderRegistry providers, IProcessRunner runner, IClock clock, IAuditLog audit,
    Action<string, int, string, JsonObject, DateTimeOffset>? emit = null, TimeSpan? timeout = null)
{
    public const string PromptEvent = "cloud.login.prompt";
    public const string CompletedEvent = "cloud.login.completed";
    public const string Connected = "connected";
    public const string Cancelled = "cancelled";
    public const string Failed = "failed";

    // Tempo de sobra para abrir a página, confirmar o código e, se houver, passar pelo segundo fator.
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);

    // O Python do CLI guarda a saída num buffer quando ela vai para um pipe: sem isto, o código só apareceria no fim.
    private static readonly IReadOnlyDictionary<string, string> ChildEnvironment = new Dictionary<string, string> { ["PYTHONUNBUFFERED"] = "1" };

    private readonly TimeSpan _timeout = timeout ?? DefaultTimeout;
    private readonly object _gate = new();
    private readonly Dictionary<string, Pending> _pending = new(StringComparer.Ordinal);

    public CloudLoginStart Begin(string connectionId)
    {
        var connection = connections.Require(connectionId);
        if (providers.Require(connection.Provider) is not ICloudLoginProvider provider)
            throw CloudErrors.LoginUnavailable("Este provedor não tem login pelo Spock. Entre pelo terminal e valide a conexão.");
        var plan = provider.PlanLogin(connection.Settings);

        var entry = new Pending(Ids.New("login-"), new CancellationTokenSource());
        Pending? previous;
        lock (_gate)
        {
            _pending.TryGetValue(connection.Id, out previous);
            _pending[connection.Id] = entry;
        }
        previous?.Cancel();

        _ = Task.Run(() => RunAsync(entry, connection, plan));
        return new CloudLoginStart(entry.Id, plan.Command, clock.UtcNow + _timeout);
    }

    /// <returns>Se havia um login pendente com este identificador. Um login que já terminou não é erro: o cancelamento chegou tarde.</returns>
    public bool Cancel(string loginId)
    {
        Pending? entry;
        lock (_gate) entry = _pending.Values.FirstOrDefault(p => p.Id == loginId);
        entry?.Cancel();
        return entry is not null;
    }

    private async Task RunAsync(Pending entry, CloudConnection connection, CloudLoginPlan plan)
    {
        string status;
        EngineException? failure = null;
        var scanner = new CloudLoginScanner();
        var seq = 0;
        try
        {
            var spec = new ProcessSpec(plan.Executable, plan.Arguments, AppContext.BaseDirectory, _timeout, Environment: ChildEnvironment,
                OnOutputLine: line =>
                {
                    CloudLoginPrompt? prompt;
                    int number;
                    lock (entry)
                    {
                        prompt = scanner.Feed(line);
                        number = prompt is null ? 0 : ++seq;
                    }
                    if (prompt is not null) PublishPrompt(entry.Id, number, prompt);
                });
            var result = await runner.RunAsync(spec, entry.Token);
            (status, failure) = Outcome(result, plan);
            if (status == Connected) (status, failure) = await ConfirmAsync(connection.Id);
        }
        catch (OperationCanceledException)
        {
            status = Cancelled;
        }
        catch (EngineException ex)
        {
            status = Failed;
            failure = ex;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            status = Failed;
            failure = CloudErrors.Unavailable();
        }
        finally
        {
            lock (_gate)
            {
                if (_pending.TryGetValue(connection.Id, out var current) && ReferenceEquals(current, entry)) _pending.Remove(connection.Id);
            }
            entry.Dispose();
        }

        Record(connection, status, failure);
        PublishCompleted(entry.Id, connection.Id, status, failure);
    }

    private static (string, EngineException?) Outcome(ProcessResult result, CloudLoginPlan plan)
    {
        if (result.NotFound) return (Failed, CloudErrors.LoginCliMissing(plan.ToolName));
        if (result.TimedOut) return (Failed, CloudErrors.LoginTimedOut());
        return result.ExitCode == 0 ? (Connected, null) : (Failed, CloudErrors.LoginNotCompleted());
    }

    // O login terminou bem: quem diz se a conexão serve é a mesma conferência do botão Validar. Daqui em diante não se cancela.
    private async Task<(string, EngineException?)> ConfirmAsync(string connectionId)
    {
        var validated = await connections.ValidateAsync(connectionId, CancellationToken.None);
        if (validated.Status == CloudConnectionStatus.Connected) return (Connected, null);
        return (Failed, validated.LastError is { } error ? new EngineException(error.Code, error.Message) : CloudErrors.LoginNotCompleted());
    }

    // Só o nome da conexão, o provedor e o resultado: nem a página, nem o código, nem o que o CLI escreveu.
    private void Record(CloudConnection connection, string status, EngineException? failure) =>
        audit.Record(AuditActions.CloudConnectionLogin, new JsonObject
        {
            ["connectionId"] = connection.Id, ["provider"] = connection.Provider, ["name"] = connection.Name,
            ["mechanism"] = connection.Settings.Mechanism, ["result"] = status, ["error"] = failure?.Code
        });

    // A página e o código são o que a pessoa precisa ver agora; não são credencial, mas não ficam em lugar nenhum além deste aviso.
    private void PublishPrompt(string loginId, int seq, CloudLoginPrompt prompt) =>
        Publish(loginId, seq, PromptEvent, new JsonObject { ["loginId"] = loginId, ["url"] = prompt.Url, ["code"] = prompt.Code });

    private void PublishCompleted(string loginId, string connectionId, string status, EngineException? failure) =>
        Publish(loginId, int.MaxValue, CompletedEvent, new JsonObject
        {
            ["loginId"] = loginId, ["status"] = status, ["connectionId"] = connectionId, ["error"] = failure?.Code, ["message"] = failure?.Message
        });

    private void Publish(string loginId, int seq, string type, JsonObject data)
    {
        if (emit is null) return;
        try
        {
            emit(loginId, seq, type, data, clock.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            // O aviso é só cortesia: a tela confere a conexão ao voltar.
        }
    }

    private sealed class Pending(string id, CancellationTokenSource source) : IDisposable
    {
        public string Id { get; } = id;
        public CancellationToken Token => source.Token;

        public void Cancel()
        {
            try { source.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        public void Dispose() => source.Dispose();
    }
}
