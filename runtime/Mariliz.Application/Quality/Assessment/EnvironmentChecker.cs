using System.Net;
using System.Text.RegularExpressions;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment;

/// <summary>
/// Confere se a aplicação do ambiente responde. Cada endereço, inclusive o de cada redirecionamento, passa pela regra de rede
/// antes da conexão, e a conexão vai ao IP que a regra conferiu. Um redirecionamento para fora do ambiente é relatado, não seguido.
/// </summary>
public sealed partial class EnvironmentChecker(NetworkScopeGuard guard, IEnvironmentProbe probe, IClock clock)
{
    public const int MaxRedirects = 5;
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(45);

    public async Task<EnvironmentCheck> CheckAsync(AssessmentEnvironment environment, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(Budget);
        var trail = new Trail(clock.UtcNow);
        try
        {
            return await FollowAsync(environment.Scope(), new Uri(environment.BaseUrl), trail, budget.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return trail.Problem(CheckProblems.Timeout, "A aplicação não respondeu a tempo.");
        }
    }

    private async Task<EnvironmentCheck> FollowAsync(NetworkScope scope, Uri url, Trail trail, CancellationToken ct)
    {
        while (true)
        {
            var decision = await guard.CheckAsync(scope, url, write: false, ct);
            if (!decision.Allowed) return trail.Problem(decision.Code!, decision.Message!);

            ProbeReply reply;
            try
            {
                reply = await ProbeAsync(url, decision.Addresses, ct);
            }
            catch (EnvironmentProbeException failure)
            {
                return failure.Code switch
                {
                    ProbeFailures.Timeout => trail.Problem(CheckProblems.Timeout, "A aplicação não respondeu a tempo."),
                    ProbeFailures.Tls => trail.Problem(CheckProblems.Tls, "A conexão segura falhou: o certificado da aplicação não foi aceito por este computador. O Spock não desliga essa conferência."),
                    _ => trail.Problem(CheckProblems.Unreachable, "Não foi possível conectar à aplicação. Confira se ela está em execução neste endereço.")
                };
            }

            trail.Answered(url, reply.Status);
            if (reply.Status is >= 300 and < 400 && reply.Location is { Length: > 0 } location)
            {
                if (!Uri.TryCreate(url, location, out var next))
                    return trail.Problem(CheckProblems.RedirectInvalid, "A aplicação redirecionou para um endereço que não é válido.");
                trail.Redirects.Add(new RedirectHop(reply.Status, NetworkOrigins.Display(url), NetworkOrigins.Display(next)));
                if (LoginPath().IsMatch(next.AbsolutePath)) trail.Hint = AuthenticationHints.LoginRedirect;
                if (trail.Redirects.Count > MaxRedirects)
                    return trail.Problem(CheckProblems.RedirectLoop, $"A aplicação redirecionou mais de {MaxRedirects} vezes seguidas.");
                url = next;
                continue;
            }

            if (reply.AuthChallenge || reply.Status is 401 or 403) trail.Hint = AuthenticationHints.Challenge;
            return reply.Status >= 500
                ? trail.Problem(CheckProblems.ServerError, $"A aplicação respondeu com erro {reply.Status}.")
                : trail.Done();
        }
    }

    // "localhost" costuma resolver primeiro para o IPv6 enquanto o servidor de desenvolvimento escuta só no IPv4: tenta cada endereço conferido.
    private async Task<ProbeReply> ProbeAsync(Uri url, IReadOnlyList<IPAddress> addresses, CancellationToken ct)
    {
        EnvironmentProbeException? last = null;
        foreach (var address in addresses)
        {
            try
            {
                return await probe.GetAsync(url, address, ct);
            }
            catch (EnvironmentProbeException failure)
            {
                last = failure;
            }
        }
        throw last ?? new EnvironmentProbeException(ProbeFailures.Failed);
    }

    [GeneratedRegex(@"(^|/)(login|log-in|logon|signin|sign-in|sign_in|sso|auth|oauth2?|authorize|entrar|acesso)(/|\.|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LoginPath();

    private sealed class Trail(DateTimeOffset at)
    {
        private bool _reachable;
        private int? _status;
        private string? _finalUrl;

        public List<RedirectHop> Redirects { get; } = [];

        public string Hint { get; set; } = AuthenticationHints.None;

        public void Answered(Uri url, int status)
        {
            _reachable = true;
            _status = status;
            _finalUrl = NetworkOrigins.Display(url);
        }

        public EnvironmentCheck Done() => new(at, _reachable, _status, _finalUrl, [.. Redirects], Hint, null, null);

        public EnvironmentCheck Problem(string code, string message) => new(at, _reachable, _status, _finalUrl, [.. Redirects], Hint, code, message);
    }
}
