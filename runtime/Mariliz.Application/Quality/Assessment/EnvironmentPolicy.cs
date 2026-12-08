using Mariliz.Application.Execution;
using Mariliz.Application.Network;
using Mariliz.Application.Ports;

namespace Mariliz.Application.Quality.Assessment;

public sealed record EnvironmentInput(string Kind, string BaseUrl, IReadOnlyList<string> AllowedOrigins, IReadOnlyList<string> ReadOnlyOrigins, bool AllowPrivateNetwork);

/// <summary>
/// Transforma o que a pessoa declarou num ambiente que o motor aceita, ou recusa dizendo o motivo. Cada origem é resolvida e
/// conferida aqui, antes de qualquer conexão, e o que foi conferido para cada nome fica preso ao registro.
/// </summary>
public sealed class EnvironmentPolicy(IHostResolver resolver)
{
    public const int MaxOrigins = 20;
    public static readonly TimeSpan ResolveBudget = TimeSpan.FromSeconds(15);

    public async Task<AssessmentEnvironment> BuildAsync(EnvironmentInput input, CancellationToken ct)
    {
        if (input.Kind == EnvironmentKinds.Production)
            throw new EngineException(AssessmentErrors.ProductionNotSupported, "O Spock não executa avaliações em produção. Use um ambiente local, de desenvolvimento ou de homologação.");
        if (!EnvironmentKinds.IsKnown(input.Kind))
            throw new EngineException(AssessmentErrors.EnvironmentInvalid, "O tipo de ambiente precisa ser local, development, staging ou other.");

        var baseUrl = ParseBase(input.BaseUrl);
        var baseOrigin = NetworkOrigins.Of(baseUrl);
        List<string> allowed = [.. input.AllowedOrigins.Select(ParseOrigin).Prepend(baseOrigin).Distinct(StringComparer.Ordinal)];
        List<string> readOnly = [.. input.ReadOnlyOrigins.Select(ParseOrigin).Distinct(StringComparer.Ordinal).Except(allowed, StringComparer.Ordinal)];
        if (allowed.Count + readOnly.Count > MaxOrigins)
            throw new EngineException(AssessmentErrors.TooManyOrigins, $"Um ambiente aceita no máximo {MaxOrigins} origens.");

        var local = input.Kind == EnvironmentKinds.Local;
        // Sem fixação ainda: é esta conferência que fixa.
        var scope = new NetworkScope(local, input.AllowPrivateNetwork, allowed, readOnly, Pinned: null);
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(ResolveBudget);
        var pinned = new Dictionary<string, PinnedHost>(StringComparer.Ordinal);
        try
        {
            foreach (var origin in scope.AllOrigins)
            {
                var url = new Uri(origin);
                var decision = NetworkScopeGuard.Static(scope, url, write: false);
                var addresses = decision is null ? await resolver.ResolveAsync(NetworkOrigins.HostOf(url), budget.Token) : [];
                decision ??= NetworkScopeGuard.Evaluate(scope, url, write: false, addresses);
                if (decision.Allowed && local && origin == baseOrigin) decision = NetworkScopeGuard.RequireLoopback(url, addresses) ?? decision;
                if (!decision.Allowed) throw new EngineException(decision.Code!, decision.Message!);

                // Duas origens do mesmo nome (portas diferentes) dividem a mesma fixação.
                var pin = NetworkScopeGuard.Pin(url, addresses);
                pinned[pin.Host] = pinned.TryGetValue(pin.Host, out var known)
                    ? new PinnedHost(pin.Host, [.. known.Addresses.Union(pin.Addresses, StringComparer.Ordinal).Order(StringComparer.Ordinal)], known.PublicAllowed || pin.PublicAllowed)
                    : pin;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new EngineException(NetworkDenials.Unresolved, "A resolução dos nomes do ambiente não terminou a tempo.");
        }

        return new AssessmentEnvironment(input.Kind, NetworkOrigins.Display(baseUrl), allowed, readOnly, input.AllowPrivateNetwork,
            [.. pinned.Values.OrderBy(pin => pin.Host, StringComparer.Ordinal)]);
    }

    private static Uri ParseBase(string text)
    {
        var url = Parse(text) ?? throw new EngineException(AssessmentErrors.UrlInvalid, "O endereço da aplicação precisa ser uma URL http ou https completa.");
        if (url.UserInfo.Length > 0)
            throw new EngineException(AssessmentErrors.UrlInvalid, "O endereço da aplicação não pode trazer usuário nem senha.");
        // Consulta e fragmento costumam carregar token: o endereço base é gravado e mostrado, então não os aceita.
        if (url.Query.Length > 0 || url.Fragment.Length > 0)
            throw new EngineException(AssessmentErrors.UrlInvalid, "O endereço da aplicação não pode ter consulta (?) nem fragmento (#).");
        return url;
    }

    private static string ParseOrigin(string text)
    {
        var url = Parse(text);
        if (url is null || url.UserInfo.Length > 0 || url.AbsolutePath != "/" || url.Query.Length > 0 || url.Fragment.Length > 0)
            throw new EngineException(AssessmentErrors.OriginInvalid, "Cada origem precisa ser só esquema, nome e porta, como https://api.exemplo.test.");
        return NetworkOrigins.Of(url);
    }

    private static Uri? Parse(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" && url.Host.Length > 0 ? url : null;
}
