namespace Mariliz.Application.Quality.Assessment;

/// <summary>De onde veio o problema de um cenário que não passou. Quem lê o relatório sabe a quem levar o achado.</summary>
public static class FailureClasses
{
    // A aplicação se comportou diferente do que o plano esperava.
    public const string Functional = "functional";
    // O navegador, a rede, a API ou o próprio Spock falharam: o cenário não disse nada sobre a aplicação.
    public const string Infrastructure = "infrastructure";
    public const string Timeout = "timeout";
    public const string Authentication = "authentication";
    // Os dados de teste não puderam ser criados: nenhum cenário que dependia deles rodou.
    public const string Data = "data";
    // O plano precisa de ajuste ou de confirmação da pessoa (localizador ambíguo, escrita sem confirmar, passo que não executa).
    public const string Plan = "plan";

    public static readonly IReadOnlyList<string> All = [Functional, Infrastructure, Timeout, Authentication, Data, Plan];
}

/// <summary>
/// Classifica a falha de um cenário só pelo código fechado que o motor gravou: uma tabela, sem modelo e sem ler texto da página. O que
/// não é falha (passou, cancelado pela pessoa, interrompido sem causa) não tem classe.
/// </summary>
public static class FailureClassifier
{
    public static string? Of(string state, string? code)
    {
        if (state == ScenarioStates.Passed || code is null) return null;
        return code switch
        {
            ExecutionCodes.ExpectationNotMet or ExecutionCodes.LocatorNotFound or ExecutionCodes.UndeclaredWrite or ExecutionCodes.A11yViolation => FailureClasses.Functional,
            ExecutionCodes.ScenarioTimeout or ExecutionCodes.TotalTimeout or ExecutionCodes.ApiTimeout => FailureClasses.Timeout,
            ExecutionCodes.CredentialsMissing => FailureClasses.Authentication,
            ExecutionCodes.LocatorAmbiguous or ExecutionCodes.WriteNotConfirmed or ExecutionCodes.StepError => FailureClasses.Plan,
            ExecutionCodes.BrowserFailed or ExecutionCodes.BrowserUnavailable or ExecutionCodes.InternalError or ExecutionCodes.EngineRestarted
                or ExecutionCodes.EvidenceMissing or ExecutionCodes.ApiUnreachable or ExecutionCodes.ApiTls or ExecutionCodes.ApiUnavailable => FailureClasses.Infrastructure,
            var data when data.StartsWith("DATA_", StringComparison.Ordinal) => FailureClasses.Data,
            // Uma requisição que a guarda de rede barrou é configuração do ambiente: o plano ou a lista de origens precisa mudar.
            var network when network.StartsWith("NETWORK_", StringComparison.Ordinal) => FailureClasses.Infrastructure,
            _ => null
        };
    }

    public static string Label(string failureClass) => failureClass switch
    {
        FailureClasses.Functional => "funcional",
        FailureClasses.Infrastructure => "infraestrutura",
        FailureClasses.Timeout => "tempo esgotado",
        FailureClasses.Authentication => "autenticação",
        FailureClasses.Data => "dados de teste",
        FailureClasses.Plan => "plano",
        _ => failureClass
    };

    /// <summary>O que a pessoa faz com cada tipo, em uma frase.</summary>
    public static string Hint(string failureClass) => failureClass switch
    {
        FailureClasses.Functional => "A aplicação se comportou diferente do esperado: vale abrir um defeito.",
        FailureClasses.Infrastructure => "O problema foi do navegador, da rede, da API ou do Spock, e não da aplicação: confira o ambiente e rode de novo.",
        FailureClasses.Timeout => "Faltou tempo: a aplicação pode estar lenta ou o passo pede um prazo maior.",
        FailureClasses.Authentication => "Falta a credencial de teste: informe-a de novo e rode.",
        FailureClasses.Data => "Os dados de teste não foram criados: nenhum cenário que dependia deles rodou.",
        FailureClasses.Plan => "O plano precisa de ajuste ou de confirmação antes de rodar de novo.",
        _ => ""
    };

    public static IReadOnlyList<(string Class, int Count)> Count(IEnumerable<ScenarioResult> scenarios)
    {
        var list = scenarios.Select(scenario => scenario.FailureClass).Where(value => value is not null).ToList();
        return [.. FailureClasses.All.Select(name => (name, list.Count(value => value == name))).Where(item => item.Item2 > 0)];
    }
}
